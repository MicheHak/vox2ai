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

        var distant = UpdateFeedResolver.Resolve("http://exemple.test/flux", null);
        Assert.False(distant.IsUsable);
        Assert.Contains("HTTPS", distant.Refusal, StringComparison.Ordinal);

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
        const string jeton = "ghp_JETON_FACTICE_DE_TEST_0123456789";

        var userinfo = UpdateFeedResolver.Resolve($"https://{jeton}@exemple.test/flux", null);
        Assert.False(userinfo.IsUsable);
        Assert.DoesNotContain(jeton, userinfo.Refusal, StringComparison.Ordinal);

        var parametre = UpdateFeedResolver.Resolve($"https://exemple.test/flux?access_token={jeton}", null);
        Assert.False(parametre.IsUsable);
        Assert.DoesNotContain(jeton, parametre.Refusal, StringComparison.Ordinal);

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

        var defaut = UpdateFeedResolver.Resolve("https://exemple.test/{channel}/flux", null);
        Assert.Equal(UpdateFeedResolver.DefaultChannel, defaut.Configuration!.Channel);
        Assert.Equal("https://exemple.test/stable/flux", defaut.Configuration.FeedUrl);

        // Un canal sans aucun caractère retenu retombe sur le défaut, jamais sur du vide.
        Assert.Equal(UpdateFeedResolver.DefaultChannel, UpdateFeedResolver.NormalizeChannel("###"));
        Assert.Equal(32, UpdateFeedResolver.NormalizeChannel(new string('a', 80)).Length);
    }

    [Fact]
    public void LesMetadonneesDuBuildPrimentSurLeRepli()
    {
        var metadonnees = new[]
        {
            new KeyValuePair<string, string?>(UpdateFeedResolver.UrlMetadataKey, "https://build.test/{channel}/flux"),
            new KeyValuePair<string, string?>(UpdateFeedResolver.ChannelMetadataKey, "beta"),
        };

        var duBuild = UpdateFeedResolver.FromMetadata(metadonnees, "https://repli.test/flux");
        Assert.Equal("https://build.test/beta/flux", duBuild.Configuration!.FeedUrl);

        // Build sans métadonnées : le repli de l'appelant, et l'application reste à jour.
        var repli = UpdateFeedResolver.FromMetadata(Array.Empty<KeyValuePair<string, string?>>(), "https://repli.test/flux");
        Assert.Equal("https://repli.test/flux", repli.Configuration!.FeedUrl);

        // Sans repli non plus : un état, pas une exception.
        var rien = UpdateFeedResolver.FromMetadata(Array.Empty<KeyValuePair<string, string?>>(), null);
        Assert.False(rien.IsUsable);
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

    private static UpdateService Service(FauxFlux flux, string url = "https://exemple.test/flux") =>
        new(TestLog.Create(), UpdateFeedResolver.Resolve(url, "stable"),
            _ => flux, () => Instant);

    [Fact]
    public async Task FluxJoignableProposePuisTelechargeLaVersionAcceptee()
    {
        var flux = new FauxFlux { Candidat = new UpdateCandidate("1.3.0", Payload: null) };
        var service = Service(flux);
        var annonces = new List<UpdateCheckState>();
        service.StatusChanged += annonces.Add;
        var disponibles = new List<string>();
        service.UpdateAvailable += disponibles.Add;
        var prete = 0;
        service.UpdateDownloaded += () => prete++;

        await service.CheckForUpdateAsync();

        Assert.Equal(UpdateCheckOutcome.UpdateAvailable, service.Status.Outcome);
        Assert.Equal("1.3.0", service.Status.ReadyVersion);
        Assert.True(service.HasAvailableUpdate);
        Assert.False(service.HasPendingUpdate);
        Assert.Single(disponibles);
        Assert.Equal("1.3.0", disponibles[0]);
        Assert.Equal(0, flux.Telechargements);

        var progression = new ProgressionSynchrone();
        var resultat = await service.DownloadAvailableAsync(progression);

        Assert.Equal(UpdateDownloadOutcome.Ready, resultat);
        Assert.Equal(UpdateCheckOutcome.UpdateReady, service.Status.Outcome);
        Assert.Equal("1.3.0", service.Status.ReadyVersion);
        Assert.Equal(Instant, service.Status.LastAttempt);
        Assert.False(service.HasAvailableUpdate);
        Assert.True(service.HasPendingUpdate);
        Assert.Equal(1, prete);
        Assert.Equal(3, annonces.Count);
        Assert.Equal(
            new[] { UpdateCheckOutcome.UpdateAvailable, UpdateCheckOutcome.Downloading, UpdateCheckOutcome.UpdateReady },
            annonces.Select(a => a.Outcome));
        Assert.Equal(1, flux.Telechargements);
        Assert.Collection(
            progression.Valeurs,
            valeur => Assert.Equal(0, valeur),
            valeur => Assert.Equal(100, valeur));

        // L'accord applique bien CE candidat et demande sa relance (§12.5).
        service.ApplyPendingOnExit(restart: true);
        Assert.Same(flux.Candidat, flux.Applique);
        Assert.True(flux.Relance);
    }

    [Fact]
    public async Task AucuneNouvelleVersionRendAJourSansRienTelecharger()
    {
        var flux = new FauxFlux { Candidat = null };
        var service = Service(flux);

        await service.CheckForUpdateAsync();

        Assert.Equal(UpdateCheckOutcome.UpToDate, service.Status.Outcome);
        Assert.Null(service.Status.ReadyVersion);
        Assert.False(service.HasPendingUpdate);
        Assert.Equal(0, flux.Telechargements);
    }

    /// <summary>
    /// Flux injoignable (le cas vécu depuis juillet, Annexe D 141) : rien ne lève, rien
    /// n'est bloqué — mais l'issue est désormais un ÉTAT, pas seulement une ligne de
    /// journal que personne ne lit.
    /// </summary>
    [Fact]
    public async Task FluxIndisponibleRendVerificationImpossibleSansLever()
    {
        var flux = new FauxFlux { EchecVerification = new HttpRequestException("404 (test)") };
        var service = Service(flux);

        await service.CheckForUpdateAsync();   // ne doit pas lever

        Assert.Equal(UpdateCheckOutcome.Unavailable, service.Status.Outcome);
        Assert.Equal(Instant, service.Status.LastAttempt);
        Assert.Null(service.Status.ReadyVersion);
        Assert.False(service.HasPendingUpdate);

        // Rien à appliquer à la fermeture : une vérification ratée n'installe rien.
        service.ApplyPendingOnExit();
        Assert.Null(flux.Applique);
    }

    /// <summary>
    /// Paquet inutilisable : distinct du flux injoignable. L'utilisateur doit pouvoir
    /// séparer « je ne vois plus les mises à jour » de « celle que je vois ne s'installe
    /// pas » — et l'installation courante reste entière dans les deux cas.
    /// </summary>
    [Fact]
    public async Task PaquetInvalideEstDistinctDUnFluxIndisponible()
    {
        var flux = new FauxFlux
        {
            Candidat = new UpdateCandidate("1.3.0", Payload: null),
            EchecTelechargement = new InvalidDataException("paquet tronqué (test)"),
        };
        var service = Service(flux);
        var prete = 0;
        service.UpdateDownloaded += () => prete++;

        await service.CheckForUpdateAsync();
        var resultat = await service.DownloadAvailableAsync(progress: null);

        Assert.Equal(UpdateDownloadOutcome.Failed, resultat);
        Assert.Equal(UpdateCheckOutcome.PackageRejected, service.Status.Outcome);
        Assert.Equal("1.3.0", service.Status.ReadyVersion);
        Assert.False(service.HasPendingUpdate);
        Assert.Equal(0, prete);

        service.ApplyPendingOnExit();
        Assert.Null(flux.Applique);
    }

    [Fact]
    public async Task InstallationNonVelopackNInterrogeRien()
    {
        var flux = new FauxFlux { IsInstalled = false, Candidat = new UpdateCandidate("1.3.0", null) };
        var service = Service(flux);

        await service.CheckForUpdateAsync();

        Assert.Equal(UpdateCheckOutcome.NotApplicable, service.Status.Outcome);
        Assert.Equal(0, flux.Verifications);
    }

    /// <summary>Une adresse refusée ne contacte RIEN : la fabrique n'est même pas appelée.</summary>
    [Fact]
    public async Task FluxNonConfigureNeFabriqueMemePasDeFlux()
    {
        var fabriques = 0;
        var service = new UpdateService(
            TestLog.Create(),
            UpdateFeedResolver.Resolve("http://exemple.test/flux", null),   // HTTP distant : refusé
            _ => { fabriques++; return new FauxFlux(); },
            () => Instant);

        await service.CheckForUpdateAsync();

        Assert.Equal(0, fabriques);
        Assert.Equal(UpdateCheckOutcome.NotConfigured, service.Status.Outcome);
        Assert.Null(service.Channel);
    }

    // ─── Mise en mots pour les Paramètres (fonction pure) ────────────────────

    [Fact]
    public void LEtatAfficheDitLIssueEtNAlarmeJamais()
    {
        var fr = CultureInfo.InvariantCulture;

        var jamais = UpdateStatusPresenter.Describe(UpdateCheckState.Never, fr);
        Assert.Contains("pas encore", jamais, StringComparison.Ordinal);

        var aJour = UpdateStatusPresenter.Describe(
            new UpdateCheckState(UpdateCheckOutcome.UpToDate, Instant, null), fr);
        Assert.Contains("à jour", aJour, StringComparison.Ordinal);

        var disponible = UpdateStatusPresenter.Describe(
            new UpdateCheckState(UpdateCheckOutcome.UpdateAvailable, Instant, "1.3.0"), fr);
        Assert.Contains("1.3.0", disponible, StringComparison.Ordinal);

        var telechargement = UpdateStatusPresenter.Describe(
            new UpdateCheckState(UpdateCheckOutcome.Downloading, Instant, "1.3.0"), fr);
        Assert.Contains("Téléchargement", telechargement, StringComparison.Ordinal);

        var prete = UpdateStatusPresenter.Describe(
            new UpdateCheckState(UpdateCheckOutcome.UpdateReady, Instant, "1.3.0"), fr);
        Assert.Contains("1.3.0", prete, StringComparison.Ordinal);
        Assert.Contains("fermeture", prete, StringComparison.Ordinal);

        // Les deux empêchements se distinguent, et disent que l'application fonctionne.
        var indisponible = UpdateStatusPresenter.Describe(
            new UpdateCheckState(UpdateCheckOutcome.Unavailable, Instant, null), fr);
        var paquet = UpdateStatusPresenter.Describe(
            new UpdateCheckState(UpdateCheckOutcome.PackageRejected, Instant, "1.3.0"), fr);
        Assert.NotEqual(indisponible, paquet);
        Assert.Contains("Vérification impossible", indisponible, StringComparison.Ordinal);
        Assert.Contains("fonctionne normalement", indisponible, StringComparison.Ordinal);
        Assert.Contains("fonctionne normalement", paquet, StringComparison.Ordinal);
        Assert.Contains("1.3.0", paquet, StringComparison.Ordinal);

        // Aucune formule d'alerte : c'est une information consultable (§7.13.5).
        foreach (var texte in new[] { jamais, aJour, disponible, telechargement, prete, indisponible, paquet })
        {
            Assert.DoesNotContain("Erreur", texte, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("échec", texte, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task AnnulerLeTelechargementConserveLaProposition()
    {
        var flux = new FauxFlux { Candidat = new UpdateCandidate("1.3.0", Payload: null) };
        var service = Service(flux);
        await service.CheckForUpdateAsync();
        using var annulation = new CancellationTokenSource();
        annulation.Cancel();

        var resultat = await service.DownloadAvailableAsync(progress: null, annulation.Token);

        Assert.Equal(UpdateDownloadOutcome.Canceled, resultat);
        Assert.Equal(UpdateCheckOutcome.UpdateAvailable, service.Status.Outcome);
        Assert.True(service.HasAvailableUpdate);
        Assert.False(service.HasPendingUpdate);
    }

    /// <summary>Faux flux : ni Velopack, ni réseau, ni disque.</summary>
    private sealed class FauxFlux : IUpdateFeed
    {
        public bool IsInstalled { get; set; } = true;
        public UpdateCandidate? Candidat { get; set; }
        public Exception? EchecVerification { get; set; }
        public Exception? EchecTelechargement { get; set; }
        public int Verifications { get; private set; }
        public int Telechargements { get; private set; }
        public UpdateCandidate? Applique { get; private set; }
        public bool Relance { get; private set; }

        public Task<UpdateCandidate?> CheckAsync()
        {
            Verifications++;
            if (EchecVerification is not null) return Task.FromException<UpdateCandidate?>(EchecVerification);
            return Task.FromResult(Candidat);
        }

        public Task DownloadAsync(
            UpdateCandidate candidate,
            IProgress<int>? progress,
            CancellationToken cancellationToken)
        {
            Telechargements++;
            if (cancellationToken.IsCancellationRequested)
                return Task.FromCanceled(cancellationToken);
            progress?.Report(0);
            progress?.Report(100);
            return EchecTelechargement is not null
                ? Task.FromException(EchecTelechargement)
                : Task.CompletedTask;
        }

        public void ApplyOnExit(UpdateCandidate candidate, bool restart)
        {
            Applique = candidate;
            Relance = restart;
        }
    }

    private sealed class ProgressionSynchrone : IProgress<int>
    {
        public List<int> Valeurs { get; } = [];

        public void Report(int value) => Valeurs.Add(value);
    }
}
