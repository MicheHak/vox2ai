// Tests/ModelInstallDeadlineTests.cs — échéance liée, annulation réelle et causes
// d'échec distinctes de l'installation du modèle (§3.4, constat AST-09a de l'audit
// Astra du 08/09/2026).
//
// Aucun téléchargement réel : le transport HTTP est un double, les archives tar.bz2
// sont synthétiques (quelques Ko) et la destination est un dossier temporaire. Le
// modèle de l'utilisateur n'est jamais touché — `SpeechEngine.ModelsRoot` n'apparaît
// nulle part ici.
//
// Ce que ces tests tiennent, et qui tombait avant le correctif :
//  - en-têtes immédiats, corps qui se tait : `HttpClient.Timeout` ne couvre pas la
//    lecture du corps en mode `ResponseHeadersRead` — l'écran attendait sans fin ;
//  - annulation pendant l'extraction : `Task.Run(action, ct)` n'interrompt pas un
//    délégué DÉJÀ démarré (§5, point 6 du plan) — la décompression allait au bout ;
//  - quatre causes, un seul message : « Échec du téléchargement. Vérifiez votre
//    connexion Internet » s'affichait aussi pour un disque plein.
using System.Formats.Tar;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using ICSharpCode.SharpZipLib.BZip2;
using VoxLocal.Core;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public sealed class ModelInstallDeadlineTests : IDisposable
{
    private const string Temoin = "modele-existant.txt";
    private const string ContenuTemoin = "ensemble déjà installé";

    /// <summary>Le VAD rendu par le double : deux kilo-octets qui n'ont pas à être un
    /// vrai ONNX — rien ne le charge ici (CA1861 : un seul tableau, partagé).</summary>
    private static readonly byte[] FauxVad = new byte[2048];

    /// <summary>Ce que §3.5 déclarerait manquant quand la validation échoue.</summary>
    private static readonly string[] Manquants = ["encoder"];

    private readonly string _dir;
    private readonly Logger _log;

    public ModelInstallDeadlineTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "voxlocal-modele-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _log = new Logger(Path.Combine(_dir, "journaux"));
        // Témoin de l'ensemble déjà en place : aucun échec ne doit y toucher.
        File.WriteAllText(Path.Combine(_dir, Temoin), ContenuTemoin);
    }

    public void Dispose()
    {
        _log.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort */ }
        GC.SuppressFinalize(this);
    }

    // ─── 1. L'échéance : en-têtes immédiats, corps jamais terminé ───

    /// <summary>Le cas exact d'AST-09a : le serveur répond, puis ne rend plus un octet.
    /// Avant le correctif, la boucle de lecture n'avait que le jeton de l'utilisateur —
    /// l'écran de premier lancement restait sur « Téléchargement… » indéfiniment.</summary>
    [Fact]
    public async Task EnTetesImmediats_CorpsQuiSeTait_Expire_sans_attente_infinie()
    {
        using var transport = Transport(_ => Reponse(new FluxPilote(async (_, _, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return 0;
        })));

        var depart = DateTime.UtcNow;
        var issue = await Installer(Telechargeur(transport), CancellationToken.None);

        Assert.Equal(ModelInstallIssue.TimedOut, issue.Issue);
        Assert.True(DateTime.UtcNow - depart < TimeSpan.FromSeconds(10),
            "l'expiration doit venir de la borne d'inactivité, pas de l'échéance totale");
        Assert.Equal(ContenuTemoin, File.ReadAllText(Path.Combine(_dir, Temoin)));
        Assert.Empty(Directory.GetFiles(_dir, "*.download", SearchOption.AllDirectories));
    }

    // ─── 2. Annulation volontaire pendant le corps ───

    [Fact]
    public async Task Annulation_pendant_le_corps_arrete_et_laisse_l_ensemble_en_place()
    {
        using var cts = new CancellationTokenSource();
        using var transport = Transport(_ => Reponse(new FluxPilote((appel, tampon, ct) =>
        {
            if (appel == 0)
                cts.Cancel();                 // l'utilisateur clique « Annuler »
            ct.ThrowIfCancellationRequested();
            return ValueTask.FromResult(tampon.Length);
        })));

        var issue = await Installer(Telechargeur(transport), cts.Token);

        Assert.Equal(ModelInstallIssue.Canceled, issue.Issue);
        Assert.Equal(ContenuTemoin, File.ReadAllText(Path.Combine(_dir, Temoin)));
        Assert.Empty(Directory.GetFiles(_dir, "*.download", SearchOption.AllDirectories));
    }

    // ─── 3. Annulation pendant l'EXTRACTION (le cœur du constat) ───

    /// <summary>L'extraction est une boucle d'entrées qui consulte le jeton : annulée
    /// après son démarrage, elle s'arrête. Avec `TarFile.ExtractToDirectory` dans un
    /// `Task.Run(action, ct)`, les 1 500 entrées sortaient quand même.</summary>
    [Fact]
    public async Task Annulation_pendant_l_extraction_arrete_reellement_la_decompression()
    {
        const int Entrees = 1500;
        var contenu = new byte[1024];
        var archive = ArchiveTarBz2(Enumerable.Range(0, Entrees)
            .Select(i => (Nom(i), contenu))
            .ToArray());

        using var cts = new CancellationTokenSource();
        using var transport = Transport(_ => Reponse(new MemoryStream(archive)));

        // On annule dès que la PREMIÈRE entrée est sortie : la décompression est donc
        // déjà commencée — c'est ce que `Task.Run(action, ct)` ne pouvait pas arrêter.
        var premier = Nom(0);
        using var vu = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var guetteur = Task.Run(async () =>
        {
            while (Directory.GetFiles(_dir, premier, SearchOption.AllDirectories).Length == 0 && !vu.IsCancellationRequested)
                await Task.Delay(1, CancellationToken.None);
            cts.Cancel();
        }, CancellationToken.None);

        var issue = await Installer(Telechargeur(transport), cts.Token);
        await guetteur;

        Assert.Equal(ModelInstallIssue.Canceled, issue.Issue);
        int sorties = Directory.GetFiles(_dir, "entree-*.bin", SearchOption.AllDirectories).Length;
        // Au moins une entrée : l'annulation est bien tombée APRÈS le démarrage de la
        // décompression — sinon le test prouverait seulement que `Task.Run` refuse de
        // lancer un délégué sur un jeton déjà annulé, ce qui n'est pas le constat.
        Assert.True(sorties >= 1, "l'annulation a précédé l'extraction : rien n'est prouvé");
        Assert.True(sorties < Entrees,
            $"l'extraction a continué jusqu'au bout ({sorties} entrées sur {Entrees})");
        Assert.Equal(ContenuTemoin, File.ReadAllText(Path.Combine(_dir, Temoin)));
        Assert.Empty(Directory.GetFiles(_dir, "*.download", SearchOption.AllDirectories));
    }

    // ─── 4. Quatre causes, quatre statuts ───

    /// <summary>Annulation, délai dépassé, disque plein et archive invalide passent par
    /// le VRAI chemin d'installation et en ressortent distincts — cause et libellé.
    /// C'est ce que `UI/ModelDownloadWindow.xaml.cs` affiche tel quel.</summary>
    [Fact]
    public async Task Les_quatre_causes_produisent_quatre_statuts_distincts()
    {
        // (a) annulation volontaire
        using var cts = new CancellationTokenSource();
        using var muet = Transport(_ => Reponse(new FluxPilote((appel, tampon, ct) =>
        {
            if (appel == 0)
                cts.Cancel();
            ct.ThrowIfCancellationRequested();
            return ValueTask.FromResult(tampon.Length);
        })));
        var annule = await Installer(Telechargeur(muet), cts.Token);

        // (b) délai dépassé
        using var sourd = Transport(_ => Reponse(new FluxPilote(async (_, _, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return 0;
        })));
        var delai = await Installer(Telechargeur(sourd), CancellationToken.None);

        // (c) disque plein — le double rend l'erreur système que l'écriture remonterait
        // (ERROR_DISK_FULL) : on ne remplit pas le disque de la machine de test.
        using var plein = Transport(_ => Reponse(new FluxPilote((_, _, _) =>
            throw new IOException("disque plein", unchecked((int)0x80070070)))));
        var disque = await Installer(Telechargeur(plein), CancellationToken.None);

        // (d) archive invalide : des octets qui ne sont pas du bzip2.
        using var corrompu = Transport(_ => Reponse(new MemoryStream(new byte[4096])));
        var archive = await Installer(Telechargeur(corrompu), CancellationToken.None);

        Assert.Equal(ModelInstallIssue.Canceled, annule.Issue);
        Assert.Equal(ModelInstallIssue.TimedOut, delai.Issue);
        Assert.Equal(ModelInstallIssue.DiskFull, disque.Issue);
        Assert.Equal(ModelInstallIssue.InvalidArchive, archive.Issue);

        var libelles = new[] { annule.Message, delai.Message, disque.Message, archive.Message };
        Assert.Equal(4, libelles.Distinct(StringComparer.Ordinal).Count());
        // §13 : un libellé d'écran ne porte ni URL ni chemin.
        Assert.DoesNotContain(libelles, m => m.Contains("http", StringComparison.OrdinalIgnoreCase));
        Assert.All(libelles, m => Assert.False(string.IsNullOrWhiteSpace(m)));
    }

    // ─── 5. Le chemin nominal, qui protège la réécriture de l'extraction ───

    [Fact]
    public async Task Archive_valide_extraite_entree_par_entree_puis_validee()
    {
        var archive = ArchiveTarBz2(
            ("modele/encoder.onnx", new byte[512]),
            ("modele/tokens.txt", System.Text.Encoding.UTF8.GetBytes("jeton")));
        using var transport = Transport(_ => Reponse(new MemoryStream(archive)));

        var issue = await Installer(Telechargeur(transport), CancellationToken.None);

        Assert.Equal(ModelInstallIssue.None, issue.Issue);
        Assert.True(issue.Succeeded);
        // AST-09b : l'ensemble est ACTIVÉ, donc versionné et désigné par le pointeur.
        var actif = Assert.Single(Directory.GetDirectories(_dir, ModelSetLayout.SetPrefix + "*"));
        Assert.Equal(512, new FileInfo(Path.Combine(actif, "modele", "encoder.onnx")).Length);
        Assert.Equal("jeton", File.ReadAllText(Path.Combine(actif, "modele", "tokens.txt")));
        Assert.Empty(Directory.GetFiles(_dir, "*.download", SearchOption.AllDirectories));
    }

    /// <summary>Un ensemble incomplet après extraction n'est pas un échec réseau : il a
    /// sa propre cause, donc son propre message (§3.5).</summary>
    [Fact]
    public async Task Ensemble_incomplet_apres_extraction_a_sa_propre_cause()
    {
        var archive = ArchiveTarBz2(("modele/tokens.txt", new byte[16]));
        using var transport = Transport(_ => Reponse(new MemoryStream(archive)));

        var issue = await Installer(Telechargeur(transport, modeleValide: false), CancellationToken.None);

        Assert.Equal(ModelInstallIssue.Incomplete, issue.Issue);
        Assert.NotEqual(ModelDownloader.Describe(ModelInstallIssue.Network), issue.Message);
    }

    // ─── Outillage ───

    private static string Nom(int i) => "entree-" + i.ToString("0000", CultureInfo.InvariantCulture) + ".bin";

    private ModelDownloader Telechargeur(HttpMessageHandler transport, bool modeleValide = true)
        => new(_log, transport, _dir,
            d => new ModelValidation(modeleValide, d, null, null,
                modeleValide ? Array.Empty<string>() : Manquants),
            TimeSpan.FromSeconds(30),
            TimeSpan.FromMilliseconds(300));

    private static Task<ModelInstallResult> Installer(ModelDownloader telechargeur, CancellationToken ct)
        => telechargeur.DownloadAndInstallAsync(
            new Progress<string>(_ => { }), new Progress<double>(_ => { }), ct);

    /// <summary>Le VAD est rendu en mémoire ; l'archive Parakeet suit le scénario.</summary>
    private static FauxTransport Transport(Func<string, HttpResponseMessage> archive)
        => new(url => url.EndsWith(".onnx", StringComparison.Ordinal)
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(FauxVad) }
            : archive(url));

    private static HttpResponseMessage Reponse(Stream corps)
        => new(HttpStatusCode.OK) { Content = new StreamContent(corps) };

    private static byte[] ArchiveTarBz2(params (string Nom, byte[] Contenu)[] entrees)
    {
        using var memoire = new MemoryStream();
        using (var bz = new BZip2OutputStream(memoire) { IsStreamOwner = false })
        using (var tar = new TarWriter(bz, TarEntryFormat.Pax, leaveOpen: true))
        {
            foreach (var (nom, contenu) in entrees)
            {
                using var donnees = new MemoryStream(contenu);
                tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, nom) { DataStream = donnees });
            }
        }

        return memoire.ToArray();
    }

    private sealed class FauxTransport : HttpMessageHandler
    {
        private readonly Func<string, HttpResponseMessage> _repondre;

        public FauxTransport(Func<string, HttpResponseMessage> repondre) => _repondre = repondre;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(_repondre(request.RequestUri?.ToString() ?? ""));
    }

    /// <summary>Corps de réponse piloté : le scénario décide, lecture par lecture, ce
    /// qui arrive — des octets, un silence, ou une erreur système.</summary>
    private sealed class FluxPilote : Stream
    {
        private readonly Func<int, Memory<byte>, CancellationToken, ValueTask<int>> _lire;
        private int _appels;

        public FluxPilote(Func<int, Memory<byte>, CancellationToken, ValueTask<int>> lire) => _lire = lire;

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => _lire(_appels++, buffer, cancellationToken);

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
