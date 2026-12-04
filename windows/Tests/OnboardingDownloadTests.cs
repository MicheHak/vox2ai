// Tests/OnboardingDownloadTests.cs — l'écran d'attente CONDITIONNEL du parcours (§17.4, ⟳)
// et l'écran de panne réseau (§17.5 point 3).
//
// Quatre contrats, et ce sont EUX qui coûteraient cher s'ils cédaient :
//
//   1. l'écran n'apparaît QUE si la première dictée est atteinte avant la fin du
//      téléchargement — sur une connexion correcte, il ne se montre jamais (§17.3 point 1) ;
//   2. ce qui s'affiche est la progression RÉELLE rendue par l'installation (§3.4), et une
//      cause d'échec s'affiche TELLE QUELLE (`Describe`), jamais devinée ;
//   3. `AlreadyRunning` ne lance JAMAIS une seconde tentative : le verrou `install.lock`
//      (§3.4 point 7) reste la seule autorité sur la concurrence — le parcours l'observe ;
//   4. une tentative qui jette ne fait pas tomber le parcours : la cause se CLASSE par la
//      fonction pure du §3.4.
//
// Aucun réseau, aucun disque, aucune fenêtre : l'installation est un DÉLÉGUÉ (doctrine
// `BuildInvocation`, Annexe D 92-93). Le verrou `models\install.lock` n'est jamais touché
// par cette suite — l'éprouver reviendrait à le mettre à l'épreuve au lieu de l'observer.

