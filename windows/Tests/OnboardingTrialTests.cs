// Tests/OnboardingTrialTests.cs — l'écran ④ du parcours de premier lancement (§17.4, ④) :
// la première dictée, démontrée par ÉCOUTE de la session.
//
// Quatre contrats, et ce sont EUX qui coûteraient cher s'ils cédaient :
//
//   1. le verdict est une fonction PURE de ce qui est arrivé — du vide ou des espaces
//      n'est pas une dictée, et « Continuer » reste disponible dans tous les cas ;
//   2. le texte affiché vient de la SESSION : l'aperçu accumulé pendant qu'on parle, puis
//      le texte définitif d'après le post-traitement (§9.6, §7.15) ;
//   3. l'abonnement se RETIRE quand l'écran est quitté — sinon une dictée faite plus tard,
//      voire après la fermeture du parcours, viendrait repeindre un écran disparu ;
//   4. rien de tout cela ne passe par une injection ni par le presse-papiers (§17.9
//      point 4) : c'est l'arbitrage du 13/09/2026, et c'est ce qui rend l'écran prouvable.
//
// Aucun micro, aucun moteur, aucune fenêtre : la session est un DOUBLE (doctrine
// `BuildInvocation`, Annexe D 92-93). Le texte des fixtures est celui de la maquette
// `Essai.dc.html` — il n'a jamais été dicté par personne.

