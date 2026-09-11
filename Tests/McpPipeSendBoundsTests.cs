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
    private const string Requete = "{\"op\":\"dictate\",\"reason\":\"question\",\"timeoutMs\":120000}";
    private const string Reponse = "{\"ok\":true,\"text\":\"bonjour\"}";

    /// <summary>La borne d'émission des tests : courte, pour que l'expiration soit une
    /// seconde et non dix. La production emploie <see cref="McpPipeServer.SendTimeout"/>.</summary>
    private static readonly TimeSpan Borne = TimeSpan.FromMilliseconds(300);

    /// <summary>Au-delà, le test a échoué : une attente non bornée ne doit pas se traduire
    /// par une suite qui reste en l'air, mais par un test ROUGE.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    /// <summary>Les opérations du cycle nominal, dans l'ordre : la ligne, le guetteur,
    /// l'écriture, le vidage. Et RIEN après (contrat 2).</summary>
    private static readonly string[] CycleNominal = { "Read", "Read", "Write", "Flush" };

    private static Task<string> TraitementImmediat(string ligne, CancellationToken ct) =>
        Task.FromResult(Reponse);

    private static async Task<string> TraitementSansFin(string ligne, CancellationToken ct)
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, ct).ConfigureAwait(false);
        return Reponse;
    }

    private static Task<McpPipeServer.SendOutcome> Connexion(
        FluxClient flux, Func<string, CancellationToken, Task<string>> traitement, CancellationToken ct) =>
        McpPipeServer.HandleConnectionCoreAsync(flux, traitement, Borne, TestLog.Create(), ct);

    // ─── La borne d'écriture elle-même ───────────────────────────────────────

    /// <summary>LE discriminant du constat : un flux qui bloque l'écriture — le client qui a
    /// envoyé une requête valide puis cesse de lire sans fermer. Avant la correction, l'écriture
    /// portait le jeton global : la boucle d'acceptation ne revenait JAMAIS. Elle doit désormais
    /// expirer sur la borne d'émission et rendre la main.</summary>
    [Fact]
    public async Task Un_client_qui_ne_lit_pas_fait_expirer_l_emission_et_libere_la_boucle()
    {
        using var flux = FluxClient.QuiNeLitPas();

        var issue = await McpPipeServer.WriteResponseAsync(flux, Reponse, Borne, TestLog.Create(), CancellationToken.None)
            .WaitAsync(Patience);

        Assert.Equal(McpPipeServer.SendOutcome.TimedOut, issue);
        Assert.Equal(0, flux.OperationsEnVol);   // contrat 2 : rien ne survit à l'appel
    }

    /// <summary>La borne est un PLAFOND, pas une interdiction : un client qui lit lentement,
    /// mais qui lit, est servi — et reçoit la ligne exacte, terminateur compris.</summary>
    [Fact]
    public async Task Un_client_qui_lit_lentement_est_servi_dans_la_borne()
    {
        using var flux = FluxClient.QuiLitEn(TimeSpan.FromMilliseconds(50));

        var issue = await McpPipeServer.WriteResponseAsync(flux, Reponse, Borne, TestLog.Create(), CancellationToken.None)
            .WaitAsync(Patience);

        Assert.Equal(McpPipeServer.SendOutcome.Delivered, issue);
        Assert.Equal(Reponse + "\n", flux.Recu());
    }

    /// <summary>Une réponse longue (une dictée de plusieurs minutes) n'est ni tronquée ni
    /// découpée : le plafond du tube porte sur la DURÉE d'émission, pas sur la taille du texte
    /// rendu à l'appelant — celui-ci est déjà borné en amont par la session.</summary>
    [Fact]
    public async Task Une_reponse_longue_est_delivree_entierement()
    {
        string longue = "{\"ok\":true,\"text\":\"" + new string('a', 200_000) + "\"}";
        using var flux = FluxClient.QuiLitEn(TimeSpan.FromMilliseconds(20));

        var issue = await McpPipeServer.WriteResponseAsync(flux, longue, Borne, TestLog.Create(), CancellationToken.None)
            .WaitAsync(Patience);

        Assert.Equal(McpPipeServer.SendOutcome.Delivered, issue);
        Assert.Equal(longue.Length + 1, flux.Recu().Length);
    }

    /// <summary>Le jeton d'émission est LIÉ à l'arrêt global (contrat 1) : quand le serveur
    /// s'arrête, l'écriture en cours tombe tout de suite, sans attendre la borne. Avec une
    /// source non liée, cet appel resterait 30 s en l'air et le test serait rouge par patience
    /// dépassée. L'issue distingue les deux causes : arrêt ≠ client sourd.</summary>
    [Fact]
    public async Task L_arret_du_serveur_coupe_l_emission_sans_attendre_la_borne()
    {
        using var flux = FluxClient.QuiNeLitPas();
        using var arret = new CancellationTokenSource();
        arret.CancelAfter(TimeSpan.FromMilliseconds(100));

        var issue = await McpPipeServer
            .WriteResponseAsync(flux, Reponse, TimeSpan.FromSeconds(30), TestLog.Create(), arret.Token)
            .WaitAsync(Patience);

        Assert.Equal(McpPipeServer.SendOutcome.Aborted, issue);
    }

    /// <summary>Un tube cassé en cours d'écriture (le client a fermé) n'est pas une erreur du
    /// serveur : l'issue le dit, la boucle continue.</summary>
    [Fact]
    public async Task Un_tube_casse_pendant_l_ecriture_rend_une_issue_et_ne_leve_pas()
    {
        using var flux = FluxClient.Cassee();

        var issue = await McpPipeServer.WriteResponseAsync(flux, Reponse, Borne, TestLog.Create(), CancellationToken.None)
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
        using var flux = FluxClient.Nominal();

        var issue = await Connexion(flux, TraitementImmediat, CancellationToken.None).WaitAsync(Patience);

        Assert.Equal(McpPipeServer.SendOutcome.Delivered, issue);
        Assert.Equal(CycleNominal, flux.Journal());
        Assert.Equal(0, flux.OperationsEnVol);
    }

    /// <summary>Contrat 4 : le guetteur de déconnexion LIT le tube. Il doit avoir rendu la main
    /// avant que l'écriture commence — un seul propriétaire du flux à la fois. Si l'écriture
    /// passait avant l'attente du guetteur, une lecture serait encore en vol ici.</summary>
    [Fact]
    public async Task Aucune_lecture_n_est_en_vol_quand_l_ecriture_commence()
    {
        using var flux = FluxClient.Nominal();

        await Connexion(flux, TraitementImmediat, CancellationToken.None).WaitAsync(Patience);

        Assert.Equal(0, flux.LecturesEnVolAuPremierWrite);
    }

    /// <summary>Contrat 1, seconde moitié : la FIN DE CONNEXION est bornée elle aussi. Un flux
    /// dont la lecture ignore l'annulation ne doit pas retenir la connexion — sans borne sur
    /// l'attente du guetteur, cet appel ne reviendrait jamais.</summary>
    [Fact]
    public async Task Un_guetteur_qui_ignore_l_annulation_ne_retient_pas_la_connexion()
    {
        using var flux = FluxClient.DontLaLectureIgnoreLAnnulation();

        var issue = await Connexion(flux, TraitementImmediat, CancellationToken.None).WaitAsync(Patience);

        Assert.Equal(McpPipeServer.SendOutcome.Delivered, issue);
    }

    /// <summary>Client parti pendant la dictée : le travail est annulé, le micro relâché, et
    /// AUCUNE écriture n'est tentée — écrire dans un tube abandonné n'aurait servi qu'à
    /// consommer la borne.</summary>
    [Fact]
    public async Task Un_client_parti_pendant_la_dictee_n_entraine_aucune_ecriture()
    {
        using var flux = FluxClient.QuiFerme();

        var issue = await Connexion(flux, TraitementSansFin, CancellationToken.None).WaitAsync(Patience);

        Assert.Equal(McpPipeServer.SendOutcome.Nothing, issue);
        Assert.Equal(0, flux.EcrituresTentees);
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
        var sourds = new List<FluxClient>();
        var connexions = new List<Task<McpPipeServer.SendOutcome>>();

        async Task<McpPipeServer.SendOutcome> SurUnePlace(FluxClient flux)
        {
            await places.WaitAsync().ConfigureAwait(false);
            try { return await Connexion(flux, TraitementImmediat, CancellationToken.None).ConfigureAwait(false); }
            finally { places.Release(); }
        }

        for (int i = 0; i < 4; i++)
        {
            var flux = FluxClient.QuiNeLitPas();
            sourds.Add(flux);
            connexions.Add(SurUnePlace(flux));
        }

        // Les quatre places sont réellement prises quand les quatre écritures ont commencé.
        foreach (var flux in sourds)
            await flux.EcritureCommencee.WaitAsync(Patience);
        Assert.Equal(0, places.CurrentCount);

        using var valide = FluxClient.Nominal();
        var issue = await SurUnePlace(valide).WaitAsync(Patience);

        Assert.Equal(McpPipeServer.SendOutcome.Delivered, issue);
        Assert.Equal(Reponse + "\n", valide.Recu());
        foreach (var t in connexions)
            Assert.Equal(McpPipeServer.SendOutcome.TimedOut, await t.WaitAsync(Patience));
        foreach (var flux in sourds) flux.Dispose();
    }

    /// <summary>Contrat 2, la preuve par répétition : rejouer le scénario du constat ne laisse
    /// aucune opération en vol sur AUCUN des flux. C'est ce que `Task.Run(drainage).WaitAsync()`
    /// aurait laissé derrière lui — une boucle libérée, mais une attente native vivante par
    /// connexion.</summary>
    [Fact]
    public async Task La_repetition_du_scenario_ne_laisse_aucune_operation_en_vol()
    {
        var flux = new List<FluxClient>();
        try
        {
            for (int i = 0; i < 6; i++)
            {
                var client = FluxClient.QuiNeLitPas();
                flux.Add(client);
                var issue = await Connexion(client, TraitementImmediat, CancellationToken.None).WaitAsync(Patience);
                Assert.Equal(McpPipeServer.SendOutcome.TimedOut, issue);
                Assert.Equal(0, client.OperationsEnVol);
            }

            foreach (var client in flux)
            {
                Assert.Equal(0, client.OperationsEnVol);
                Assert.DoesNotContain("Drain", client.Journal());
            }
        }
        finally
        {
            foreach (var client in flux) client.Dispose();
        }
    }

    // ─── Le flux simulé ──────────────────────────────────────────────────────

    private enum ApresLaRequete { BloqueEnHonorantLAnnulation, Ferme, IgnoreLAnnulation }

    private enum Emission { Immediate, Lente, Bloquee, Cassee }

    /// <summary>Un client de tube simulé : il sert UNE ligne de requête, puis se comporte selon
    /// <see cref="ApresLaRequete"/> pour le guetteur de déconnexion, et selon
    /// <see cref="Emission"/> pour la réponse. Il compte ses opérations EN VOL — c'est la seule
    /// façon de prouver qu'aucune attente ne survit à la connexion.</summary>
    private sealed class FluxClient : Stream
    {
        private readonly byte[] _requete = Encoding.UTF8.GetBytes(Requete + "\n");
        private readonly ApresLaRequete _apres;
        private readonly Emission _emission;
        private readonly TimeSpan _delai;
        private readonly TaskCompletionSource _liberation = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _ecritureCommencee = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly MemoryStream _recu = new();
        private readonly List<string> _journal = new();
        private readonly object _verrou = new();
        private int _position;
        private int _operationsEnVol;
        private int _lecturesEnVol;
        private int _lecturesEnVolAuPremierWrite = -1;

        private FluxClient(ApresLaRequete apres, Emission emission, TimeSpan delai)
        {
            _apres = apres;
            _emission = emission;
            _delai = delai;
        }

        public static FluxClient Nominal() =>
            new(ApresLaRequete.BloqueEnHonorantLAnnulation, Emission.Immediate, TimeSpan.Zero);

        public static FluxClient QuiNeLitPas() =>
            new(ApresLaRequete.BloqueEnHonorantLAnnulation, Emission.Bloquee, TimeSpan.Zero);

        public static FluxClient QuiLitEn(TimeSpan delai) =>
            new(ApresLaRequete.BloqueEnHonorantLAnnulation, Emission.Lente, delai);

        public static FluxClient Cassee() =>
            new(ApresLaRequete.BloqueEnHonorantLAnnulation, Emission.Cassee, TimeSpan.Zero);

        public static FluxClient QuiFerme() =>
            new(ApresLaRequete.Ferme, Emission.Immediate, TimeSpan.Zero);

        public static FluxClient DontLaLectureIgnoreLAnnulation() =>
            new(ApresLaRequete.IgnoreLAnnulation, Emission.Immediate, TimeSpan.Zero);

        public int OperationsEnVol => Volatile.Read(ref _operationsEnVol);

        public int LecturesEnVolAuPremierWrite => Volatile.Read(ref _lecturesEnVolAuPremierWrite);

        public int EcrituresTentees { get; private set; }

        public Task EcritureCommencee => _ecritureCommencee.Task;

        public string Recu() { lock (_verrou) { return Encoding.UTF8.GetString(_recu.ToArray()); } }

        public string[] Journal() { lock (_verrou) { return _journal.ToArray(); } }

        private void Noter(string operation) { lock (_verrou) { _journal.Add(operation); } }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct)
        {
            Noter("Read");
            Interlocked.Increment(ref _operationsEnVol);
            Interlocked.Increment(ref _lecturesEnVol);
            try
            {
                if (_position < _requete.Length)
                {
                    int n = Math.Min(buffer.Length, _requete.Length - _position);
                    _requete.AsMemory(_position, n).CopyTo(buffer);
                    _position += n;
                    return n;
                }

                // Au-delà de la requête, c'est le guetteur de déconnexion qui lit.
                switch (_apres)
                {
                    case ApresLaRequete.Ferme:
                        return 0;
                    case ApresLaRequete.IgnoreLAnnulation:
                        await _liberation.Task.ConfigureAwait(false);   // sourd à `ct`, comme un read natif déjà parti
                        return 0;
                    default:
                        await Task.Delay(Timeout.InfiniteTimeSpan, ct).ConfigureAwait(false);
                        return 0;
                }
            }
            finally
            {
                Interlocked.Decrement(ref _lecturesEnVol);
                Interlocked.Decrement(ref _operationsEnVol);
            }
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct)
        {
            Noter("Write");
            Interlocked.Increment(ref _operationsEnVol);
            Interlocked.CompareExchange(ref _lecturesEnVolAuPremierWrite, Volatile.Read(ref _lecturesEnVol), -1);
            lock (_verrou) { EcrituresTentees++; }
            _ecritureCommencee.TrySetResult();
            try
            {
                switch (_emission)
                {
                    case Emission.Bloquee:
                        await Task.Delay(Timeout.InfiniteTimeSpan, ct).ConfigureAwait(false);
                        break;
                    case Emission.Lente:
                        await Task.Delay(_delai, ct).ConfigureAwait(false);
                        break;
                    case Emission.Cassee:
                        throw new IOException("tube cassé");
                }

                lock (_verrou) { _recu.Write(buffer.Span); }
            }
            finally
            {
                Interlocked.Decrement(ref _operationsEnVol);
            }
        }

        public override Task FlushAsync(CancellationToken ct)
        {
            Noter("Flush");
            return Task.CompletedTask;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _liberation.TrySetResult();
                _recu.Dispose();
            }

            base.Dispose(disposing);
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => Noter("Flush");
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
