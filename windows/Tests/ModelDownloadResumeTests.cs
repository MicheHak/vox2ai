// Tests/ModelDownloadResumeTests.cs — reprise d'un téléchargement coupé par en-tête
// `Range` (§3.4, révision plan 31 du 13/09/2026 ; tâche [R1] de la campagne onboarding).
//
// Aucun octet ne quitte la machine : transport HTTP double, archives tar.bz2
// synthétiques de quelques Ko, destination en dossier temporaire. `SpeechEngine.ModelsRoot`
// n'apparaît nulle part — le modèle de l'utilisateur n'est jamais touché.
//
// Ce que ces tests tiennent :
//  - 206 ⇒ les octets s'ajoutent à la suite du partiel (le serveur ne sert QUE la fin :
//    une écriture depuis zéro donnerait une archive tronquée, donc invalide) ;
//  - 200 ⇒ le serveur ignore la reprise et le partiel est écrasé, jamais additionné ;
//  - un partiel n'est pas un actif : vieux de plus de 7 jours, valideur changé ou plus
//    gros que la taille annoncée, il est jeté et la tentative repart entière ;
//  - un partiel corrompu se solde en `InvalidArchive` et disparaît : la tentative
//    suivante repart de zéro ;
//  - le partiel vit HORS des stagings : il survit au balayage de `RemoveStagings`, et
//    aucun `staging-*` ne subsiste après la tentative qui aboutit (AST-09b intact).
using System.Formats.Tar;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using ICSharpCode.SharpZipLib.BZip2;
using VoxLocal.Core;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public sealed class ModelDownloadResumeTests : IDisposable
{
    private const string Archive = ModelDownloader.ParakeetArchive;
    private const int CutOff = 2000;

    private static readonly string[] Missing = ["encoder"];
    private static readonly string[] None = [];

    private readonly string _dir;
    private readonly Logger _log;

    public ModelDownloadResumeTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "voxlocal-reprise-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _log = new Logger(Path.Combine(_dir, "journaux"));
    }

    public void Dispose()
    {
        _log.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort */ }
        GC.SuppressFinalize(this);
    }

    // ─── 1. La reprise elle-même ───

    /// <summary>206 : le serveur ne rend QUE la fin de l'archive. Si le téléchargeur
    /// écrivait depuis zéro, l'archive serait tronquée et l'installation échouerait en
    /// `InvalidArchive` — la réussite prouve l'ajout à la suite.</summary>
    [Fact]
    public async Task Une_reprise_acceptee_206_ajoute_a_la_suite_du_partiel()
    {
        var archive = SyntheticArchive();
        PlacePartial(archive[..CutOff]);
        var server = new ArchiveServer(archive);

        var result = await Installer(Downloader(server));

        Assert.Equal(ModelInstallIssue.None, result.Issue);
        Assert.Equal(new long?[] { CutOff }, server.Ranges);
        AssertModelInstalled();
        Assert.False(File.Exists(ModelPartialCache.FilePath(_dir, Archive)));
    }

    /// <summary>200 : le serveur ignore la reprise. Le partiel est ÉCRASÉ — additionner
    /// les deux corps donnerait une archive illisible.</summary>
    [Fact]
    public async Task Un_serveur_qui_ignore_la_reprise_200_ecrase_le_partiel()
    {
        var archive = SyntheticArchive();
        PlacePartial(archive[..CutOff]);
        var server = new ArchiveServer(archive) { IgnoreRange = true };

        var result = await Installer(Downloader(server));

        Assert.Equal(ModelInstallIssue.None, result.Issue);
        Assert.Equal(new long?[] { CutOff }, server.Ranges); // la reprise a bien été TENTÉE
        AssertModelInstalled();
    }

    // ─── 2. « Un partiel n'est pas un actif : dans le doute, on le jette » ───

    /// <summary>Plus de 7 jours : le partiel est jeté AVANT la requête — celle-ci ne
    /// porte donc aucun `Range`.</summary>
    [Fact]
    public async Task Un_partiel_de_plus_de_sept_jours_est_jete_avant_toute_requete()
    {
        var archive = SyntheticArchive();
        PlacePartial(archive[..CutOff], writtenAt: DateTime.UtcNow - TimeSpan.FromDays(8));
        var server = new ArchiveServer(archive);

        var result = await Installer(Downloader(server));

        Assert.Equal(ModelInstallIssue.None, result.Issue);
        Assert.Equal(new long?[] { null }, server.Ranges);
        Assert.False(File.Exists(ModelPartialCache.FilePath(_dir, Archive))); // jeté, pas gardé
        AssertModelInstalled();
    }

    /// <summary>Valideur différent de celui mémorisé : l'archive a changé sous nos pieds.
    /// Le partiel est jeté et l'archive redemandée ENTIÈRE (seconde requête, sans
    /// `Range`).</summary>
    [Fact]
    public async Task Un_ETag_different_de_celui_memorise_fait_repartir_de_zero()
    {
        var archive = SyntheticArchive();
        PlacePartial(archive[..CutOff], validator: "\"v1\"");
        var server = new ArchiveServer(archive) { Etag = "\"v2\"" };

        var result = await Installer(Downloader(server));

        Assert.Equal(ModelInstallIssue.None, result.Issue);
        Assert.Equal(new long?[] { CutOff, null }, server.Ranges);
        AssertModelInstalled();
    }

    /// <summary>Partiel plus gros que l'archive distante : la plage demandée n'existe
    /// pas (416). Le partiel est jeté, puis l'archive redemandée entière. Sans cette
    /// garde, la tentative se figerait sur un 416 à chaque essai — le partiel n'étant
    /// jamais supprimé, la panne serait définitive. La règle de taille elle-même est la
    /// fonction pure <c>KeepPartial</c>, vérifiée plus bas.</summary>
    [Fact]
    public async Task Un_partiel_plus_gros_que_l_archive_distante_est_jete()
    {
        var archive = SyntheticArchive();
        PlacePartial(new byte[archive.Length + 500]);
        var server = new ArchiveServer(archive);

        var result = await Installer(Downloader(server));

        Assert.Equal(ModelInstallIssue.None, result.Issue);
        Assert.Equal(new long?[] { archive.Length + 500, null }, server.Ranges);
        AssertModelInstalled();
    }

    /// <summary>Un partiel corrompu (des octets qui ne sont pas ceux de l'archive) se
    /// solde en `InvalidArchive` — cause existante —, disparaît, et la tentative
    /// suivante repart entière et aboutit.</summary>
    [Fact]
    public async Task Un_partiel_corrompu_se_solde_en_archive_invalide_puis_repart_entier()
    {
        var archive = SyntheticArchive();
        PlacePartial(new byte[CutOff]); // que des zéros : bz2 n'y verra pas son entête
        var server = new ArchiveServer(archive);

        var first = await Installer(Downloader(server));

        Assert.Equal(ModelInstallIssue.InvalidArchive, first.Issue);
        Assert.False(File.Exists(ModelPartialCache.FilePath(_dir, Archive)));

        var second = new ArchiveServer(archive);
        var next = await Installer(Downloader(second));

        Assert.Equal(ModelInstallIssue.None, next.Issue);
        Assert.Equal(new long?[] { null }, second.Ranges);
        AssertModelInstalled();
    }

    // ─── 3. Hors des stagings : le contrat transactionnel d'AST-09b ne bouge pas ───

    /// <summary>Le point de la décision : une tentative coupée laisse son partiel dans
    /// `models/.partial/`, que `RemoveStagings` — rejoué au début de la tentative
    /// suivante — ne voit même pas ; et la tentative qui aboutit ne laisse AUCUN
    /// `staging-*` derrière elle.</summary>
    [Fact]
    public async Task Le_partiel_survit_au_balayage_des_stagings_et_aucun_staging_ne_reste()
    {
        var archive = SyntheticArchive();
        var cut = new CuttingServer(archive, CutOff);

        var first = await Installer(Downloader(cut));

        Assert.Equal(ModelInstallIssue.Network, first.Issue);
        var partial = ModelPartialCache.FilePath(_dir, Archive);
        Assert.True(File.Exists(partial));
        Assert.Equal(CutOff, new FileInfo(partial).Length);
        // Le partiel n'est nulle part dans un staging : c'est ce qui le sauve du balayage.
        Assert.DoesNotContain(ModelSetLayout.StagingPrefix,
            Path.GetRelativePath(_dir, partial), StringComparison.OrdinalIgnoreCase);

        var server = new ArchiveServer(archive);
        var second = await Installer(Downloader(server));

        Assert.Equal(ModelInstallIssue.None, second.Issue);
        Assert.Equal(new long?[] { CutOff }, server.Ranges); // le partiel a servi
        Assert.Empty(Directory.GetDirectories(_dir, ModelSetLayout.StagingPrefix + "*"));
        AssertModelInstalled();
    }

    // ─── 4. La décision elle-même, en fonctions PURES ───

    [Fact]
    public void La_decision_de_reprise_est_une_fonction_pure()
    {
        var now = new DateTimeOffset(2026, 9, 14, 12, 0, 0, TimeSpan.Zero);
        PartialDownload Partial(long bytes, int days)
            => new(bytes, now - TimeSpan.FromDays(days), null);

        Assert.False(ModelPartialCache.ShouldResume(null, now));
        Assert.False(ModelPartialCache.ShouldResume(Partial(0, 0), now));
        Assert.False(ModelPartialCache.ShouldResume(Partial(4096, 8), now));
        Assert.True(ModelPartialCache.ShouldResume(Partial(4096, 6), now));

        // Valideur : rien de mémorisé ⇒ rien à contredire ; mémorisé et changé ⇒ jeté.
        Assert.True(ModelPartialCache.KeepPartial(100, null, "\"v2\"", 500));
        Assert.True(ModelPartialCache.KeepPartial(100, "\"v1\"", "\"v1\"", 500));
        Assert.False(ModelPartialCache.KeepPartial(100, "\"v1\"", "\"v2\"", 500));
        Assert.False(ModelPartialCache.KeepPartial(100, "\"v1\"", null, 500));

        // Taille : un partiel qui atteint ou dépasse l'annoncé n'est plus un partiel.
        Assert.False(ModelPartialCache.KeepPartial(500, null, null, 500));
        Assert.False(ModelPartialCache.KeepPartial(501, null, null, 500));
        Assert.True(ModelPartialCache.KeepPartial(499, null, null, 500));
        Assert.True(ModelPartialCache.KeepPartial(499, null, null, -1)); // taille inconnue
    }

    // ─── Outillage ───

    /// <summary>Un dossier vaut un ensemble s'il porte le VAD et un encodeur : la
    /// validation regarde le dossier QU'ON LUI DONNE, jamais un autre (AST-09b).</summary>
    private static ModelValidation Valid(string dir)
    {
        bool ok = Directory.Exists(dir)
            && File.Exists(Path.Combine(dir, "silero_vad.onnx"))
            && Directory.GetFiles(dir, "*encoder*.onnx", SearchOption.AllDirectories).Length > 0;
        return new ModelValidation(ok, ok ? dir : null, null, null, ok ? None : Missing);
    }

    private void AssertModelInstalled()
    {
        var active = ModelSetLayout.ResolveActive(_dir, Valid);
        Assert.NotEqual(_dir, active);
        Assert.True(Valid(active).IsValid);
    }

    private void PlacePartial(byte[] bytes, string? validator = null, DateTime? writtenAt = null)
    {
        Directory.CreateDirectory(ModelPartialCache.Dir(_dir));
        var path = ModelPartialCache.FilePath(_dir, Archive);
        File.WriteAllBytes(path, bytes);
        if (writtenAt is not null) File.SetLastWriteTimeUtc(path, writtenAt.Value);
        if (validator is not null)
            File.WriteAllText(ModelPartialCache.ValidatorPath(_dir, Archive), validator);
    }

    private ModelDownloader Downloader(HttpMessageHandler transport)
        => new(_log, transport, _dir, Valid, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(5));

    private static Task<ModelInstallResult> Installer(ModelDownloader downloader)
        => downloader.DownloadAndInstallAsync(
            new Progress<string>(_ => { }), new Progress<double>(_ => { }), CancellationToken.None);

    /// <summary>Archive tar.bz2 synthétique d'environ 8 Ko : un contenu pseudo-aléatoire,
    /// pour que la coupure à 2000 octets tombe bien au milieu d'un flux compressé.</summary>
    private static byte[] SyntheticArchive()
    {
        var content = new byte[16384];
        var random = new Random(31415);
        random.NextBytes(content);

        using var memory = new MemoryStream();
        using (var bz = new BZip2OutputStream(memory) { IsStreamOwner = false })
        using (var tar = new TarWriter(bz, TarEntryFormat.Pax, leaveOpen: true))
        {
            using var data = new MemoryStream(content);
            tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, "modele/encoder.onnx") { DataStream = data });
        }

        return memory.ToArray();
    }

    /// <summary>Serveur double qui sait répondre à un `Range` : 206 avec la fin de
    /// l'archive et son `Content-Range`, ou 200 avec l'archive entière. Il consigne la
    /// plage demandée à chaque requête d'archive — nul besoin de fouiller un journal.</summary>
    private class ArchiveServer : HttpMessageHandler
    {
        private readonly byte[] _archive;

        public ArchiveServer(byte[] archive) => _archive = archive;

        public List<long?> Ranges { get; } = [];

        /// <summary>Valideur rendu par le serveur (`null` = aucun en-tête).</summary>
        public string? Etag { get; init; }

        /// <summary>Le serveur répond 200 quoi qu'on lui demande (cas 2 du §3.4).</summary>
        public bool IgnoreRange { get; init; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri?.ToString() ?? "";
            if (url.EndsWith(".onnx", StringComparison.Ordinal))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                { Content = new ByteArrayContent(new byte[2048]) });

            long? start = request.Headers.Range?.Ranges.FirstOrDefault()?.From;
            Ranges.Add(start);

            HttpResponseMessage response;
            if (start is > 0 && !IgnoreRange)
            {
                long from = start.Value;
                if (from >= _archive.LongLength)
                {
                    // La plage demandée n'existe pas : le partiel dépasse l'archive.
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.RequestedRangeNotSatisfiable));
                }

                response = new HttpResponseMessage(HttpStatusCode.PartialContent)
                { Content = Body(_archive[(int)from..]) };
                response.Content.Headers.ContentRange =
                    new ContentRangeHeaderValue(from, _archive.LongLength - 1, _archive.LongLength);
            }
            else
            {
                response = new HttpResponseMessage(HttpStatusCode.OK) { Content = Body(_archive) };
            }

            if (Etag is not null) response.Headers.ETag = new EntityTagHeaderValue(Etag);
            return Task.FromResult(response);
        }

        /// <summary>Le corps servi : un point d'entrée pour les scénarios qui coupent.</summary>
        protected virtual HttpContent Body(byte[] bytes) => new ByteArrayContent(bytes);
    }

    /// <summary>Le même serveur, mais la connexion meurt après quelques milliers
    /// d'octets — la coupure ordinaire d'un premier lancement.</summary>
    private sealed class CuttingServer : ArchiveServer
    {
        private readonly int _after;

        public CuttingServer(byte[] archive, int after) : base(archive) => _after = after;

        protected override HttpContent Body(byte[] bytes)
            => new StreamContent(new CutStream(bytes, _after));
    }

    /// <summary>Flux qui rend <c>_after</c> octets puis meurt en <see cref="IOException"/>
    /// — cause `Network` existante, inchangée.</summary>
    private sealed class CutStream : Stream
    {
        private readonly byte[] _bytes;
        private readonly int _after;
        private int _served;

        public CutStream(byte[] bytes, int after)
        {
            _bytes = bytes;
            _after = after;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_served >= _after) throw new IOException("Connexion interrompue (test).");
            int n = Math.Min(Math.Min(buffer.Length, _after - _served), _bytes.Length - _served);
            _bytes.AsMemory(_served, n).CopyTo(buffer);
            _served += n;
            return ValueTask.FromResult(n);
        }

        public override int Read(byte[] buffer, int offset, int count)
            => ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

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
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