using System.IO;
using System.Text.RegularExpressions;
using VoxLocal.Core;
using VoxLocal.Resources;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class OnboardingTrialTests
{
    private const string MockupPhrase = "Bonjour, ceci est ma première dictée";

    private readonly Logger _log = TestLog.Create();

    // --------------------------------------------------------- ① la fonction pure

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\r\n  ")]
    [InlineData(" ")]                 // espace insécable : toujours un blanc
    public void Sans_le_moindre_caractere_le_verdict_reste_en_attente(string? text)
    {
        // Le moteur rend une chaîne vide quand il n'a rien entendu : annoncer « concluant »
        // sur une page blanche serait exactement le mensonge d'écran que ce parcours refuse.
        Assert.Equal(TrialOutcome.Pending, OnboardingTrial.TrialVerdict(text));
    }

    [Theory]
    [InlineData(MockupPhrase)]
    [InlineData("  oui  ")]                // des espaces autour, mais du texte au milieu
    [InlineData("?")]                      // un seul signe suffit : le pipeline a rendu quelque chose
    public void Du_texte_rend_le_verdict_concluant(string text)
        => Assert.Equal(TrialOutcome.Conclusive, OnboardingTrial.TrialVerdict(text));

    [Fact]
    public void L_indication_suit_le_verdict_et_rien_d_autre()
    {
        Assert.Equal("Parcours_Dictee_Ecoute", OnboardingTrial.HintKey(TrialOutcome.Pending));
        Assert.Equal("Parcours_Dictee_Reussi", OnboardingTrial.HintKey(TrialOutcome.Conclusive));

        // Les deux clés existent réellement dans le catalogue des deux langues (§18.5).
        foreach (var verdict in Enum.GetValues<TrialOutcome>())
        {
            var key = OnboardingTrial.HintKey(verdict);
            Assert.False(string.IsNullOrWhiteSpace(Loc.T(key)), key + " manque au catalogue");
        }
    }

    // ------------------------------------------------------ ② le texte vient de la session

    [Fact]
    public void L_ecran_affiche_l_apercu_que_la_session_accumule()
    {
        var session = new FakeTrialSession();
        using var trial = new OnboardingTrial(_log, session);
        var raised = 0;
        trial.TextChanged += (_, _) => raised++;

        Assert.Equal(TrialOutcome.Pending, trial.Verdict);

        trial.Listen();
        session.Accumulate("Bonjour, ceci est");
        session.Accumulate(MockupPhrase);

        Assert.Equal(MockupPhrase, trial.Text);
        Assert.Equal(TrialOutcome.Conclusive, trial.Verdict);
        Assert.Equal(2, raised);
    }

    [Fact]
    public void Le_texte_definitif_remplace_l_apercu()
    {
        // §5.6 : le redécodage intégral de fin de session change la ponctuation — c'est le
        // texte DÉFINITIF, après post-traitement (§9.6), qui doit rester à l'écran.
        var session = new FakeTrialSession();
        using var trial = new OnboardingTrial(_log, session);

        trial.Listen();
        session.Accumulate("bonjour ceci est ma première dictée");
        session.Complete(MockupPhrase);

        Assert.Equal(MockupPhrase, trial.Text);
    }

    [Fact]
    public void Une_dictee_annulee_ne_jette_pas_ce_qui_etait_affiche()
    {
        // Échap (§7.19) : rien n'est arrivé. Effacer ferait passer une annulation pour un
        // échec de transcription, et renverrait le verdict en arrière sans raison.
        var session = new FakeTrialSession();
        using var trial = new OnboardingTrial(_log, session);

        trial.Listen();
        session.Complete(MockupPhrase);
        session.Complete("", cancelled: true);

        Assert.Equal(MockupPhrase, trial.Text);
        Assert.Equal(TrialOutcome.Conclusive, trial.Verdict);
    }

    // ------------------------------------------------------------- ③ l'abonnement

    [Fact]
    public void Rien_n_est_ecoute_tant_que_l_ecran_n_est_pas_atteint()
    {
        var session = new FakeTrialSession();
        using var trial = new OnboardingTrial(_log, session);

        session.Accumulate(MockupPhrase);

        Assert.Equal(0, session.Subscribers);
        Assert.False(trial.Listening);
        Assert.Equal("", trial.Text);
    }

    [Fact]
    public void Quitter_l_ecran_retire_l_abonnement()
    {
        var session = new FakeTrialSession();
        using var trial = new OnboardingTrial(_log, session);

        trial.Listen();
        Assert.True(trial.Listening);
        Assert.Equal(1, session.Subscribers);

        trial.Leave();
        Assert.False(trial.Listening);
        Assert.Equal(0, session.Subscribers);

        // Une dictée faite depuis l'écran ⑤ n'a plus d'écran ④ à repeindre.
        session.Accumulate("une phrase dictée plus tard");
        session.Complete("une autre, définitive");
        Assert.Equal("", trial.Text);
    }

    [Fact]
    public void Deux_entrees_dans_l_ecran_ne_posent_pas_deux_abonnements()
    {
        // Sans idempotence, chaque phrase arriverait en double et l'écran se repeindrait
        // deux fois par segment — le genre de défaut qui ne se voit qu'au micro réel.
        var session = new FakeTrialSession();
        using var trial = new OnboardingTrial(_log, session);

        trial.Listen();
        trial.Listen();

        Assert.Equal(1, session.Subscribers);
    }

    [Fact]
    public void La_fermeture_du_parcours_retire_l_abonnement_definitivement()
    {
        var session = new FakeTrialSession();
        var trial = new OnboardingTrial(_log, session);

        trial.Listen();
        trial.Dispose();
        Assert.Equal(0, session.Subscribers);

        // Après la fermeture, on ne se réabonne plus : il n'y a plus de fenêtre.
        trial.Listen();
        Assert.Equal(0, session.Subscribers);
        Assert.False(trial.Listening);
    }

    // ------------------------------------------------------------- ④ le journal (§13)

    [Fact]
    public void Le_journal_ne_porte_jamais_la_phrase_dictee()
    {
        // §13, non négociable : des longueurs, jamais le texte — et ici moins qu'ailleurs,
        // c'est la toute première phrase de quelqu'un sur sa propre machine.
        var folder = Path.Combine(Path.GetTempPath(), "voxlocal-essai-" + Guid.NewGuid().ToString("N"));
        try
        {
            var session = new FakeTrialSession();
            using (var journal = new Logger(folder))
            {
                using var trial = new OnboardingTrial(journal, session);
                trial.Listen();
                session.Accumulate(MockupPhrase);
                session.Complete(MockupPhrase);
                trial.Leave();
            }   // Dispose attend le thread d'écriture

            foreach (var file in Directory.GetFiles(folder, "voxlocal-*.log"))
            {
                var content = File.ReadAllText(file);
                Assert.DoesNotContain(MockupPhrase, content, StringComparison.Ordinal);
                Assert.Contains("écran ④", content, StringComparison.Ordinal);
                Assert.Contains(MockupPhrase.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), content, StringComparison.Ordinal);
            }
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); } catch (IOException) { /* rien à nettoyer */ }
        }
    }

    // ------------------------------------------------- ⑤ ni injection, ni presse-papiers

    [Fact]
    public void Le_parcours_n_appelle_ni_l_injection_ni_le_presse_papiers()
    {
        // Le contrat du §17.9 point 4, vérifié sur le CODE du parcours (commentaires
        // retirés : ils citent `TextInjector` pour dire précisément qu'il n'est pas là).
        foreach (var file in OnboardingFiles())
        {
            var forbidden = Locate(File.ReadAllText(file));
            Assert.True(
                forbidden.Count == 0,
                Path.GetFileName(file) + " touche " + string.Join(", ", forbidden) + " (§17.9 point 4)");
        }
    }

    [Fact]
    public void Le_balayage_parle_quand_une_injection_est_reintroduite()
    {
        // Contre-test : sans lui, la garde ci-dessus pourrait être muette par erreur de
        // motif et déclarer propre un parcours qui injecte (vécu : un `[A-Z_]*` qui ratait
        // les noms à chiffres a fait déclarer manquante une variable présente).
        Assert.Contains("Clipboard", Locate("        Clipboard.SetText(text);"));
        Assert.Contains("TextInjector", Locate("    private readonly TextInjector _injector;"));
        Assert.Contains("FocusProbe", Locate("        var target = FocusProbe.Detect(hwnd);"));
        Assert.Contains("InjectAsync", Locate("        await _injector.InjectAsync(text, target);"));

        // …et elle se tait sur un commentaire, qui est justement là pour dire le contraire.
        Assert.Empty(Locate("// `TextInjector` et le presse-papiers ne sont pas sur ce chemin."));
        Assert.Empty(Locate("/// <summary>Ni `Clipboard`, ni `FocusProbe` (§17.9).</summary>"));
        Assert.Empty(Locate("/* FocusProbe est hors de ce chemin\n   et Clipboard aussi. */"));
    }

    /// <summary>
    /// Les quatre noms qui trahiraient une injection ou un accès au presse-papiers
    /// (§8, §7.9). Fonction PURE : elle prend le texte d'un fichier, en retire les
    /// commentaires, et rend ceux qui restent. C'est ce qui la rend prouvable — on
    /// l'applique à l'arbre réel (elle doit être muette) ET à des lignes contrefaites
    /// (elle doit parler).
    /// </summary>
    private static List<string> Locate(string source)
    {
        var code = WithoutComments(source);
        return ForbiddenNames.Where(name => Regex.IsMatch(code, @"\b" + name + @"\b")).ToList();
    }

    /// <summary>Les quatre noms qui trahiraient le chemin d'injection (§8) ou le
    /// presse-papiers — jamais du parcours (§17.9 point 4).</summary>
    private static readonly string[] ForbiddenNames =
        { "TextInjector", "FocusProbe", "Clipboard", "InjectAsync" };

    /// <summary>Retire les commentaires de ligne, de bloc et de documentation : ils citent
    /// les types interdits pour dire qu'ils ne sont pas là, et c'est exactement ce qu'on
    /// veut pouvoir continuer d'écrire.</summary>
    private static string WithoutComments(string source)
        => Regex.Replace(Regex.Replace(source, @"/\*.*?\*/", " ", RegexOptions.Singleline), @"//[^\n]*", " ");

    /// <summary>Tout le code du parcours de premier lancement (§17) : les écrans et leur
    /// fenêtre. Un fichier neuf du parcours entre dans la garde sans qu'on y pense.</summary>
    private static IEnumerable<string> OnboardingFiles()
    {
        var root = RepoRoot();
        foreach (var file in Directory.GetFiles(Path.Combine(root, "Core"), "Onboarding*.cs"))
            yield return file;

        yield return Path.Combine(root, "UI", "OnboardingWindow.xaml.cs");
        yield return Path.Combine(root, "UI", "OnboardingWindow.xaml");
    }

    private static string RepoRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "VoxLocal.csproj")))
            folder = folder.Parent;

        Assert.True(folder is not null, "racine du dépôt introuvable depuis " + AppContext.BaseDirectory);
        return folder!.FullName;
    }

    /// <summary>
    /// La session, réduite à ce que l'écran ④ en écoute (§5.5, §5.6). Elle compte ses
    /// abonnés : c'est ainsi que le retrait de l'abonnement se prouve, plutôt que par
    /// l'absence d'effet — laquelle ne distingue pas « désabonné » de « rien reçu ».
    /// </summary>
    private sealed class FakeTrialSession : IDictationListener
    {
        public event Action<string>? AccumulatedTextChanged;
        public event Action<SessionResult>? SessionEnded;

        public int Subscribers => AccumulatedTextChanged?.GetInvocationList().Length ?? 0;

        public void Accumulate(string text) => AccumulatedTextChanged?.Invoke(text);

        public void Complete(string text, bool cancelled = false)
            => SessionEnded?.Invoke(new SessionResult(text, AudioSeconds: 1.5, Cancelled: cancelled, Notice: null));
    }
}