using System.Net.Http;
using VoxLocal.Core;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class OnboardingDownloadTests
{
    private readonly Logger _log = TestLog.Create();

    /// <summary>Toutes les causes d'échec du §3.4 — les sept que l'utilisateur doit pouvoir
    /// distinguer, plus les trois que `Classify` peut rendre. `None` n'en est pas une.</summary>
    public static IEnumerable<object[]> AllCauses()
        => Enum.GetValues<ModelInstallIssue>()
            .Where(cause => cause != ModelInstallIssue.None)
            .Select(cause => new object[] { cause });

    // ------------------------------------------------------------- ① l'écran conditionnel

    [Fact]
    public void Le_modele_deja_pret_saute_l_ecran_d_attente()
    {
        // Rien n'a jamais tourné : c'est l'installation PRÉEXISTANTE qui rend le modèle
        // prêt (§3.5), et l'écran d'attente n'a alors aucune raison d'exister.
        using var download = new OnboardingDownload(_log, NeverCalled, modelAlreadyInstalled: true);

        Assert.True(download.ModelReady);
        Assert.Equal(
            OnboardingScreen.Dictation,
            OnboardingFlow.NextStep(OnboardingScreen.Hotkey, State(download)));
    }

    [Fact]
    public async Task Un_telechargement_en_cours_fait_apparaitre_l_ecran_d_attente()
    {
        var installation = new FakeInstallation();
        using var download = new OnboardingDownload(_log, installation.InstallerAsync);

        Assert.True(download.Start());
        Assert.Equal(DownloadState.IsRunning, download.State);
        Assert.False(download.ModelReady);

        // La première dictée est atteinte AVANT la fin : l'écran d'attente s'insère.
        Assert.Equal(
            OnboardingScreen.Waiting,
            OnboardingFlow.NextStep(OnboardingScreen.Hotkey, State(download)));

        installation.Complete(ModelInstallIssue.None);
        await download.Attempt!;
    }

    [Fact]
    public async Task L_ecran_d_attente_est_quitte_a_la_completion()
    {
        var installation = new FakeInstallation();
        using var download = new OnboardingDownload(_log, installation.InstallerAsync);
        var finishes = 0;
        download.Finished += (_, _) => finishes++;

        download.Start();
        installation.Complete(ModelInstallIssue.None);
        await download.Attempt!;

        Assert.Equal(1, finishes);
        Assert.Equal(DownloadState.Succeeded, download.State);
        Assert.True(download.ModelReady);
        Assert.False(download.FailureScreen);

        // La sortie de l'attente : le parcours reprend son chemin nominal (§17.3).
        Assert.Equal(
            OnboardingScreen.Dictation,
            OnboardingFlow.NextStep(OnboardingScreen.Waiting, State(download)));
        Assert.Equal(
            OnboardingScreen.Dictation,
            OnboardingFlow.NextStep(OnboardingScreen.Hotkey, State(download)));
    }

    [Fact]
    public void Le_telechargement_ne_part_qu_une_fois()
    {
        var installation = new FakeInstallation();
        using var download = new OnboardingDownload(_log, installation.InstallerAsync);

        Assert.True(download.Start());
        Assert.False(download.Start());
        Assert.Equal(1, installation.Attempts);
    }

    [Fact]
    public void Le_modele_deja_installe_ne_lance_aucune_tentative()
    {
        var installation = new FakeInstallation();
        using var download = new OnboardingDownload(_log, installation.InstallerAsync, modelAlreadyInstalled: true);

        Assert.False(download.Start());
        Assert.Equal(0, installation.Attempts);
    }

    // ------------------------------------------------------------------ ② la progression

    [Fact]
    public async Task La_progression_affichee_est_celle_que_rend_l_installation()
    {
        var installation = new FakeInstallation();
        using var download = new OnboardingDownload(_log, installation.InstallerAsync);
        var progressEvents = 0;
        download.Progressed += (_, _) => progressEvents++;

        // Avant le premier rapport : indéterminée, et l'écran ne montre aucun chiffre.
        Assert.Equal(-1, download.Percent);

        download.Start();
        installation.ReportProgress("Téléchargement du modèle…", 42);

        Assert.Equal(42, download.Percent);
        Assert.Equal("Téléchargement du modèle…", download.Phase);
        Assert.Equal(2, progressEvents);

        installation.Complete(ModelInstallIssue.None);
        await download.Attempt!;
        Assert.Equal(100, download.Percent);
    }

    // --------------------------------------------------------------------- ③ les causes

    [Theory]
    [MemberData(nameof(AllCauses))]
    public async Task Chaque_cause_affiche_son_libelle_tel_quel(ModelInstallIssue cause)
    {
        var installation = new FakeInstallation();
        using var download = new OnboardingDownload(_log, installation.InstallerAsync);

        download.Start();

        // Le double rend un libellé CONTREFAIT : si l'écran le reprenait, une cause
        // pourrait s'afficher avec un texte que `Describe` n'a jamais écrit (§17.4, ⟳).
        installation.FinishWithMessage(cause, "libellé contrefait");
        await download.Attempt!;

        Assert.Equal(DownloadState.Failed, download.State);
        Assert.True(download.FailureScreen);
        Assert.Equal(cause, download.Cause);
        Assert.Equal(ModelDownloader.Describe(cause), download.Message);
        Assert.NotEqual("libellé contrefait", download.Message);
        Assert.False(string.IsNullOrWhiteSpace(download.Message));
    }

    [Fact]
    public void Le_titre_de_panne_ne_devine_jamais_la_cause()
    {
        // « Connexion interrompue » ne se dit que si la connexion est en cause : l'annoncer
        // à qui a le disque plein enverrait chercher un coupable inexistant (§17.5 point 3).
        Assert.Equal("Parcours_Reseau_Titre", OnboardingDownload.TitleKey(ModelInstallIssue.Network));
        Assert.Equal("Parcours_Reseau_Titre", OnboardingDownload.TitleKey(ModelInstallIssue.TimedOut));

        foreach (var cause in Enum.GetValues<ModelInstallIssue>())
        {
            if (cause is ModelInstallIssue.Network or ModelInstallIssue.TimedOut) continue;
            Assert.Equal("Parcours_Attente_Panne_Titre", OnboardingDownload.TitleKey(cause));
        }
    }

    [Fact]
    public void Le_sous_titre_de_panne_ne_dit_le_chiffre_que_s_il_est_connu()
    {
        Assert.Equal("Parcours_Attente_Panne_SousTitre_Format", OnboardingDownload.SubtitleKey(68));
        Assert.Equal("Parcours_Attente_Panne_SousTitre_Format", OnboardingDownload.SubtitleKey(0));
        Assert.Equal("Parcours_Attente_Panne_SousTitre", OnboardingDownload.SubtitleKey(-1));
    }

    [Fact]
    public async Task Une_exception_du_transport_est_classee_et_ne_fait_pas_tomber_le_parcours()
    {
        var installation = new FakeInstallation();
        using var download = new OnboardingDownload(_log, installation.InstallerAsync);

        download.Start();
        installation.Throw(new HttpRequestException("coupure"));
        await download.Attempt!;

        Assert.Equal(DownloadState.Failed, download.State);
        Assert.Equal(ModelInstallIssue.Network, download.Cause);
        Assert.Equal(ModelDownloader.Describe(ModelInstallIssue.Network), download.Message);
    }

    // ------------------------------------------------------------------- ④ « Réessayer »

    [Fact]
    public async Task AlreadyRunning_ne_lance_pas_une_seconde_tentative()
    {
        var installation = new FakeInstallation();
        using var download = new OnboardingDownload(_log, installation.InstallerAsync);

        download.Start();
        installation.Complete(ModelInstallIssue.AlreadyRunning);
        await download.Attempt!;

        // Une AUTRE installation tient le verrou (§3.4 point 7) : le parcours l'observe.
        Assert.False(download.CanRetry);
        Assert.False(download.Retry());
        Assert.Equal(1, installation.Attempts);
    }

    [Fact]
    public async Task Une_autre_cause_autorise_bien_une_relance()
    {
        var installation = new FakeInstallation();
        using var download = new OnboardingDownload(_log, installation.InstallerAsync);

        download.Start();
        installation.Complete(ModelInstallIssue.Network);
        await download.Attempt!;

        Assert.True(download.CanRetry);
        Assert.True(download.Retry());
        Assert.Equal(2, installation.Attempts);
        Assert.Equal(DownloadState.IsRunning, download.State);
        Assert.Equal(ModelInstallIssue.None, download.Cause);

        installation.Complete(ModelInstallIssue.None);
        await download.Attempt!;
        Assert.True(download.ModelReady);
    }

    [Fact]
    public void Il_n_y_a_rien_a_relancer_tant_que_rien_n_a_echoue()
    {
        Assert.False(OnboardingDownload.RetryAllowed(DownloadState.NotStarted, ModelInstallIssue.None));
        Assert.False(OnboardingDownload.RetryAllowed(DownloadState.IsRunning, ModelInstallIssue.None));
        Assert.False(OnboardingDownload.RetryAllowed(DownloadState.Succeeded, ModelInstallIssue.None));
        Assert.False(OnboardingDownload.RetryAllowed(DownloadState.Failed, ModelInstallIssue.AlreadyRunning));
        Assert.True(OnboardingDownload.RetryAllowed(DownloadState.Failed, ModelInstallIssue.DiskFull));
    }

    [Fact]
    public void Le_modele_n_est_pret_qu_installe_ou_reussi()
    {
        Assert.True(OnboardingDownload.IsModelReady(DownloadState.NotStarted, alreadyInstalled: true));
        Assert.True(OnboardingDownload.IsModelReady(DownloadState.Succeeded, alreadyInstalled: false));
        Assert.False(OnboardingDownload.IsModelReady(DownloadState.IsRunning, alreadyInstalled: false));
        Assert.False(OnboardingDownload.IsModelReady(DownloadState.Failed, alreadyInstalled: false));
    }

    // ------------------------------------------------------------------------ l'outillage

    private static OnboardingState State(OnboardingDownload download)
        => new(download.ModelReady, HotkeyInConflict: false, AiConfigured: false);

    private static Task<ModelInstallResult> NeverCalled(
        IProgress<string> phase, IProgress<double> percent, CancellationToken token)
    {
        Assert.Fail("Aucune installation ne devait partir.");
        return Task.FromResult(new ModelInstallResult(ModelInstallIssue.None, ""));
    }

    /// <summary>
    /// Une installation FEINTE (§3.4) : elle ne touche ni au réseau, ni au disque, ni au
    /// verrou `install.lock`. Le test décide du moment où elle rapporte et du moment où
    /// elle se termine — sans quoi « en cours » n'aurait aucun instant observable.
    /// </summary>
    private sealed class FakeInstallation
    {
        private TaskCompletionSource<ModelInstallResult>? _finished;
        private IProgress<string>? _phase;
        private IProgress<double>? _percent;

        public int Attempts { get; private set; }

        public Task<ModelInstallResult> InstallerAsync(
            IProgress<string> phase, IProgress<double> percent, CancellationToken token)
        {
            Attempts++;
            _phase = phase;
            _percent = percent;
            _finished = new TaskCompletionSource<ModelInstallResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            return _finished.Task;
        }

        public void ReportProgress(string phase, double percent)
        {
            _phase!.Report(phase);
            _percent!.Report(percent);
        }

        /// <summary>Termine la tentative avec le libellé que `Describe` écrit — le cas
        /// nominal de `DownloadAndInstallAsync`.</summary>
        public void Complete(ModelInstallIssue cause)
            => FinishWithMessage(cause, ModelDownloader.Describe(cause));

        public void FinishWithMessage(ModelInstallIssue cause, string message)
            => _finished!.SetResult(new ModelInstallResult(cause, message));

        public void Throw(Exception error) => _finished!.SetException(error);
    }
}
