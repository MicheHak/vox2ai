// Tests/MicCheckTests.cs — l'écran ② du parcours de premier lancement (§17.4, ②, §17.5).
//
// Ce que ces tests tiennent, et ce qui coûterait cher s'il cédait :
//
//   1. le bouton « Continuer » s'arme quand on a été ENTENDU, et pas au bout d'un délai —
//      un parcours qui laisse passer un micro muet ne se rattrape qu'à la première dictée
//      ratée, c'est-à-dire trop tard (§17.4, ②) ;
//   2. un micro très faible n'est pas confondu avec un micro muet : le premier se règle
//      tout seul par l'AGC ×15 (§5.3), le second est presque toujours le refus de
//      confidentialité de Windows, qui ne dit RIEN (§17.5 point 1) ;
//   3. l'écran de panne n'accuse jamais un micro avant de l'avoir écouté — il attend que la
//      fenêtre d'observation soit pleine ;
//   4. AUCUN OCTET AUDIO N'EST ÉCRIT SUR DISQUE (§13, non négociable), ni pendant la
//      vérification, ni nulle part dans son code.
//
// Tout se prouve sans micro, sur des fenêtres de RMS synthétiques : le matériel n'est
// jamais la preuve d'une règle (doctrine `BuildInvocation`, Annexe D 92-93). Aucun
// processus n'est lancé non plus — l'ouverture des réglages de Windows est un délégué, et
// c'est la FORME de la demande qui se teste.

