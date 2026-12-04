// Tests du flux de mises à jour — §12.5, constat AST-13 de l'audit Astra.
//
// Deux choses sont éprouvées ici, et AUCUN octet ne part sur le réseau :
//   1. la résolution de l'adresse est une fonction PURE (doctrine BuildInvocation) : ce
//      qui décide de l'adresse d'un appel réseau se teste. Un secret dans l'URL est
//      refusé, et le refus ne répète jamais l'adresse — il porterait le secret (§13) ;
//   2. l'état de vérification est exact dans les TROIS cas qui comptent — flux joignable,
//      flux indisponible, paquet inutilisable — grâce à un faux flux injecté. Le fail-open
//      du §13 reste strict : rien ne lève, la dictée n'est jamais concernée.
using System.Globalization;
using System.IO;
using System.Net.Http;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class UpdateFeedTests
{
    // ─── Résolution de l'adresse (fonction pure) ─────────────────────────────

    [Fact]
    public void HttpsEstAdmisHttpDistantRefuseBoucleLocaleAdmise()
    {
        Assert.True(UpdateFeedResolver.Resolve("https://exemple.test/flux", null).IsUsable);

        var remote = UpdateFeedResolver.Resolve("http://exemple.test/flux", null);
        Assert.False(remote.IsUsable);
        Assert.Contains("HTTPS", remote.Refusal, StringComparison.Ordinal);

        // La boucle locale se reconnaît à IsLoopback, jamais à un nom qui lui ressemble.
        Assert.True(UpdateFeedResolver.Resolve("http://127.0.0.1:8080/flux", null).IsUsable);
        Assert.True(UpdateFeedResolver.Resolve("http://localhost/flux", null).IsUsable);
        Assert.True(UpdateFeedResolver.Resolve("http://[::1]/flux", null).IsUsable);
        Assert.False(UpdateFeedResolver.Resolve("http://localhost.exemple.test/flux", null).IsUsable);

        // Un dossier local reste possible (flux de recette, docs/PLAN-AUTOUPDATE.md).
        Assert.True(UpdateFeedResolver.Resolve(@"C:\flux-voxlocal", null).IsUsable);

        // Adresse relative, vide, schéma exotique.
        Assert.False(UpdateFeedResolver.Resolve("releases/latest", null).IsUsable);
        Assert.False(UpdateFeedResolver.Resolve("   ", null).IsUsable);
        Assert.False(UpdateFeedResolver.Resolve("ftp://exemple.test/flux", null).IsUsable);
    }

    [Fact]
    public void UnSecretDansLAdresseEstRefuseEtJamaisRepeteDansLeRefus()
    {
        const string token = "ghp_JETON_FACTICE_DE_TEST_0123456789";

        var userinfo = UpdateFeedResolver.Resolve($"https://{token}@exemple.test/flux", null);
        Assert.False(userinfo.IsUsable);
        Assert.DoesNotContain(token, userinfo.Refusal, StringComparison.Ordinal);

        var parameter = UpdateFeedResolver.Resolve($"https://exemple.test/flux?access_token={token}", null);
        Assert.False(parameter.IsUsable);
        Assert.DoesNotContain(token, parameter.Refusal, StringComparison.Ordinal);

        // Autres formes du même geste de commodité.
        Assert.False(UpdateFeedResolver.Resolve("https://exemple.test/flux?token=x", null).IsUsable);
        Assert.False(UpdateFeedResolver.Resolve("https://exemple.test/flux?a=1&PAT=x", null).IsUsable);

        // Un paramètre ordinaire ne gêne pas.
        Assert.True(UpdateFeedResolver.Resolve("https://exemple.test/flux?canal=stable", null).IsUsable);
    }

    [Fact]
    public void LeCanalEstNormaliseEtRemplaceSonJetonDansLAdresse()
    {
        var beta = UpdateFeedResolver.Resolve("https://exemple.test/{channel}/flux", "  BÊTA-2  ");
        Assert.True(beta.IsUsable);
        // « BÊTA-2 » : minuscules, caractères sûrs seulement (le Ê tombe).
        Assert.Equal("bta-2", beta.Configuration!.Channel);
        Assert.Equal("https://exemple.test/bta-2/flux", beta.Configuration.FeedUrl);

        var defaultValue = UpdateFeedResolver.Resolve("https://exemple.test/{channel}/flux", null);
        Assert.Equal(UpdateFeedResolver.DefaultChannel, defaultValue.Configuration!.Channel);
        Assert.Equal("https://exemple.test/stable/flux", defaultValue.Configuration.FeedUrl);

        // Un canal sans aucun caractère retenu retombe sur le défaut, jamais sur du vide.
        Assert.Equal(UpdateFeedResolver.DefaultChannel, UpdateFeedResolver.NormalizeChannel("###"));
        Assert.Equal(32, UpdateFeedResolver.NormalizeChannel(new string('a', 80)).Length);
    }

    [Fact]
    public void LesMetadonneesDuBuildPrimentSurLeRepli()
    {
        var metadata = new[]
        {
            new KeyValuePair<string, string?>(UpdateFeedResolver.UrlMetadataKey, "https://build.test/{channel}/flux"),
            new KeyValuePair<string, string?>(UpdateFeedResolver.ChannelMetadataKey, "beta"),
        };

        var fromBuild = UpdateFeedResolver.FromMetadata(metadata, "https://repli.test/flux");
        Assert.Equal("https://build.test/beta/flux", fromBuild.Configuration!.FeedUrl);

        // Build sans métadonnées : le repli de l'appelant, et l'application reste à jour.
        var fallback = UpdateFeedResolver.FromMetadata(Array.Empty<KeyValuePair<string, string?>>(), "https://repli.test/flux");
        Assert.Equal("https://repli.test/flux", fallback.Configuration!.FeedUrl);

        // Sans repli non plus : un état, pas une exception.
        var nothing = UpdateFeedResolver.FromMetadata(Array.Empty<KeyValuePair<string, string?>>(), null);
        Assert.False(nothing.IsUsable);
    }

    /// <summary>
    /// L'assembly de production PORTE réellement sa configuration de flux : c'est ce que
    /// pose VoxLocal.csproj (§12.5, AST-13). Sans ces métadonnées, l'adresse redeviendrait
    /// une valeur du code — le défaut même que l'audit reproche.
    /// </summary>
    [Fact]
    public void LAssemblyDeProductionPorteSaConfigurationDeFlux()
    {
        var resolution = UpdateFeedResolver.FromAssembly(typeof(UpdateService).Assembly, fallbackUrl: null);

        Assert.True(resolution.IsUsable, resolution.Refusal);
        Assert.StartsWith("https://", resolution.Configuration!.FeedUrl, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(resolution.Configuration.Channel));
    }

    // ─── État de vérification (faux flux, zéro réseau) ───────────────────────

    private static readonly DateTimeOffset Instant =
        new(2026, 9, 11, 10, 30, 0, TimeSpan.FromHours(2));

    private static UpdateService Service(FakeFeed feed, string url = "https://exemple.test/flux") =>
        new(TestLog.Create(), UpdateFeedResolver.Resolve(url, "stable"),
            _ => feed, () => Instant);

    [Fact]
    public async Task FluxJoignableProposePuisTelechargeLaVersionAcceptee()
    {
        var feed = new FakeFeed { Candidate = new UpdateCandidate("1.3.0", Payload: null) };
        var service = Service(feed);
        var announcements = new List<UpdateCheckState>();
        service.StatusChanged += announcements.Add;
        var available = new List<string>();
        service.UpdateAvailable += available.Add;
        var ready = 0;
        service.UpdateDownloaded += () => ready++;

        await service.CheckForUpdateAsync();

        Assert.Equal(UpdateCheckOutcome.UpdateAvailable, service.Status.Outcome);
        Assert.Equal("1.3.0", service.Status.ReadyVersion);
        Assert.True(service.HasAvailableUpdate);
        Assert.False(service.HasPendingUpdate);
        Assert.Single(available);
        Assert.Equal("1.3.0", available[0]);
        Assert.Equal(0, feed.Downloads);

        var progression = new SyncProgress();
        var result = await service.DownloadAvailableAsync(progression);

        Assert.Equal(UpdateDownloadOutcome.Ready, result);
        Assert.Equal(UpdateCheckOutcome.UpdateReady, service.Status.Outcome);
        Assert.Equal("1.3.0", service.Status.ReadyVersion);
        Assert.Equal(Instant, service.Status.LastAttempt);
        Assert.False(service.HasAvailableUpdate);
        Assert.True(service.HasPendingUpdate);
        Assert.Equal(1, ready);
        Assert.Equal(3, announcements.Count);
        Assert.Equal(
            new[] { UpdateCheckOutcome.UpdateAvailable, UpdateCheckOutcome.Downloading, UpdateCheckOutcome.UpdateReady },
            announcements.Select(a => a.Outcome));
        Assert.Equal(1, feed.Downloads);
        Assert.Collection(
            progression.Values,
            value => Assert.Equal(0, value),
            value => Assert.Equal(100, value));

        // L'accord applique bien CE candidat et demande sa relance (§12.5).
        service.ApplyPendingOnExit(restart: true);
        Assert.Same(feed.Candidate, feed.Applied);
        Assert.True(feed.Restart);
    }

    [Fact]
    public async Task AucuneNouvelleVersionRendAJourSansRienTelecharger()
    {
        var feed = new FakeFeed { Candidate = null };
        var service = Service(feed);

        await service.CheckForUpdateAsync();

        Assert.Equal(UpdateCheckOutcome.UpToDate, service.Status.Outcome);
        Assert.Null(service.Status.ReadyVersion);
        Assert.False(service.HasPendingUpdate);
        Assert.Equal(0, feed.Downloads);
    }

    /// <summary>
    /// Flux injoignable (le cas vécu depuis juillet, Annexe D 141) : rien ne lève, rien
    /// n'est bloqué — mais l'issue est désormais un ÉTAT, pas seulement une ligne de
    /// journal que personne ne lit.
    /// </summary>
    [Fact]
    public async Task FluxIndisponibleRendVerificationImpossibleSansLever()
    {
        var feed = new FakeFeed { CheckFailure = new HttpRequestException("404 (test)") };
        var service = Service(feed);

        await service.CheckForUpdateAsync();   // ne doit pas lever

        Assert.Equal(UpdateCheckOutcome.Unavailable, service.Status.Outcome);
        Assert.Equal(Instant, service.Status.LastAttempt);
        Assert.Null(service.Status.ReadyVersion);
        Assert.False(service.HasPendingUpdate);

        // Rien à appliquer à la fermeture : une vérification ratée n'installe rien.
        service.ApplyPendingOnExit();
        Assert.Null(feed.Applied);
    }

    /// <summary>
    /// Paquet inutilisable : distinct du flux injoignable. L'utilisateur doit pouvoir
    /// séparer « je ne vois plus les mises à jour » de « celle que je vois ne s'installe
    /// pas » — et l'installation courante reste entière dans les deux cas.
    /// </summary>
    [Fact]
    public async Task PaquetInvalideEstDistinctDUnFluxIndisponible()
    {
        var feed = new FakeFeed
        {
            Candidate = new UpdateCandidate("1.3.0", Payload: null),
            DownloadFailure = new InvalidDataException("paquet tronqué (test)"),
        };
        var service = Service(feed);
        var ready = 0;
        service.UpdateDownloaded += () => ready++;

        await service.CheckForUpdateAsync();
        var result = await service.DownloadAvailableAsync(progress: null);

        Assert.Equal(UpdateDownloadOutcome.Failed, result);
        Assert.Equal(UpdateCheckOutcome.PackageRejected, service.Status.Outcome);
        Assert.Equal("1.3.0", service.Status.ReadyVersion);
        Assert.False(service.HasPendingUpdate);
        Assert.Equal(0, ready);

        service.ApplyPendingOnExit();
        Assert.Null(feed.Applied);
    }

    [Fact]
    public async Task InstallationNonVelopackNInterrogeRien()
    {
        var feed = new FakeFeed { IsInstalled = false, Candidate = new UpdateCandidate("1.3.0", null) };
        var service = Service(feed);

        await service.CheckForUpdateAsync();

        Assert.Equal(UpdateCheckOutcome.NotApplicable, service.Status.Outcome);
        Assert.Equal(0, feed.Checks);
    }

    /// <summary>Une adresse refusée ne contacte RIEN : la fabrique n'est même pas appelée.</summary>
    [Fact]
    public async Task FluxNonConfigureNeFabriqueMemePasDeFlux()
    {
        var factories = 0;
        var service = new UpdateService(
            TestLog.Create(),
            UpdateFeedResolver.Resolve("http://exemple.test/flux", null),   // HTTP distant : refusé
            _ => { factories++; return new FakeFeed(); },
            () => Instant);

        await service.CheckForUpdateAsync();

        Assert.Equal(0, factories);
        Assert.Equal(UpdateCheckOutcome.NotConfigured, service.Status.Outcome);
        Assert.Null(service.Channel);
    }

    // ─── Mise en mots pour les Paramètres (fonction pure) ────────────────────

    [Fact]
    public void LEtatAfficheDitLIssueEtNAlarmeJamais()
    {
        var fr = CultureInfo.InvariantCulture;

        var never = UpdateStatusPresenter.Describe(UpdateCheckState.Never, fr);
        Assert.Contains("pas encore", never, StringComparison.Ordinal);

        var upToDate = UpdateStatusPresenter.Describe(
            new UpdateCheckState(UpdateCheckOutcome.UpToDate, Instant, null), fr);
        Assert.Contains("à jour", upToDate, StringComparison.Ordinal);

        var available = UpdateStatusPresenter.Describe(
            new UpdateCheckState(UpdateCheckOutcome.UpdateAvailable, Instant, "1.3.0"), fr);
        Assert.Contains("1.3.0", available, StringComparison.Ordinal);

        var download = UpdateStatusPresenter.Describe(
            new UpdateCheckState(UpdateCheckOutcome.Downloading, Instant, "1.3.0"), fr);
        Assert.Contains("Téléchargement", download, StringComparison.Ordinal);

        var ready = UpdateStatusPresenter.Describe(
            new UpdateCheckState(UpdateCheckOutcome.UpdateReady, Instant, "1.3.0"), fr);
        Assert.Contains("1.3.0", ready, StringComparison.Ordinal);
        Assert.Contains("fermeture", ready, StringComparison.Ordinal);

        // Les deux empêchements se distinguent, et disent que l'application fonctionne.
        var unavailable = UpdateStatusPresenter.Describe(
            new UpdateCheckState(UpdateCheckOutcome.Unavailable, Instant, null), fr);
        var package = UpdateStatusPresenter.Describe(
            new UpdateCheckState(UpdateCheckOutcome.PackageRejected, Instant, "1.3.0"), fr);
        Assert.NotEqual(unavailable, package);
        Assert.Contains("Vérification impossible", unavailable, StringComparison.Ordinal);
        Assert.Contains("fonctionne normalement", unavailable, StringComparison.Ordinal);
        Assert.Contains("fonctionne normalement", package, StringComparison.Ordinal);
        Assert.Contains("1.3.0", package, StringComparison.Ordinal);

        // Aucune formule d'alerte : c'est une information consultable (§7.13.5).
        foreach (var text in new[] { never, upToDate, available, download, ready, unavailable, package })
        {
            Assert.DoesNotContain("Erreur", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("échec", text, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task AnnulerLeTelechargementConserveLaProposition()
    {
        var feed = new FakeFeed { Candidate = new UpdateCandidate("1.3.0", Payload: null) };
        var service = Service(feed);
        await service.CheckForUpdateAsync();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var result = await service.DownloadAvailableAsync(progress: null, cancellation.Token);

        Assert.Equal(UpdateDownloadOutcome.Canceled, result);
        Assert.Equal(UpdateCheckOutcome.UpdateAvailable, service.Status.Outcome);
        Assert.True(service.HasAvailableUpdate);
        Assert.False(service.HasPendingUpdate);
    }

    /// <summary>Faux flux : ni Velopack, ni réseau, ni disque.</summary>
    private sealed class FakeFeed : IUpdateFeed
    {
        public bool IsInstalled { get; set; } = true;
        public UpdateCandidate? Candidate { get; set; }
        public Exception? CheckFailure { get; set; }
        public Exception? DownloadFailure { get; set; }
        public int Checks { get; private set; }
        public int Downloads { get; private set; }
        public UpdateCandidate? Applied { get; private set; }
        public bool Restart { get; private set; }

        public Task<UpdateCandidate?> CheckAsync()
        {
            Checks++;
            if (CheckFailure is not null) return Task.FromException<UpdateCandidate?>(CheckFailure);
            return Task.FromResult(Candidate);
        }

        public Task DownloadAsync(
            UpdateCandidate candidate,
            IProgress<int>? progress,
            CancellationToken cancellationToken)
        {
            Downloads++;
            if (cancellationToken.IsCancellationRequested)
                return Task.FromCanceled(cancellationToken);
            progress?.Report(0);
            progress?.Report(100);
            return DownloadFailure is not null
                ? Task.FromException(DownloadFailure)
                : Task.CompletedTask;
        }

        public void ApplyOnExit(UpdateCandidate candidate, bool restart)
        {
            Applied = candidate;
            Restart = restart;
        }
    }

    private sealed class SyncProgress : IProgress<int>
    {
        public List<int> Values { get; } = [];

        public void Report(int value) => Values.Add(value);
    }
}
