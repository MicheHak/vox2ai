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
    public static IEnumerable<object[]> ToutesLesCauses()
        => Enum.GetValues<ModelInstallIssue>()
            .Where(cause => cause != ModelInstallIssue.None)
            .Select(cause => new object[] { cause });

    // ------------------------------------------------------------- ① l'écran conditionnel

    [Fact]
    public void Le_modele_deja_pret_saute_l_ecran_d_attente()
    {
        // Rien n'a jamais tourné : c'est l'installation PRÉEXISTANTE qui rend le modèle
        // prêt (§3.5), et l'écran d'attente n'a alors aucune raison d'exister.
        using var telechargement = new OnboardingDownload(_log, JamaisAppelee, modeleDejaInstalle: true);

        Assert.True(telechargement.ModelePret);
        Assert.Equal(
            OnboardingScreen.Dictee,
            OnboardingFlow.NextStep(OnboardingScreen.Touche, Etat(telechargement)));
    }

    [Fact]
    public async Task Un_telechargement_en_cours_fait_apparaitre_l_ecran_d_attente()
    {
        var installation = new InstallationFeinte();
        using var telechargement = new OnboardingDownload(_log, installation.InstallerAsync);

        Assert.True(telechargement.Demarrer());
        Assert.Equal(TelechargementEtat.EnCours, telechargement.Etat);
        Assert.False(telechargement.ModelePret);

        // La première dictée est atteinte AVANT la fin : l'écran d'attente s'insère.
        Assert.Equal(
            OnboardingScreen.Attente,
            OnboardingFlow.NextStep(OnboardingScreen.Touche, Etat(telechargement)));

        installation.Terminer(ModelInstallIssue.None);
        await telechargement.Tentative!;
    }

    [Fact]
    public async Task L_ecran_d_attente_est_quitte_a_la_completion()
    {
        var installation = new InstallationFeinte();
        using var telechargement = new OnboardingDownload(_log, installation.InstallerAsync);
        var fins = 0;
        telechargement.Fini += (_, _) => fins++;

        telechargement.Demarrer();
        installation.Terminer(ModelInstallIssue.None);
        await telechargement.Tentative!;

        Assert.Equal(1, fins);
        Assert.Equal(TelechargementEtat.Reussi, telechargement.Etat);
        Assert.True(telechargement.ModelePret);
        Assert.False(telechargement.EcranDePanne);

        // La sortie de l'attente : le parcours reprend son chemin nominal (§17.3).
        Assert.Equal(
            OnboardingScreen.Dictee,
            OnboardingFlow.NextStep(OnboardingScreen.Attente, Etat(telechargement)));
        Assert.Equal(
            OnboardingScreen.Dictee,
            OnboardingFlow.NextStep(OnboardingScreen.Touche, Etat(telechargement)));
    }

    [Fact]
    public void Le_telechargement_ne_part_qu_une_fois()
    {
        var installation = new InstallationFeinte();
        using var telechargement = new OnboardingDownload(_log, installation.InstallerAsync);

        Assert.True(telechargement.Demarrer());
        Assert.False(telechargement.Demarrer());
        Assert.Equal(1, installation.Tentatives);
    }

    [Fact]
    public void Le_modele_deja_installe_ne_lance_aucune_tentative()
    {
        var installation = new InstallationFeinte();
        using var telechargement = new OnboardingDownload(_log, installation.InstallerAsync, modeleDejaInstalle: true);

        Assert.False(telechargement.Demarrer());
        Assert.Equal(0, installation.Tentatives);
    }

    // ------------------------------------------------------------------ ② la progression

    [Fact]
    public async Task La_progression_affichee_est_celle_que_rend_l_installation()
    {
        var installation = new InstallationFeinte();
        using var telechargement = new OnboardingDownload(_log, installation.InstallerAsync);
        var avances = 0;
        telechargement.Avance += (_, _) => avances++;

        // Avant le premier rapport : indéterminée, et l'écran ne montre aucun chiffre.
        Assert.Equal(-1, telechargement.Pourcentage);

        telechargement.Demarrer();
        installation.Rapporter("Téléchargement du modèle…", 42);

        Assert.Equal(42, telechargement.Pourcentage);
        Assert.Equal("Téléchargement du modèle…", telechargement.Phase);
        Assert.Equal(2, avances);

        installation.Terminer(ModelInstallIssue.None);
        await telechargement.Tentative!;
        Assert.Equal(100, telechargement.Pourcentage);
    }

    // --------------------------------------------------------------------- ③ les causes

    [Theory]
    [MemberData(nameof(ToutesLesCauses))]
    public async Task Chaque_cause_affiche_son_libelle_tel_quel(ModelInstallIssue cause)
    {
        var installation = new InstallationFeinte();
        using var telechargement = new OnboardingDownload(_log, installation.InstallerAsync);

        telechargement.Demarrer();

        // Le double rend un libellé CONTREFAIT : si l'écran le reprenait, une cause
        // pourrait s'afficher avec un texte que `Describe` n'a jamais écrit (§17.4, ⟳).
        installation.TerminerAvecMessage(cause, "libellé contrefait");
        await telechargement.Tentative!;

        Assert.Equal(TelechargementEtat.Echoue, telechargement.Etat);
        Assert.True(telechargement.EcranDePanne);
        Assert.Equal(cause, telechargement.Cause);
        Assert.Equal(ModelDownloader.Describe(cause), telechargement.Message);
        Assert.NotEqual("libellé contrefait", telechargement.Message);
        Assert.False(string.IsNullOrWhiteSpace(telechargement.Message));
    }

    [Fact]
    public void Le_titre_de_panne_ne_devine_jamais_la_cause()
    {
        // « Connexion interrompue » ne se dit que si la connexion est en cause : l'annoncer
        // à qui a le disque plein enverrait chercher un coupable inexistant (§17.5 point 3).
        Assert.Equal("Parcours_Reseau_Titre", OnboardingDownload.CleDuTitre(ModelInstallIssue.Network));
        Assert.Equal("Parcours_Reseau_Titre", OnboardingDownload.CleDuTitre(ModelInstallIssue.TimedOut));

        foreach (var cause in Enum.GetValues<ModelInstallIssue>())
        {
            if (cause is ModelInstallIssue.Network or ModelInstallIssue.TimedOut) continue;
            Assert.Equal("Parcours_Attente_Panne_Titre", OnboardingDownload.CleDuTitre(cause));
        }
    }

    [Fact]
    public void Le_sous_titre_de_panne_ne_dit_le_chiffre_que_s_il_est_connu()
    {
        Assert.Equal("Parcours_Attente_Panne_SousTitre_Format", OnboardingDownload.CleDuSousTitre(68));
        Assert.Equal("Parcours_Attente_Panne_SousTitre_Format", OnboardingDownload.CleDuSousTitre(0));
        Assert.Equal("Parcours_Attente_Panne_SousTitre", OnboardingDownload.CleDuSousTitre(-1));
    }

    [Fact]
    public async Task Une_exception_du_transport_est_classee_et_ne_fait_pas_tomber_le_parcours()
    {
        var installation = new InstallationFeinte();
        using var telechargement = new OnboardingDownload(_log, installation.InstallerAsync);

        telechargement.Demarrer();
        installation.Jeter(new HttpRequestException("coupure"));
        await telechargement.Tentative!;

        Assert.Equal(TelechargementEtat.Echoue, telechargement.Etat);
        Assert.Equal(ModelInstallIssue.Network, telechargement.Cause);
        Assert.Equal(ModelDownloader.Describe(ModelInstallIssue.Network), telechargement.Message);
    }

    // ------------------------------------------------------------------- ④ « Réessayer »

    [Fact]
    public async Task AlreadyRunning_ne_lance_pas_une_seconde_tentative()
    {
        var installation = new InstallationFeinte();
        using var telechargement = new OnboardingDownload(_log, installation.InstallerAsync);

        telechargement.Demarrer();
        installation.Terminer(ModelInstallIssue.AlreadyRunning);
        await telechargement.Tentative!;

        // Une AUTRE installation tient le verrou (§3.4 point 7) : le parcours l'observe.
        Assert.False(telechargement.PeutReessayer);
        Assert.False(telechargement.Reessayer());
        Assert.Equal(1, installation.Tentatives);
    }

    [Fact]
    public async Task Une_autre_cause_autorise_bien_une_relance()
    {
        var installation = new InstallationFeinte();
        using var telechargement = new OnboardingDownload(_log, installation.InstallerAsync);

        telechargement.Demarrer();
        installation.Terminer(ModelInstallIssue.Network);
        await telechargement.Tentative!;

        Assert.True(telechargement.PeutReessayer);
        Assert.True(telechargement.Reessayer());
        Assert.Equal(2, installation.Tentatives);
        Assert.Equal(TelechargementEtat.EnCours, telechargement.Etat);
        Assert.Equal(ModelInstallIssue.None, telechargement.Cause);

        installation.Terminer(ModelInstallIssue.None);
        await telechargement.Tentative!;
        Assert.True(telechargement.ModelePret);
    }

    [Fact]
    public void Il_n_y_a_rien_a_relancer_tant_que_rien_n_a_echoue()
    {
        Assert.False(OnboardingDownload.RelanceAutorisee(TelechargementEtat.PasDemarre, ModelInstallIssue.None));
        Assert.False(OnboardingDownload.RelanceAutorisee(TelechargementEtat.EnCours, ModelInstallIssue.None));
        Assert.False(OnboardingDownload.RelanceAutorisee(TelechargementEtat.Reussi, ModelInstallIssue.None));
        Assert.False(OnboardingDownload.RelanceAutorisee(TelechargementEtat.Echoue, ModelInstallIssue.AlreadyRunning));
        Assert.True(OnboardingDownload.RelanceAutorisee(TelechargementEtat.Echoue, ModelInstallIssue.DiskFull));
    }

    [Fact]
    public void Le_modele_n_est_pret_qu_installe_ou_reussi()
    {
        Assert.True(OnboardingDownload.ModeleEstPret(TelechargementEtat.PasDemarre, dejaInstalle: true));
        Assert.True(OnboardingDownload.ModeleEstPret(TelechargementEtat.Reussi, dejaInstalle: false));
        Assert.False(OnboardingDownload.ModeleEstPret(TelechargementEtat.EnCours, dejaInstalle: false));
        Assert.False(OnboardingDownload.ModeleEstPret(TelechargementEtat.Echoue, dejaInstalle: false));
    }

    // ------------------------------------------------------------------------ l'outillage

    private static OnboardingState Etat(OnboardingDownload telechargement)
        => new(telechargement.ModelePret, RaccourciEnConflit: false, IaConfiguree: false);

    private static Task<ModelInstallResult> JamaisAppelee(
        IProgress<string> phase, IProgress<double> pourcentage, CancellationToken jeton)
    {
        Assert.Fail("Aucune installation ne devait partir.");
        return Task.FromResult(new ModelInstallResult(ModelInstallIssue.None, ""));
    }

    /// <summary>
    /// Une installation FEINTE (§3.4) : elle ne touche ni au réseau, ni au disque, ni au
    /// verrou `install.lock`. Le test décide du moment où elle rapporte et du moment où
    /// elle se termine — sans quoi « en cours » n'aurait aucun instant observable.
    /// </summary>
    private sealed class InstallationFeinte
    {
        private TaskCompletionSource<ModelInstallResult>? _fin;
        private IProgress<string>? _phase;
        private IProgress<double>? _pourcentage;

        public int Tentatives { get; private set; }

        public Task<ModelInstallResult> InstallerAsync(
            IProgress<string> phase, IProgress<double> pourcentage, CancellationToken jeton)
        {
            Tentatives++;
            _phase = phase;
            _pourcentage = pourcentage;
            _fin = new TaskCompletionSource<ModelInstallResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            return _fin.Task;
        }

        public void Rapporter(string phase, double pourcentage)
        {
            _phase!.Report(phase);
            _pourcentage!.Report(pourcentage);
        }

        /// <summary>Termine la tentative avec le libellé que `Describe` écrit — le cas
        /// nominal de `DownloadAndInstallAsync`.</summary>
        public void Terminer(ModelInstallIssue cause)
            => TerminerAvecMessage(cause, ModelDownloader.Describe(cause));

        public void TerminerAvecMessage(ModelInstallIssue cause, string message)
            => _fin!.SetResult(new ModelInstallResult(cause, message));

        public void Jeter(Exception erreur) => _fin!.SetException(erreur);
    }
}