using System.IO;
using VoxLocal.Core;
using VoxLocal.Models;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class MicCheckTests : IDisposable
{
    /// <summary>Les extensions qu'un enregistrement audio porterait s'il en existait un.</summary>
    private static readonly string[] ExtensionsAudio = { "*.wav", "*.pcm", "*.raw" };

    /// <summary>Les appels par lesquels un fichier naîtrait — aucun n'a sa place sur le
    /// chemin de la vérification du micro (§13). La persistance du périphérique choisi
    /// (§17.10 point 4) n'en est pas une : elle passe par `SettingsService.Save()`, le
    /// chemin à `PersistResult` du §9.7, et non par une écriture faite à la main.</summary>
    private static readonly string[] ForbiddenWrites =
    {
        "File.", "FileStream", "StreamWriter", "WaveFileWriter", "Directory.Create", "SaveTo",
    };

    private readonly Logger _log = TestLog.Create();
    private readonly string _dir;
    private int _settingsOpened;

    public MicCheckTests()
    {
        // §17.10 point 4 : l'écran ② RETIENT désormais le périphérique choisi (§9.7). Le
        // service de réglages travaille donc sur un dossier jetable — jamais sur le vrai
        // settings.json de qui lance la suite.
        _dir = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort */ }
        GC.SuppressFinalize(this);
    }

    // ------------------------------------------------------------- le verdict (fonction pure)

    [Fact]
    public void Un_silence_total_est_silencieux()
    {
        // Le refus de confidentialité de Windows : le flux existe et ne porte rien.
        Assert.Equal(MicVerdict.Silent, MicCheck.Verdict(ReadingsWindow(45, 0f)));
    }

    [Fact]
    public void Un_souffle_sous_le_plancher_reste_silencieux()
    {
        // Un pilote qui rend des valeurs minuscules n'est pas « entendu » pour autant.
        Assert.Equal(MicVerdict.Silent, MicCheck.Verdict(ReadingsWindow(45, 0.003f)));
    }

    [Fact]
    public void Une_fenetre_vide_est_silencieuse_jamais_entendue()
    {
        // Tant qu'on n'a rien mesuré, personne n'a été entendu : le bouton ne s'arme pas
        // « par défaut ». C'est la borne qui empêche un parcours d'avancer tout seul.
        Assert.Equal(MicVerdict.Silent, MicCheck.Verdict(Array.Empty<float>()));
        Assert.Equal(MicVerdict.Silent, MicCheck.Verdict(null));
    }

    [Fact]
    public void Un_signal_tres_faible_mais_present_est_trop_faible()
    {
        // Le micro de référence sort 1 à 3 % de l'amplitude utile (Annexe D) : avant que
        // l'AGC ne soit monté, c'est faible — mais ce n'est pas du silence.
        Assert.Equal(MicVerdict.TooQuiet, MicCheck.Verdict(ReadingsWindow(45, 0.030f)));
    }

    [Fact]
    public void Un_signal_normal_est_entendu()
    {
        // Sous un gain visant 0,40 de crête (§5.3), la parole tient ce niveau de RMS.
        Assert.Equal(MicVerdict.Heard, MicCheck.Verdict(ReadingsWindow(45, 0.150f)));
    }

    [Fact]
    public void Un_signal_intermittent_est_entendu()
    {
        // La parole est intermittente par nature : les blancs entre les mots sont ceux que
        // le VAD clôt à 400 ms (§5.4). Une MOYENNE retomberait sous le seuil — d'où la
        // crête et le compte.
        var window = ReadingsWindow(45, 0.004f);
        window[6] = 0.220f;
        window[7] = 0.180f;
        window[28] = 0.240f;

        Assert.Equal(MicVerdict.Heard, MicCheck.Verdict(window));
    }

    [Fact]
    public void Une_seule_pointe_ne_suffit_pas_a_armer_le_bouton()
    {
        // Un claquement de porte, une souris posée sur le bureau : une mesure forte isolée
        // n'est pas de la parole. Il en faut deux, soit ~130 ms — une syllabe.
        var window = ReadingsWindow(45, 0.004f);
        window[12] = 0.400f;

        Assert.Equal(MicVerdict.TooQuiet, MicCheck.Verdict(window));
    }

    [Fact]
    public void Une_mesure_aberrante_ne_fait_jamais_jeter()
    {
        // Un verdict de micro ne doit pas pouvoir interrompre le parcours.
        var window = new[] { float.NaN, -1f, 0.200f, 0.210f };
        Assert.Equal(MicVerdict.Heard, MicCheck.Verdict(window));

        Assert.Equal(MicVerdict.Silent, MicCheck.Verdict(new[] { float.NaN, -3f }));
    }

    // ---------------------------------------------------------- l'écran de panne (§17.5)

    [Fact]
    public void La_panne_attend_que_la_fenetre_soit_pleine()
    {
        // Sur les premières mesures, un micro normal est encore silencieux : personne n'a
        // eu le temps de parler. L'accuser là serait une panne inventée.
        Assert.False(MicCheck.FailureToShow(captureOpened: true, MicVerdict.Silent, windowFull: false));
        Assert.True(MicCheck.FailureToShow(captureOpened: true, MicVerdict.Silent, windowFull: true));
    }

    [Fact]
    public void Une_capture_qui_ne_souvre_pas_montre_la_panne_sans_attendre()
    {
        // Il n'y a rien à écouter : attendre trois secondes ne changerait rien.
        Assert.True(MicCheck.FailureToShow(captureOpened: false, MicVerdict.Silent, windowFull: false));
    }

    /// <summary>
    /// Révision du 14/09/2026 (§17.10 point 6) : seul « Entendu » referme l'issue. La
    /// rédaction d'origine tenait `TooQuiet` pour « ça répond, donc ce n'est pas une
    /// panne » — mais un niveau durablement intermédiaire désarmait « Continuer » sans
    /// jamais offrir de sortie, et pouvait tenir cette impasse sans limite.
    /// </summary>
    [Fact]
    public void Un_micro_qui_repond_ne_montre_jamais_la_panne()
    {
        Assert.False(MicCheck.FailureToShow(captureOpened: true, MicVerdict.Heard, windowFull: true));

        // Tant que la fenêtre d'observation n'est pas pleine, on n'accuse personne : un
        // flux normal est encore faible sur les premières mesures.
        Assert.False(MicCheck.FailureToShow(captureOpened: true, MicVerdict.TooQuiet, windowFull: false));

        // Fenêtre pleine et toujours trop faible : l'issue s'ouvre (§17.10 point 6).
        Assert.True(MicCheck.FailureToShow(captureOpened: true, MicVerdict.TooQuiet, windowFull: true));
    }

    [Fact]
    public void Les_reglages_de_confidentialite_sont_une_URI_confiee_au_shell()
    {
        // §17.5 point 1 : `ms-settings:privacy-microphone`, JAMAIS un chemin d'exécutable —
        // il change d'une version de Windows à l'autre, l'URI non. Et `UseShellExecute`
        // n'est pas négociable : une URI de protocole n'est pas un programme.
        var requested = MicCheck.PrivacySettings();

        Assert.Equal("ms-settings:privacy-microphone", requested.FileName);
        Assert.True(requested.UseShellExecute);
        Assert.DoesNotContain(".exe", requested.FileName, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Path.DirectorySeparatorChar, requested.FileName);
    }

    // ------------------------------------------------------- l'écran, mesure après mesure

    [Fact]
    public void Le_bouton_reste_desarme_tant_quon_na_pas_ete_entendu()
    {
        var screen = MicScreen();

        Assert.False(screen.CanContinue);
        for (var i = 0; i < OnboardingMic.ReadingWindow; i++) screen.Measure(0.030f);

        Assert.Equal(MicVerdict.TooQuiet, screen.Verdict);
        Assert.False(screen.CanContinue);

        // §17.10 point 6 (révision du 14/09/2026) : la fenêtre est PLEINE et l'on n'a
        // toujours pas été entendu — l'issue s'ouvre. Avant, le bouton restait désarmé
        // sans que rien ne propose de passer outre, et « Passer » abandonnait tout le
        // reste de l'apprentissage.
        Assert.True(screen.FailureScreen);
    }

    [Fact]
    public void Deux_mesures_fortes_arment_le_bouton()
    {
        var screen = MicScreen();
        screen.Measure(0.004f);
        screen.Measure(0.200f);

        Assert.False(screen.CanContinue);   // une seule : un claquement

        screen.Measure(0.210f);
        Assert.True(screen.CanContinue);
        Assert.Equal(MicVerdict.Heard, screen.Verdict);
    }

    [Fact]
    public void La_fenetre_glisse_le_verdict_ne_se_fige_pas()
    {
        // Sans anneau, « entendu une fois » vaudrait « entendu pour toujours » : l'écran
        // resterait vert sur un micro débranché après la phrase.
        var screen = MicScreen();
        for (var i = 0; i < OnboardingMic.ReadingWindow; i++) screen.Measure(0.150f);
        Assert.Equal(MicVerdict.Heard, screen.Verdict);

        for (var i = 0; i < OnboardingMic.ReadingWindow; i++) screen.Measure(0f);
        Assert.Equal(MicVerdict.Silent, screen.Verdict);
        Assert.True(screen.WindowFull);
        Assert.True(screen.FailureScreen);
    }

    [Fact]
    public void Un_micro_muet_bascule_sur_la_panne_une_fois_ecoute()
    {
        var screen = MicScreen();

        for (var i = 0; i < OnboardingMic.ReadingWindow - 1; i++) screen.Measure(0f);
        Assert.False(screen.FailureScreen);    // pas encore écouté jusqu'au bout

        screen.Measure(0f);
        Assert.True(screen.FailureScreen);
    }

    [Fact]
    public void Une_ouverture_ratee_montre_la_panne_immediatement()
    {
        var screen = MicScreen();
        screen.OpenFailed();

        Assert.False(screen.CaptureOpen);
        Assert.True(screen.FailureScreen);
        Assert.False(screen.CanContinue);
    }

    [Fact]
    public void Changer_de_peripherique_repart_dune_fenetre_vide()
    {
        // Les mesures du micro précédent ne disent rien du nouveau : les garder ferait
        // passer pour « entendu » un périphérique qu'on n'a pas encore écouté.
        var screen = MicScreen();
        for (var i = 0; i < OnboardingMic.ReadingWindow; i++) screen.Measure(0.150f);
        Assert.True(screen.CanContinue);

        screen.OpenSucceeded();

        Assert.Empty(screen.Readings);
        Assert.False(screen.WindowFull);
        Assert.False(screen.CanContinue);
        Assert.False(screen.FailureScreen);
    }

    [Fact]
    public void Continuer_quand_meme_arme_le_bouton_et_referme_la_panne()
    {
        // §17.5 point 1 : on n'enferme personne dont le micro ne répond pas.
        var screen = MicScreen();
        screen.OpenFailed();

        screen.ContinueAnyway();

        Assert.True(screen.CanContinue);
        Assert.False(screen.FailureScreen);
        Assert.False(screen.CaptureOpen);   // on ne prétend pas avoir réparé le micro
    }

    [Fact]
    public void Ouvrir_les_reglages_passe_par_le_delegue_une_fois()
    {
        var screen = MicScreen();

        screen.OpenPrivacySettings();

        Assert.Equal(1, _settingsOpened);
    }

    // ------------------------------------------------------ §13 : rien sur le disque

    [Fact]
    public void La_verification_du_micro_ne_cree_aucun_fichier()
    {
        // Deux preuves, parce qu'aucune ne suffit seule : ce qu'un cycle complet laisse sur
        // le disque (rien), et ce que le code de ce chemin s'autorise à écrire (rien).
        var folder = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);

        var before = TempAudioFiles();
        try
        {
            var screen = MicScreen();
            for (var i = 0; i < OnboardingMic.ReadingWindow * 2; i++)
                screen.Measure(i % 3 == 0 ? 0.180f : 0.004f);

            screen.OpenFailed();
            screen.OpenPrivacySettings();
            screen.ContinueAnyway();
            MicCheck.PrivacySettings();

            Assert.Empty(Directory.GetFileSystemEntries(folder));
            Assert.Equal(before, TempAudioFiles());
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); } catch { /* au mieux */ }
        }

        foreach (var file in new[] { "Core/MicCheck.cs", "Core/OnboardingMic.cs" })
        {
            var text = File.ReadAllText(Path.Combine(RepoRoot(), file));
            var code = WithoutComments(text);

            foreach (var write in ForbiddenWrites)
                Assert.False(
                    code.Contains(write, StringComparison.Ordinal),
                    file + " écrit sur le disque (« " + write + " ») : §13 l'interdit sur ce chemin.");
        }
    }

    // ---------------------------------------------------------------------- outillage

    private OnboardingMic MicScreen() => new(NewSettingsService(), _log, () => _settingsOpened++);

    private SettingsService NewSettingsService(IPersistentStore? storage = null)
        => new(_log, _dir, storage);

    private static float[] ReadingsWindow(int readings, float level)
    {
        var window = new float[readings];
        Array.Fill(window, level);
        return window;
    }

    /// <summary>Les fichiers d'allure audio posés à la racine du dossier temporaire : un
    /// enregistrement de diagnostic y atterrirait, et c'est précisément ce qu'on interdit.</summary>
    private static List<string> TempAudioFiles()
    {
        var found = new List<string>();
        foreach (var pattern in ExtensionsAudio)
            found.AddRange(Directory.GetFiles(Path.GetTempPath(), pattern, SearchOption.TopDirectoryOnly));

        found.Sort(StringComparer.Ordinal);
        return found;
    }

    /// <summary>
    /// La racine du dépôt, trouvée en remontant jusqu'au csproj de production. Si elle ne
    /// l'est pas, le test ÉCHOUE — il ne passe jamais par défaut (un test vert faute de
    /// fichier serait pire que pas de test du tout).
    /// </summary>
    private static string RepoRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "VoxLocal.csproj")))
            folder = folder.Parent;

        Assert.True(folder is not null, "racine du dépôt introuvable depuis " + AppContext.BaseDirectory);
        return folder!.FullName;
    }

    /// <summary>Les commentaires retirés : l'en-tête de `OnboardingMic` PARLE d'écriture
    /// sur disque pour l'interdire — les balayer donnerait un faux positif.</summary>
    private static string WithoutComments(string source)
    {
        var clean = new System.Text.StringBuilder(source.Length);
        foreach (var line in source.Split('\n'))
        {
            var net = line.TrimStart();
            if (net.StartsWith("//", StringComparison.Ordinal)) continue;
            clean.Append(line).Append('\n');
        }

        return clean.ToString();
    }
}
