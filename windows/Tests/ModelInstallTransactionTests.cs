// Tests/ModelInstallTransactionTests.cs — installation TRANSACTIONNELLE du modèle
// (§3.4 points 1 à 7 et §3.5, constat AST-09b de l'audit Astra du 08/09/2026).
//
// Aucun téléchargement réel : transport HTTP double, archives tar.bz2 synthétiques de
// quelques Ko, destination en dossier temporaire. `SpeechEngine.ModelsRoot` n'apparaît
// nulle part : le modèle de l'utilisateur n'est jamais touché.
//
// Ce que ces tests tiennent, et qui tombait avant le correctif :
//  - le VAD était écrit DANS le dossier actif et l'archive extraite par-dessus les
//    fichiers en service : toute panne laissait une installation mi-ancienne mi-neuve ;
//  - la validation appelait le `Validate()` GLOBAL, qui regarde la racine : elle
//    pouvait rendre `IsValid` grâce à l'ancienne installation ;
//  - rien ne distinguait un plantage avant bascule d'un plantage après ;
//  - un modèle valide « en fichiers » mais refusé au chargement n'avait aucun retour.
using System.Formats.Tar;
using System.IO;
using System.Net;
using System.Net.Http;
using ICSharpCode.SharpZipLib.BZip2;
using VoxLocal.Core;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public sealed class ModelInstallTransactionTests : IDisposable
{
    private const string OldSet = "set-ancien";
    private const string OldContent = "ancien";
    private const string VadMarker = "vad de l'installation en service";

    private static readonly byte[] FakeVad = new byte[2048];
    private static readonly string[] Missing = ["encoder"];
    private static readonly string[] None = [];

    private readonly string _dir;
    private readonly Logger _log;

    public ModelInstallTransactionTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "voxlocal-transac-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _log = new Logger(Path.Combine(_dir, "journaux"));
    }

    public void Dispose()
    {
        _log.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort */ }
        GC.SuppressFinalize(this);
    }

    // ─── 1. Une panne à n'importe quelle phase laisse l'ensemble ACTIF intact ───

    /// <summary>Le cœur d'AST-09b : disque plein, archive illisible, entrée sortant du
    /// staging, trop d'entrées, taille annoncée hors bornes. Avant, chacun de ces cas
    /// arrivait APRÈS que le VAD ait déjà écrasé le fichier actif.</summary>
    [Fact]
    public async Task Panne_a_chaque_phase_laisse_l_ensemble_actif_intact()
    {
        var active = PlaceActiveSet();
        // Le VAD de l'installation en service : avant AST-09b il était ÉCRASÉ dès la
        // toute première phase, avant même que l'archive commence à arriver.
        File.WriteAllText(Path.Combine(_dir, "silero_vad.onnx"), VadMarker);

        using var full = Transport(_ => Response(new ControlledStream((_, _, _) =>
            throw new IOException("disque plein", unchecked((int)0x80070070)))));
        var disk = await Installer(Downloader(full));

        using var unreadable = Transport(_ => Response(new MemoryStream(new byte[4096])));
        var truncated = await Installer(Downloader(unreadable));

        using var evasion = Transport(_ => Response(new MemoryStream(
            ArchiveTarBz2(("../evade.bin", new byte[32])))));
        var output = await Installer(Downloader(evasion));

        using var sprawling = Transport(_ => Response(new MemoryStream(ArchiveTarBz2(
            ("modele/a.bin", new byte[8]), ("modele/b.bin", new byte[8]),
            ("modele/c.bin", new byte[8]), ("modele/encoder.onnx", new byte[8])))));
        var tooLong = await Installer(Downloader(sprawling, bounds: Bounds(entries: 2)));

        using var huge = Transport(_ => Response(new MemoryStream(
            ArchiveTarBz2(("modele/encoder.onnx", new byte[8192])))));
        var large = await Installer(Downloader(huge, bounds: Bounds(archive: 10)));

        Assert.Equal(ModelInstallIssue.DiskFull, disk.Issue);
        Assert.Equal(ModelInstallIssue.InvalidArchive, truncated.Issue);
        Assert.Equal(ModelInstallIssue.InvalidArchive, output.Issue);
        Assert.Equal(ModelInstallIssue.TooLarge, tooLong.Issue);
        Assert.Equal(ModelInstallIssue.TooLarge, large.Issue);

        Assert.False(File.Exists(Path.Combine(_dir, "evade.bin")), "une entrée est sortie du staging");
        Assert.Equal(VadMarker, File.ReadAllText(Path.Combine(_dir, "silero_vad.onnx")));
        AssertActiveUnchanged(active);
    }

    // ─── 2. Les empreintes : le code vérifie, l'humain fournit la table ───

    /// <summary>Une empreinte renseignée et fausse arrête l'installation ; la même,
    /// juste, la laisse passer. La table de production reste VIDE (§3.4 point 4) : on
    /// n'invente pas un hash, et l'existence des fichiers ne prouve rien.</summary>
    [Fact]
    public async Task Empreinte_fausse_arrete_l_installation_empreinte_juste_la_laisse_passer()
    {
        var active = PlaceActiveSet();
        var content = new byte[] { 1, 2, 3, 4 };

        using var transport = Transport(_ => Response(new MemoryStream(
            ArchiveTarBz2(("modele/encoder.onnx", content)))));
        var wrong = await Installer(Downloader(transport, hashes: Hash("00" + new string('0', 62))));

        Assert.Equal(ModelInstallIssue.IntegrityFailed, wrong.Issue);
        AssertActiveUnchanged(active);
        Assert.Empty(ModelIntegrity.ReferenceHashes);

        using var second = Transport(_ => Response(new MemoryStream(
            ArchiveTarBz2(("modele/encoder.onnx", content)))));
        var correct = await Installer(Downloader(second, hashes: Hash(Sha256(content))));

        Assert.Equal(ModelInstallIssue.None, correct.Issue);
    }

    // ─── 3. La validation porte sur le STAGING, jamais sur la racine ───

    /// <summary>Le défaut nommé par le plan : `Validate()` regarde la racine, donc un
    /// candidat incomplet passait pour bon grâce aux fichiers de l'ANCIENNE
    /// installation. Ici l'ancien ensemble est valide, le candidat ne l'est pas.</summary>
    [Fact]
    public async Task Un_candidat_incomplet_n_est_jamais_valide_par_l_ancienne_installation()
    {
        var active = PlaceActiveSet();
        // Une installation complète est AUSSI posée à plat dans la racine : c'est elle
        // que le `Validate()` global aurait regardée, et elle aurait dit « valide ».
        File.WriteAllBytes(Path.Combine(_dir, "silero_vad.onnx"), new byte[16]);
        Directory.CreateDirectory(Path.Combine(_dir, "modele"));
        File.WriteAllText(Path.Combine(_dir, "modele", "encoder.onnx"), OldContent);
        Assert.True(Valid(_dir).IsValid);

        using var transport = Transport(_ => Response(new MemoryStream(
            ArchiveTarBz2(("modele/tokens.txt", new byte[16])))));
        var issue = await Installer(Downloader(transport));

        Assert.Equal(ModelInstallIssue.Incomplete, issue.Issue);
        AssertActiveUnchanged(active);
        Assert.Equal(OldSet, File.ReadAllText(Path.Combine(_dir, ModelSetLayout.PointerFile)).Trim());
    }

    // ─── 4. Plantage autour de la bascule ───

    /// <summary>Plantage AVANT la bascule : le staging complet ne devient pas l'actif,
    /// et il n'est pas élu par la résolution (§3.5, noms réservés).</summary>
    [Fact]
    public void Plantage_avant_la_bascule_garde_l_ancien_ensemble()
    {
        var active = PlaceActiveSet();
        PlaceSet(ModelSetLayout.StagingPrefix + "coupe", "neuf");

        Assert.Equal(active, ModelSetLayout.ResolveActive(_dir, Valid));
        Assert.Equal(OldContent, File.ReadAllText(Path.Combine(active, "modele", "encoder.onnx")));
    }

    /// <summary>Plantage APRÈS la bascule : le neuf est choisi. Et si le neuf ne valide
    /// pas — plantage en plein milieu d'une reprise —, `previous.txt` ramène l'ancien :
    /// dans les deux cas un ensemble COMPLET est choisi.</summary>
    [Fact]
    public void Plantage_apres_la_bascule_choisit_le_neuf_puis_le_precedent_si_besoin()
    {
        var active = PlaceActiveSet();
        var staging = PlaceSet(ModelSetLayout.StagingPrefix + "abcdef", "neuf");
        var fresh = ModelSetLayout.Activate(_dir, staging, _log);

        Assert.Equal(fresh, ModelSetLayout.ResolveActive(_dir, Valid));
        Assert.True(Directory.Exists(active), "l'ancien ensemble doit vivre jusqu'au chargement réussi");

        File.Delete(Path.Combine(fresh, "modele", "encoder.onnx"));
        Assert.Equal(active, ModelSetLayout.ResolveActive(_dir, Valid));
    }

    // ─── 5. Le chargement, seul juge final (§3.4 point 6) ───

    [Fact]
    public void Chargement_refuse_revient_a_l_ensemble_precedent()
    {
        var active = PlaceActiveSet();
        var fresh = ModelSetLayout.Activate(_dir, PlaceSet(ModelSetLayout.StagingPrefix + "aaaa", "neuf"), _log);
        Assert.Equal(fresh, ModelSetLayout.ResolveActive(_dir, Valid));

        Assert.True(ModelSetLayout.AfterLoad(_dir, loaded: false, Valid, _log));

        Assert.Equal(active, ModelSetLayout.ResolveActive(_dir, Valid));
        Assert.False(File.Exists(Path.Combine(_dir, ModelSetLayout.PreviousPointerFile)));
    }

    [Fact]
    public void Chargement_reussi_confirme_et_purge_l_ancien_ensemble()
    {
        var active = PlaceActiveSet();
        var fresh = ModelSetLayout.Activate(_dir, PlaceSet(ModelSetLayout.StagingPrefix + "bbbb", "neuf"), _log);

        Assert.True(ModelSetLayout.AfterLoad(_dir, loaded: true, Valid, _log));

        Assert.Equal(fresh, ModelSetLayout.ResolveActive(_dir, Valid));
        Assert.False(Directory.Exists(active), "l'ancien ensemble n'est purgé qu'ICI");
        Assert.False(File.Exists(Path.Combine(_dir, ModelSetLayout.PreviousPointerFile)));
    }

    // ─── 6. Deux installations concurrentes sur les mêmes destinations ───

    [Fact]
    public async Task Une_seconde_installation_concurrente_est_refusee_puis_reprend()
    {
        var active = PlaceActiveSet();
        using var transport = Transport(_ => Response(new MemoryStream(
            ArchiveTarBz2(("modele/encoder.onnx", new byte[64])))));

        ModelInstallResult refused;
        using (var held = ModelSetLayout.TryLock(_dir))
        {
            Assert.NotNull(held);
            refused = await Installer(Downloader(transport));
        }

        Assert.Equal(ModelInstallIssue.AlreadyRunning, refused.Issue);
        AssertActiveUnchanged(active);

        using var second = Transport(_ => Response(new MemoryStream(
            ArchiveTarBz2(("modele/encoder.onnx", new byte[64])))));
        var resume = await Installer(Downloader(second));

        Assert.Equal(ModelInstallIssue.None, resume.Issue);
        Assert.NotEqual(active, ModelSetLayout.ResolveActive(_dir, Valid));
    }

    // ─── 7. Première installation, sans aucun ancien modèle ───

    [Fact]
    public async Task Premiere_installation_sans_ancien_modele_est_propre()
    {
        using var transport = Transport(_ => Response(new MemoryStream(
            ArchiveTarBz2(("modele/encoder.onnx", new byte[64])))));
        var issue = await Installer(Downloader(transport));

        Assert.Equal(ModelInstallIssue.None, issue.Issue);
        var fresh = Assert.Single(Directory.GetDirectories(_dir, ModelSetLayout.SetPrefix + "*"));
        Assert.Equal(fresh, ModelSetLayout.ResolveActive(_dir, Valid));
        Assert.Equal(ModelSetLayout.LegacyPointer,
            File.ReadAllText(Path.Combine(_dir, ModelSetLayout.PreviousPointerFile)).Trim());

        // Rien où revenir : le retour arrière ne détruit pas le seul ensemble présent
        // et ne prétend pas avoir agi.
        Assert.False(ModelSetLayout.AfterLoad(_dir, loaded: false, Valid, _log));
        Assert.Equal(fresh, ModelSetLayout.ResolveActive(_dir, Valid));
    }

    // ─── 8. La résolution par motif (§3.5) n'élit jamais une tentative ───

    /// <summary>Sans les noms réservés, le correctif AURAIT CRÉÉ la panne qu'il ferme :
    /// une tentative interrompue dont l'archive pose ses fichiers à plat serait devenue
    /// le modèle actif. Test sur le VRAI `SpeechEngine.Validate`, dossier injecté.</summary>
    [Fact]
    public void La_resolution_par_motif_ignore_les_dossiers_reserves()
    {
        File.WriteAllBytes(Path.Combine(_dir, "silero_vad.onnx"), new byte[16]);
        foreach (var prefix in new[] { ModelSetLayout.StagingPrefix, ModelSetLayout.SetPrefix })
        {
            var attempt = Path.Combine(_dir, prefix + "plat");
            Directory.CreateDirectory(attempt);
            foreach (var file in new[] { "encoder.onnx", "decoder.onnx", "joiner.onnx" })
                File.WriteAllBytes(Path.Combine(attempt, file), new byte[8]);
            File.WriteAllText(Path.Combine(attempt, "tokens.txt"), "jeton");
        }

        var validation = SpeechEngine.Validate(_dir);

        Assert.False(validation.IsValid);
        Assert.Null(validation.ModelDir);
        Assert.True(ModelSetLayout.IsReservedName("staging-plat"));
        Assert.True(ModelSetLayout.IsReservedName("set-plat"));
        Assert.False(ModelSetLayout.IsReservedName("parakeet-tdt-0.6b-v3-int8"));
    }

    /// <summary>Un pointeur ne nomme qu'un dossier simple : ni chemin, ni remontée.</summary>
    [Fact]
    public void Un_pointeur_ne_sort_jamais_de_la_racine()
    {
        foreach (var value in new[] { @"..\ailleurs", "set-a/sous", "ailleurs", "set-..", "" })
        {
            File.WriteAllText(Path.Combine(_dir, ModelSetLayout.PointerFile), value);
            Assert.Null(ModelSetLayout.ReadPointer(_dir, ModelSetLayout.PointerFile));
        }

        File.WriteAllText(Path.Combine(_dir, ModelSetLayout.PointerFile), ModelSetLayout.LegacyPointer);
        Assert.Equal(_dir, ModelSetLayout.PointerTarget(_dir,
            ModelSetLayout.ReadPointer(_dir, ModelSetLayout.PointerFile)));
    }

    // ─── Outillage ───

    /// <summary>Un dossier vaut un ensemble s'il porte le VAD et un encodeur : la
    /// validation regarde le dossier QU'ON LUI DONNE, jamais un autre.</summary>
    private static ModelValidation Valid(string dir)
    {
        bool ok = Directory.Exists(dir)
            && File.Exists(Path.Combine(dir, "silero_vad.onnx"))
            && Directory.GetFiles(dir, "*encoder*.onnx", SearchOption.AllDirectories).Length > 0;
        return new ModelValidation(ok, ok ? dir : null, null, null, ok ? None : Missing);
    }

    private string PlaceActiveSet()
    {
        var dir = PlaceSet(OldSet, OldContent);
        File.WriteAllText(Path.Combine(_dir, ModelSetLayout.PointerFile), OldSet);
        return dir;
    }

    private string PlaceSet(string name, string content)
    {
        var dir = Path.Combine(_dir, name);
        Directory.CreateDirectory(Path.Combine(dir, "modele"));
        File.WriteAllBytes(Path.Combine(dir, "silero_vad.onnx"), new byte[16]);
        File.WriteAllText(Path.Combine(dir, "modele", "encoder.onnx"), content);
        return dir;
    }

    private void AssertActiveUnchanged(string expected)
    {
        Assert.Equal(expected, ModelSetLayout.ResolveActive(_dir, Valid));
        Assert.Equal(OldContent, File.ReadAllText(Path.Combine(expected, "modele", "encoder.onnx")));
    }

    private static ModelInstallLimits Bounds(int entries = 512, long archive = 1_610_612_736L)
        => new(64L * 1024 * 1024, archive, 3_221_225_472L, entries);

    private static Dictionary<string, string> Hash(string value)
        => new(StringComparer.OrdinalIgnoreCase) { [Path.Combine("modele", "encoder.onnx")] = value };

    private static string Sha256(byte[] content)
        => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(content));

    private ModelDownloader Downloader(
        HttpMessageHandler transport,
        ModelInstallLimits? bounds = null,
        IReadOnlyDictionary<string, string>? hashes = null)
        => new(_log, transport, _dir, Valid,
            TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(300), bounds, hashes);

    private static Task<ModelInstallResult> Installer(ModelDownloader downloader)
        => downloader.DownloadAndInstallAsync(
            new Progress<string>(_ => { }), new Progress<double>(_ => { }), CancellationToken.None);

    private static FakeTransport Transport(Func<string, HttpResponseMessage> archive)
        => new(url => url.EndsWith(".onnx", StringComparison.Ordinal)
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(FakeVad) }
            : archive(url));

    private static HttpResponseMessage Response(Stream body)
        => new(HttpStatusCode.OK) { Content = new StreamContent(body) };

    private static byte[] ArchiveTarBz2(params (string Name, byte[] ScreenSlot)[] entries)
    {
        using var memory = new MemoryStream();
        using (var bz = new BZip2OutputStream(memory) { IsStreamOwner = false })
        using (var tar = new TarWriter(bz, TarEntryFormat.Pax, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                using var data = new MemoryStream(content);
                tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, name) { DataStream = data });
            }
        }

        return memory.ToArray();
    }

    private sealed class FakeTransport : HttpMessageHandler
    {
        private readonly Func<string, HttpResponseMessage> _respond;

        public FakeTransport(Func<string, HttpResponseMessage> respond) => _respond = respond;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(_respond(request.RequestUri?.ToString() ?? ""));
    }

    /// <summary>Corps de réponse piloté : le scénario décide, lecture par lecture, ce
    /// qui arrive — des octets, un silence, ou une erreur système.</summary>
    private sealed class ControlledStream : Stream
    {
        private readonly Func<int, Memory<byte>, CancellationToken, ValueTask<int>> _read;
        private int _calls;

        public ControlledStream(Func<int, Memory<byte>, CancellationToken, ValueTask<int>> read) => _read = read;

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => _read(_calls++, buffer, cancellationToken);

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
