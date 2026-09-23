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
    private const string PhraseDeLaMaquette = "Bonjour, ceci est ma première dictée";

    private readonly Logger _log = TestLog.Create();

    // --------------------------------------------------------- ① la fonction pure

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\r\n  ")]
    [InlineData(" ")]                 // espace insécable : toujours un blanc
    public void Sans_le_moindre_caractere_le_verdict_reste_en_attente(string? texte)
    {
        // Le moteur rend une chaîne vide quand il n'a rien entendu : annoncer « concluant »
        // sur une page blanche serait exactement le mensonge d'écran que ce parcours refuse.
        Assert.Equal(EssaiVerdict.EnAttente, OnboardingTrial.TrialVerdict(texte));
    }

    [Theory]
    [InlineData(PhraseDeLaMaquette)]
    [InlineData("  oui  ")]                // des espaces autour, mais du texte au milieu
    [InlineData("?")]                      // un seul signe suffit : le pipeline a rendu quelque chose
    public void Du_texte_rend_le_verdict_concluant(string texte)
        => Assert.Equal(EssaiVerdict.Concluant, OnboardingTrial.TrialVerdict(texte));

    [Fact]
    public void L_indication_suit_le_verdict_et_rien_d_autre()
    {
        Assert.Equal("Parcours_Dictee_Ecoute", OnboardingTrial.CleDeLIndication(EssaiVerdict.EnAttente));
        Assert.Equal("Parcours_Dictee_Reussi", OnboardingTrial.CleDeLIndication(EssaiVerdict.Concluant));

        // Les deux clés existent réellement dans le catalogue des deux langues (§18.5).
        foreach (var verdict in Enum.GetValues<EssaiVerdict>())
        {
            var cle = OnboardingTrial.CleDeLIndication(verdict);
            Assert.False(string.IsNullOrWhiteSpace(Loc.T(cle)), cle + " manque au catalogue");
        }
    }

    // ------------------------------------------------------ ② le texte vient de la session

    [Fact]
    public void L_ecran_affiche_l_apercu_que_la_session_accumule()
    {
        var session = new SessionFeinte();
        using var essai = new OnboardingTrial(_log, session);
        var levees = 0;
        essai.TexteChange += (_, _) => levees++;

        Assert.Equal(EssaiVerdict.EnAttente, essai.Verdict);

        essai.Ecouter();
        session.Accumuler("Bonjour, ceci est");
        session.Accumuler(PhraseDeLaMaquette);

        Assert.Equal(PhraseDeLaMaquette, essai.Texte);
        Assert.Equal(EssaiVerdict.Concluant, essai.Verdict);
        Assert.Equal(2, levees);
    }

    [Fact]
    public void Le_texte_definitif_remplace_l_apercu()
    {
        // §5.6 : le redécodage intégral de fin de session change la ponctuation — c'est le
        // texte DÉFINITIF, après post-traitement (§9.6), qui doit rester à l'écran.
        var session = new SessionFeinte();
        using var essai = new OnboardingTrial(_log, session);

        essai.Ecouter();
        session.Accumuler("bonjour ceci est ma première dictée");
        session.Terminer(PhraseDeLaMaquette);

        Assert.Equal(PhraseDeLaMaquette, essai.Texte);
    }

    [Fact]
    public void Une_dictee_annulee_ne_jette_pas_ce_qui_etait_affiche()
    {
        // Échap (§7.19) : rien n'est arrivé. Effacer ferait passer une annulation pour un
        // échec de transcription, et renverrait le verdict en arrière sans raison.
        var session = new SessionFeinte();
        using var essai = new OnboardingTrial(_log, session);

        essai.Ecouter();
        session.Terminer(PhraseDeLaMaquette);
        session.Terminer("", annulee: true);

        Assert.Equal(PhraseDeLaMaquette, essai.Texte);
        Assert.Equal(EssaiVerdict.Concluant, essai.Verdict);
    }

    // ------------------------------------------------------------- ③ l'abonnement

    [Fact]
    public void Rien_n_est_ecoute_tant_que_l_ecran_n_est_pas_atteint()
    {
        var session = new SessionFeinte();
        using var essai = new OnboardingTrial(_log, session);

        session.Accumuler(PhraseDeLaMaquette);

        Assert.Equal(0, session.Abonnes);
        Assert.False(essai.Ecoute);
        Assert.Equal("", essai.Texte);
    }

    [Fact]
    public void Quitter_l_ecran_retire_l_abonnement()
    {
        var session = new SessionFeinte();
        using var essai = new OnboardingTrial(_log, session);

        essai.Ecouter();
        Assert.True(essai.Ecoute);
        Assert.Equal(1, session.Abonnes);

        essai.Quitter();
        Assert.False(essai.Ecoute);
        Assert.Equal(0, session.Abonnes);

        // Une dictée faite depuis l'écran ⑤ n'a plus d'écran ④ à repeindre.
        session.Accumuler("une phrase dictée plus tard");
        session.Terminer("une autre, définitive");
        Assert.Equal("", essai.Texte);
    }

    [Fact]
    public void Deux_entrees_dans_l_ecran_ne_posent_pas_deux_abonnements()
    {
        // Sans idempotence, chaque phrase arriverait en double et l'écran se repeindrait
        // deux fois par segment — le genre de défaut qui ne se voit qu'au micro réel.
        var session = new SessionFeinte();
        using var essai = new OnboardingTrial(_log, session);

        essai.Ecouter();
        essai.Ecouter();

        Assert.Equal(1, session.Abonnes);
    }

    [Fact]
    public void La_fermeture_du_parcours_retire_l_abonnement_definitivement()
    {
        var session = new SessionFeinte();
        var essai = new OnboardingTrial(_log, session);

        essai.Ecouter();
        essai.Dispose();
        Assert.Equal(0, session.Abonnes);

        // Après la fermeture, on ne se réabonne plus : il n'y a plus de fenêtre.
        essai.Ecouter();
        Assert.Equal(0, session.Abonnes);
        Assert.False(essai.Ecoute);
    }

    // ------------------------------------------------------------- ④ le journal (§13)

    [Fact]
    public void Le_journal_ne_porte_jamais_la_phrase_dictee()
    {
        // §13, non négociable : des longueurs, jamais le texte — et ici moins qu'ailleurs,
        // c'est la toute première phrase de quelqu'un sur sa propre machine.
        var dossier = Path.Combine(Path.GetTempPath(), "voxlocal-essai-" + Guid.NewGuid().ToString("N"));
        try
        {
            var session = new SessionFeinte();
            using (var journal = new Logger(dossier))
            {
                using var essai = new OnboardingTrial(journal, session);
                essai.Ecouter();
                session.Accumuler(PhraseDeLaMaquette);
                session.Terminer(PhraseDeLaMaquette);
                essai.Quitter();
            }   // Dispose attend le thread d'écriture

            foreach (var fichier in Directory.GetFiles(dossier, "voxlocal-*.log"))
            {
                var contenu = File.ReadAllText(fichier);
                Assert.DoesNotContain(PhraseDeLaMaquette, contenu, StringComparison.Ordinal);
                Assert.Contains("écran ④", contenu, StringComparison.Ordinal);
                Assert.Contains(PhraseDeLaMaquette.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), contenu, StringComparison.Ordinal);
            }
        }
        finally
        {
            try { Directory.Delete(dossier, recursive: true); } catch (IOException) { /* rien à nettoyer */ }
        }
    }

    // ------------------------------------------------- ⑤ ni injection, ni presse-papiers

    [Fact]
    public void Le_parcours_n_appelle_ni_l_injection_ni_le_presse_papiers()
    {
        // Le contrat du §17.9 point 4, vérifié sur le CODE du parcours (commentaires
        // retirés : ils citent `TextInjector` pour dire précisément qu'il n'est pas là).
        foreach (var fichier in FichiersDuParcours())
        {
            var interdits = Reperer(File.ReadAllText(fichier));
            Assert.True(
                interdits.Count == 0,
                Path.GetFileName(fichier) + " touche " + string.Join(", ", interdits) + " (§17.9 point 4)");
        }
    }

    [Fact]
    public void Le_balayage_parle_quand_une_injection_est_reintroduite()
    {
        // Contre-test : sans lui, la garde ci-dessus pourrait être muette par erreur de
        // motif et déclarer propre un parcours qui injecte (vécu : un `[A-Z_]*` qui ratait
        // les noms à chiffres a fait déclarer manquante une variable présente).
        Assert.Contains("Clipboard", Reperer("        Clipboard.SetText(texte);"));
        Assert.Contains("TextInjector", Reperer("    private readonly TextInjector _injecteur;"));
        Assert.Contains("FocusProbe", Reperer("        var cible = FocusProbe.Detect(hwnd);"));
        Assert.Contains("InjectAsync", Reperer("        await _injecteur.InjectAsync(texte, cible);"));

        // …et elle se tait sur un commentaire, qui est justement là pour dire le contraire.
        Assert.Empty(Reperer("// `TextInjector` et le presse-papiers ne sont pas sur ce chemin."));
        Assert.Empty(Reperer("/// <summary>Ni `Clipboard`, ni `FocusProbe` (§17.9).</summary>"));
        Assert.Empty(Reperer("/* FocusProbe est hors de ce chemin\n   et Clipboard aussi. */"));
    }

    /// <summary>
    /// Les quatre noms qui trahiraient une injection ou un accès au presse-papiers
    /// (§8, §7.9). Fonction PURE : elle prend le texte d'un fichier, en retire les
    /// commentaires, et rend ceux qui restent. C'est ce qui la rend prouvable — on
    /// l'applique à l'arbre réel (elle doit être muette) ET à des lignes contrefaites
    /// (elle doit parler).
    /// </summary>
    private static List<string> Reperer(string source)
    {
        var code = SansCommentaires(source);
        return NomsInterdits.Where(nom => Regex.IsMatch(code, @"\b" + nom + @"\b")).ToList();
    }

    /// <summary>Les quatre noms qui trahiraient le chemin d'injection (§8) ou le
    /// presse-papiers — jamais du parcours (§17.9 point 4).</summary>
    private static readonly string[] NomsInterdits =
        { "TextInjector", "FocusProbe", "Clipboard", "InjectAsync" };

    /// <summary>Retire les commentaires de ligne, de bloc et de documentation : ils citent
    /// les types interdits pour dire qu'ils ne sont pas là, et c'est exactement ce qu'on
    /// veut pouvoir continuer d'écrire.</summary>
    private static string SansCommentaires(string source)
        => Regex.Replace(Regex.Replace(source, @"/\*.*?\*/", " ", RegexOptions.Singleline), @"//[^\n]*", " ");

    /// <summary>Tout le code du parcours de premier lancement (§17) : les écrans et leur
    /// fenêtre. Un fichier neuf du parcours entre dans la garde sans qu'on y pense.</summary>
    private static IEnumerable<string> FichiersDuParcours()
    {
        var racine = RacineDepot();
        foreach (var fichier in Directory.GetFiles(Path.Combine(racine, "Core"), "Onboarding*.cs"))
            yield return fichier;

        yield return Path.Combine(racine, "UI", "OnboardingWindow.xaml.cs");
        yield return Path.Combine(racine, "UI", "OnboardingWindow.xaml");
    }

    private static string RacineDepot()
    {
        var dossier = new DirectoryInfo(AppContext.BaseDirectory);
        while (dossier is not null && !File.Exists(Path.Combine(dossier.FullName, "VoxLocal.csproj")))
            dossier = dossier.Parent;

        Assert.True(dossier is not null, "racine du dépôt introuvable depuis " + AppContext.BaseDirectory);
        return dossier!.FullName;
    }

    /// <summary>
    /// La session, réduite à ce que l'écran ④ en écoute (§5.5, §5.6). Elle compte ses
    /// abonnés : c'est ainsi que le retrait de l'abonnement se prouve, plutôt que par
    /// l'absence d'effet — laquelle ne distingue pas « désabonné » de « rien reçu ».
    /// </summary>
    private sealed class SessionFeinte : IEcouteDeDictee
    {
        public event Action<string>? AccumulatedTextChanged;
        public event Action<SessionResult>? SessionEnded;

        public int Abonnes => AccumulatedTextChanged?.GetInvocationList().Length ?? 0;

        public void Accumuler(string texte) => AccumulatedTextChanged?.Invoke(texte);

        public void Terminer(string texte, bool annulee = false)
            => SessionEnded?.Invoke(new SessionResult(texte, AudioSeconds: 1.5, Cancelled: annulee, Notice: null));
    }
}
