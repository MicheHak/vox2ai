// Tests/McpPipeSendBoundsTests.cs — les bornes du SENS RETOUR du tube MCP
// (§2.5, révision « audit Astra » du 11/09/2026 ; constat AST-08, décision 3 de la campagne).
//
// Pourquoi ces tests existent : l'entrée 160 n'avait borné que la LECTURE. L'écriture, elle,
// portait le jeton GLOBAL — qui ne tombe qu'à l'arrêt du serveur — et se terminait par
// `WaitForPipeDrain()`, une attente native et synchrone qui ne rend la main que lorsque le
// client a tout lu. Quatre clients du même utilisateur envoyant une requête VALIDE puis
// cessant de lire immobilisaient les quatre boucles d'acceptation : plus aucun pont MCP
// légitime servi, et rien dans le journal pour le dire.
//
// Aucun tube réel n'est ouvert ici (la recette pipe réelle reste humaine, §6.2 du plan) : le
// cycle complet d'une connexion est exercé sur des flux simulés, avec le traitement injecté —
// ni micro, ni moteur, ni processus externe. Les flux comptent leurs opérations EN VOL, ce qui
// donne la preuve du contrat 2 : rien ne survit à la connexion, ni drainage ni worker.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class McpPipeSendBoundsTests
{
    private const string Request = "{\"op\":\"dictate\",\"reason\":\"question\",\"timeoutMs\":120000}";
    private const string Response = "{\"ok\":true,\"text\":\"bonjour\"}";

    /// <summary>La borne d'émission des tests : courte, pour que l'expiration soit une
    /// seconde et non dix. La production emploie <see cref="McpPipeServer.SendTimeout"/>.</summary>
    private static readonly TimeSpan Bound = TimeSpan.FromMilliseconds(300);

    /// <summary>Au-delà, le test a échoué : une attente non bornée ne doit pas se traduire
    /// par une suite qui reste en l'air, mais par un test ROUGE.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    /// <summary>Les opérations du cycle nominal, dans l'ordre : la ligne, le guetteur,
    /// l'écriture, le vidage. Et RIEN après (contrat 2).</summary>
    private static readonly string[] CycleNominal = { "Read", "Read", "Write", "Flush" };

    private static Task<string> ImmediateHandler(string line, CancellationToken ct) =>
        Task.FromResult(Response);

    private static async Task<string> EndlessHandler(string line, CancellationToken ct)
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, ct).ConfigureAwait(false);
        return Response;
    }

    private static Task<McpPipeServer.SendOutcome> Connection(
        FakeClientStream feed, Func<string, CancellationToken, Task<string>> handler, CancellationToken ct) =>
        McpPipeServer.HandleConnectionCoreAsync(feed, handler, Bound, TestLog.Create(), ct);

    // ─── La borne d'écriture elle-même ───────────────────────────────────────

    /// <summary>LE discriminant du constat : un flux qui bloque l'écriture — le client qui a
    /// envoyé une requête valide puis cesse de lire sans fermer. Avant la correction, l'écriture
    /// portait le jeton global : la boucle d'acceptation ne revenait JAMAIS. Elle doit désormais
    /// expirer sur la borne d'émission et rendre la main.</summary>
    [Fact]
    public async Task Un_client_qui_ne_lit_pas_fait_expirer_l_emission_et_libere_la_boucle()
    {
        using var feed = FakeClientStream.ThatNeverReads();

        var issue = await McpPipeServer.WriteResponseAsync(feed, Response, Bound, TestLog.Create(), CancellationToken.None)
            .WaitAsync(Patience);

        Assert.Equal(McpPipeServer.SendOutcome.TimedOut, issue);
        Assert.Equal(0, feed.OperationsInFlight);   // contrat 2 : rien ne survit à l'appel
    }

    /// <summary>La borne est un PLAFOND, pas une interdiction : un client qui lit lentement,
    /// mais qui lit, est servi — et reçoit la ligne exacte, terminateur compris.</summary>
    [Fact]
    public async Task Un_client_qui_lit_lentement_est_servi_dans_la_borne()
    {
        using var feed = FakeClientStream.ThatReadsIn(TimeSpan.FromMilliseconds(50));

        var issue = await McpPipeServer.WriteResponseAsync(feed, Response, Bound, TestLog.Create(), CancellationToken.None)
            .WaitAsync(Patience);

        Assert.Equal(McpPipeServer.SendOutcome.Delivered, issue);
        Assert.Equal(Response + "\n", feed.Received());
    }

    /// <summary>Une réponse longue (une dictée de plusieurs minutes) n'est ni tronquée ni
    /// découpée : le plafond du tube porte sur la DURÉE d'émission, pas sur la taille du texte
    /// rendu à l'appelant — celui-ci est déjà borné en amont par la session.</summary>
    [Fact]
    public async Task Une_reponse_longue_est_delivree_entierement()
    {
        string longLine = "{\"ok\":true,\"text\":\"" + new string('a', 200_000) + "\"}";
        using var feed = FakeClientStream.ThatReadsIn(TimeSpan.FromMilliseconds(20));

        var issue = await McpPipeServer.WriteResponseAsync(feed, longLine, Bound, TestLog.Create(), CancellationToken.None)
            .WaitAsync(Patience);

        Assert.Equal(McpPipeServer.SendOutcome.Delivered, issue);
        Assert.Equal(longLine.Length + 1, feed.Received().Length);
    }

    /// <summary>Le jeton d'émission est LIÉ à l'arrêt global (contrat 1) : quand le serveur
    /// s'arrête, l'écriture en cours tombe tout de suite, sans attendre la borne. Avec une
    /// source non liée, cet appel resterait 30 s en l'air et le test serait rouge par patience
    /// dépassée. L'issue distingue les deux causes : arrêt ≠ client sourd.</summary>
    [Fact]
    public async Task L_arret_du_serveur_coupe_l_emission_sans_attendre_la_borne()
    {
        using var feed = FakeClientStream.ThatNeverReads();
        using var stop = new CancellationTokenSource();
        stop.CancelAfter(TimeSpan.FromMilliseconds(100));

        var issue = await McpPipeServer
            .WriteResponseAsync(feed, Response, TimeSpan.FromSeconds(30), TestLog.Create(), stop.Token)
            .WaitAsync(Patience);

        Assert.Equal(McpPipeServer.SendOutcome.Aborted, issue);
    }

    /// <summary>Un tube cassé en cours d'écriture (le client a fermé) n'est pas une erreur du
    /// serveur : l'issue le dit, la boucle continue.</summary>
    [Fact]
    public async Task Un_tube_casse_pendant_l_ecriture_rend_une_issue_et_ne_leve_pas()
    {
        using var feed = FakeClientStream.Broken();

        var issue = await McpPipeServer.WriteResponseAsync(feed, Response, Bound, TestLog.Create(), CancellationToken.None)
            .WaitAsync(Patience);

        Assert.Equal(McpPipeServer.SendOutcome.Broken, issue);
    }

    // ─── Le cycle complet d'une connexion ────────────────────────────────────

    /// <summary>Le cycle nominal, bout en bout : ligne lue, traitement, réponse écrite et vidée.
    /// Le journal du flux prouve le contrat 2 — après `Flush`, PLUS AUCUNE opération : aucun
    /// drainage, ni natif ni déguisé en worker.</summary>
    [Fact]
    public async Task Le_cycle_nominal_se_termine_sur_le_vidage_sans_aucun_drainage()
    {
        using var feed = FakeClientStream.Nominal();

        var issue = await Connection(feed, ImmediateHandler, CancellationToken.None).WaitAsync(Patience);

        Assert.Equal(McpPipeServer.SendOutcome.Delivered, issue);
        Assert.Equal(CycleNominal, feed.Journal());
        Assert.Equal(0, feed.OperationsInFlight);
    }

    /// <summary>Contrat 4 : le guetteur de déconnexion LIT le tube. Il doit avoir rendu la main
    /// avant que l'écriture commence — un seul propriétaire du flux à la fois. Si l'écriture
    /// passait avant l'attente du guetteur, une lecture serait encore en vol ici.</summary>
    [Fact]
    public async Task Aucune_lecture_n_est_en_vol_quand_l_ecriture_commence()
    {
        using var feed = FakeClientStream.Nominal();

        await Connection(feed, ImmediateHandler, CancellationToken.None).WaitAsync(Patience);

        Assert.Equal(0, feed.ReadsInFlightAtFirstWrite);
    }

    /// <summary>Contrat 1, seconde moitié : la FIN DE CONNEXION est bornée elle aussi. Un flux
    /// dont la lecture ignore l'annulation ne doit pas retenir la connexion — sans borne sur
    /// l'attente du guetteur, cet appel ne reviendrait jamais.</summary>
    [Fact]
    public async Task Un_guetteur_qui_ignore_l_annulation_ne_retient_pas_la_connexion()
    {
        using var feed = FakeClientStream.WhoseReadIgnoresCancellation();

        var issue = await Connection(feed, ImmediateHandler, CancellationToken.None).WaitAsync(Patience);

        Assert.Equal(McpPipeServer.SendOutcome.Delivered, issue);
    }

    /// <summary>Client parti pendant la dictée : le travail est annulé, le micro relâché, et
    /// AUCUNE écriture n'est tentée — écrire dans un tube abandonné n'aurait servi qu'à
    /// consommer la borne.</summary>
    [Fact]
    public async Task Un_client_parti_pendant_la_dictee_n_entraine_aucune_ecriture()
    {
        using var feed = FakeClientStream.ThatCloses();

        var issue = await Connection(feed, EndlessHandler, CancellationToken.None).WaitAsync(Patience);

        Assert.Equal(McpPipeServer.SendOutcome.Nothing, issue);
        Assert.Equal(0, feed.WritesAttempted);
    }

    // ─── Le critère de fermeture : la capacité retrouvée (contrat 6) ─────────

    /// <summary>Le scénario exact du constat : les quatre instances de serveur sont prises par
    /// quatre clients qui ont envoyé une requête valide puis ont cessé de lire. Après
    /// expiration, une place se libère et un client valide est servi. Sans borne d'émission, le
    /// cinquième n'obtiendrait jamais sa place.</summary>
    [Fact]
    public async Task Quatre_clients_non_lecteurs_puis_un_client_valide_la_capacite_est_retrouvee()
    {
        using var places = new SemaphoreSlim(4, 4);   // les quatre boucles d'acceptation
        var deafClients = new List<FakeClientStream>();
        var connections = new List<Task<McpPipeServer.SendOutcome>>();

        async Task<McpPipeServer.SendOutcome> OnOneSlot(FakeClientStream feed)
        {
            await places.WaitAsync().ConfigureAwait(false);
            try { return await Connection(feed, ImmediateHandler, CancellationToken.None).ConfigureAwait(false); }
            finally { places.Release(); }
        }

        for (int i = 0; i < 4; i++)
        {
            var feed = FakeClientStream.ThatNeverReads();
            deafClients.Add(feed);
            connections.Add(OnOneSlot(feed));
        }

        // Les quatre places sont réellement prises quand les quatre écritures ont commencé.
        foreach (var feed in deafClients)
            await feed.WriteStarted.WaitAsync(Patience);
        Assert.Equal(0, places.CurrentCount);

        using var valid = FakeClientStream.Nominal();
        var issue = await OnOneSlot(valid).WaitAsync(Patience);

        Assert.Equal(McpPipeServer.SendOutcome.Delivered, issue);
        Assert.Equal(Response + "\n", valid.Received());
        foreach (var t in connections)
            Assert.Equal(McpPipeServer.SendOutcome.TimedOut, await t.WaitAsync(Patience));
        foreach (var feed in deafClients) feed.Dispose();
    }

    /// <summary>Contrat 2, la preuve par répétition : rejouer le scénario du constat ne laisse
    /// aucune opération en vol sur AUCUN des flux. C'est ce que `Task.Run(drainage).WaitAsync()`
    /// aurait laissé derrière lui — une boucle libérée, mais une attente native vivante par
    /// connexion.</summary>
    [Fact]
    public async Task La_repetition_du_scenario_ne_laisse_aucune_operation_en_vol()
    {
        var feed = new List<FakeClientStream>();
        try
        {
            for (int i = 0; i < 6; i++)
            {
                var client = FakeClientStream.ThatNeverReads();
                feed.Add(client);
                var issue = await Connection(client, ImmediateHandler, CancellationToken.None).WaitAsync(Patience);
                Assert.Equal(McpPipeServer.SendOutcome.TimedOut, issue);
                Assert.Equal(0, client.OperationsInFlight);
            }

            foreach (var client in feed)
            {
                Assert.Equal(0, client.OperationsInFlight);
                Assert.DoesNotContain("Drain", client.Journal());
            }
        }
        finally
        {
            foreach (var client in feed) client.Dispose();
        }
    }

    // ─── Le flux simulé ──────────────────────────────────────────────────────

    private enum AfterRequest { BlockHonoringCancellation, Close, IgnoreCancellation }

    private enum Emission { Immediate, Slow, Blocked, Broken }

    /// <summary>Un client de tube simulé : il sert UNE ligne de requête, puis se comporte selon
    /// <see cref="AfterRequest"/> pour le guetteur de déconnexion, et selon
    /// <see cref="Emission"/> pour la réponse. Il compte ses opérations EN VOL — c'est la seule
    /// façon de prouver qu'aucune attente ne survit à la connexion.</summary>
    private sealed class FakeClientStream : Stream
    {
        private readonly byte[] _request = Encoding.UTF8.GetBytes(Request + "\n");
        private readonly AfterRequest _after;
        private readonly Emission _emission;
        private readonly TimeSpan _delay;
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _writeStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly MemoryStream _received = new();
        private readonly List<string> _journal = new();
        private readonly object _lock = new();
        private int _position;
        private int _operationsInFlight;
        private int _readsInFlight;
        private int _readsInFlightAtFirstWrite = -1;

        private FakeClientStream(AfterRequest after, Emission emission, TimeSpan delay)
        {
            _after = after;
            _emission = emission;
            _delay = delay;
        }

        public static FakeClientStream Nominal() =>
            new(AfterRequest.BlockHonoringCancellation, Emission.Immediate, TimeSpan.Zero);

        public static FakeClientStream ThatNeverReads() =>
            new(AfterRequest.BlockHonoringCancellation, Emission.Blocked, TimeSpan.Zero);

        public static FakeClientStream ThatReadsIn(TimeSpan delay) =>
            new(AfterRequest.BlockHonoringCancellation, Emission.Slow, delay);

        public static FakeClientStream Broken() =>
            new(AfterRequest.BlockHonoringCancellation, Emission.Broken, TimeSpan.Zero);

        public static FakeClientStream ThatCloses() =>
            new(AfterRequest.Close, Emission.Immediate, TimeSpan.Zero);

        public static FakeClientStream WhoseReadIgnoresCancellation() =>
            new(AfterRequest.IgnoreCancellation, Emission.Immediate, TimeSpan.Zero);

        public int OperationsInFlight => Volatile.Read(ref _operationsInFlight);

        public int ReadsInFlightAtFirstWrite => Volatile.Read(ref _readsInFlightAtFirstWrite);

        public int WritesAttempted { get; private set; }

        public Task WriteStarted => _writeStarted.Task;

        public string Received() { lock (_lock) { return Encoding.UTF8.GetString(_received.ToArray()); } }

        public string[] Journal() { lock (_lock) { return _journal.ToArray(); } }

        private void Record(string operation) { lock (_lock) { _journal.Add(operation); } }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct)
        {
            Record("Read");
            Interlocked.Increment(ref _operationsInFlight);
            Interlocked.Increment(ref _readsInFlight);
            try
            {
                if (_position < _request.Length)
                {
                    int n = Math.Min(buffer.Length, _request.Length - _position);
                    _request.AsMemory(_position, n).CopyTo(buffer);
                    _position += n;
                    return n;
                }

                // Au-delà de la requête, c'est le guetteur de déconnexion qui lit.
                switch (_after)
                {
                    case AfterRequest.Close:
                        return 0;
                    case AfterRequest.IgnoreCancellation:
                        await _release.Task.ConfigureAwait(false);   // sourd à `ct`, comme un read natif déjà parti
                        return 0;
                    default:
                        await Task.Delay(Timeout.InfiniteTimeSpan, ct).ConfigureAwait(false);
                        return 0;
                }
            }
            finally
            {
                Interlocked.Decrement(ref _readsInFlight);
                Interlocked.Decrement(ref _operationsInFlight);
            }
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct)
        {
            Record("Write");
            Interlocked.Increment(ref _operationsInFlight);
            Interlocked.CompareExchange(ref _readsInFlightAtFirstWrite, Volatile.Read(ref _readsInFlight), -1);
            lock (_lock) { WritesAttempted++; }
            _writeStarted.TrySetResult();
            try
            {
                switch (_emission)
                {
                    case Emission.Blocked:
                        await Task.Delay(Timeout.InfiniteTimeSpan, ct).ConfigureAwait(false);
                        break;
                    case Emission.Slow:
                        await Task.Delay(_delay, ct).ConfigureAwait(false);
                        break;
                    case Emission.Broken:
                        throw new IOException("tube cassé");
                }

                lock (_lock) { _received.Write(buffer.Span); }
            }
            finally
            {
                Interlocked.Decrement(ref _operationsInFlight);
            }
        }

        public override Task FlushAsync(CancellationToken ct)
        {
            Record("Flush");
            return Task.CompletedTask;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _release.TrySetResult();
                _received.Dispose();
            }

            base.Dispose(disposing);
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => Record("Flush");
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
