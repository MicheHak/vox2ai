// Tests/OnboardingFinishTests.cs — les écrans ⑥ (gestes) et ⑦ (« c'est prêt ») du parcours
// de premier lancement (§17.4, ⑥ et ⑦).
//
// Trois contrats, et ce sont eux qui coûteraient cher s'ils cédaient :
//
//   1. SANS IA, « RETOUCHER » N'EST PAS DANS LA LISTE RENDUE (§17.3, troisième saut) —
//      retiré, jamais grisé : un raccourci qui demande une clé qu'on n'a pas est un
//      contrôle que personne ne sait expliquer ;
//   2. LES CAPUCHONS VIENNENT DU LIBELLÉ RÉEL (§6.1) — sur une disposition non française,
//      un « Ctrl + ² » codé en dur enseignerait un geste qui n'existe pas sur la machine ;
//   3. `onboarding.completed` NE S'ÉCRIT JAMAIS SANS UN `PersistResult` RÉUSSI (§9.7) :
//      une écriture ratée ne s'annonce pas « c'est prêt », `completed` reste faux, et le
//      parcours se rejoue au démarrage suivant. C'est le patron d'AST-10 (Annexe D 181),
//      et sur disque plein il serait invisible sur toute machine saine.
//
// Aucun réseau, aucune fenêtre : les fonctions sont pures, l'écriture passe par le
// stockage capricieux de `PersistenceResultTests`.

using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using VoxLocal.Core;
using VoxLocal.Models;
using VoxLocal.Resources;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class OnboardingFinishTests : IDisposable
{
    /// <summary>Les capuchons attendus sur une disposition NON française (§6.1) — le seul
    /// cas où un « Ctrl + ² » codé en dur dirait faux à l'écran qui enseigne le geste.</summary>
    private static readonly string[] DictationKeycaps = { "Ctrl", "`" };
    private static readonly string[] RewriteKeycaps = { "Ctrl", "Alt", "`" };

    private readonly string _dir;
    private readonly Logger _log = TestLog.Create();
    private readonly FlakyStorage _storage = new();

    public OnboardingFinishTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort */ }
        GC.SuppressFinalize(this);
    }

    private SettingsService NewSettingsService() => new(_log, _dir, _storage);

    private Settings OnDisk() => new SettingsService(_log, _dir).Load();

    // ------------------------------------------------------------ ⑥ les gestes

    [Fact]
    public void Sans_IA_Retoucher_est_absent_de_la_liste_rendue()
    {
        var withoutAi = new OnboardingState(ModelReady: true, HotkeyInConflict: false, AiConfigured: false);

        var rows = OnboardingGestures.Rows(withoutAi, "Ctrl + ²", "Ctrl + Alt + ²");

        // Absent, pas présent-et-grisé : la vue ne peut pas peindre ce qu'elle n'a pas.
        Assert.Single(rows);
        Assert.Equal(OnboardingGesture.Dictate, rows[0].Gesture);
        Assert.DoesNotContain(rows, l => l.Gesture == OnboardingGesture.Rewrite);
    }

    [Fact]
    public void Avec_une_IA_configuree_les_deux_gestes_sont_la_et_dans_cet_ordre()
    {
        var withAi = new OnboardingState(ModelReady: true, HotkeyInConflict: false,
                                         AiConfigured: true, RewriteEnabled: true);

        var rows = OnboardingGestures.Rows(withAi, "Ctrl + ²", "Ctrl + Alt + ²");

        Assert.Equal(2, rows.Count);
        Assert.Equal(OnboardingGesture.Dictate, rows[0].Gesture);
        Assert.Equal(OnboardingGesture.Rewrite, rows[1].Gesture);

        // DEUX raccourcis, pas quatre (§17.4, ⑥) : la dictée continue et la palette de
        // favoris sont une MENTION, pas des lignes de plus.
        Assert.Equal(2, Enum.GetValues<OnboardingGesture>().Length);
    }

    [Fact]
    public void Les_capuchons_viennent_du_libelle_reel_et_jamais_d_un_Ctrl_code_en_dur()
    {
        // La disposition non française (§6.1) : le raccourci de dictée y est « Ctrl + ` ».
        var withAi = new OnboardingState(ModelReady: true, HotkeyInConflict: false,
                                         AiConfigured: true, RewriteEnabled: true);

        var rows = OnboardingGestures.Rows(withAi, "Ctrl + `", "Ctrl + Alt + `");

        Assert.Equal(DictationKeycaps, rows[0].Keycaps);
        Assert.Equal(RewriteKeycaps, rows[1].Keycaps);
    }

    [Fact]
    public void Un_libelle_vide_ne_fabrique_aucun_capuchon_et_ne_leve_pas()
    {
        var withAi = new OnboardingState(ModelReady: true, HotkeyInConflict: false,
                                         AiConfigured: true, RewriteEnabled: true);

        var rows = OnboardingGestures.Rows(withAi, null, "   ");

        Assert.Empty(rows[0].Keycaps);
        Assert.Empty(rows[1].Keycaps);
    }

    [Fact]
    public void Les_textes_de_l_ecran_des_gestes_existent_dans_les_deux_catalogues()
    {
        // §18.1 : une clé annoncée par une fonction pure et absente du catalogue
        // s'afficherait comme sa propre clé, en toutes lettres, à l'écran.
        var neutral = Loc.Snapshot(new CultureInfo("fr"));
        var english = Loc.Snapshot(new CultureInfo("en"));

        var withAi = new OnboardingState(ModelReady: true, HotkeyInConflict: false,
                                         AiConfigured: true, RewriteEnabled: true);
        foreach (var line in OnboardingGestures.Rows(withAi, "Ctrl + ²", "Ctrl + Alt + ²"))
        {
            Assert.True(neutral.ContainsKey(line.NameKey), line.NameKey);
            Assert.True(english.ContainsKey(line.NameKey), line.NameKey);
            Assert.True(neutral.ContainsKey(line.DescriptionKey), line.DescriptionKey);
            Assert.True(english.ContainsKey(line.DescriptionKey), line.DescriptionKey);
        }

        // §17.10 point 16 : la mention et le sous-titre sont conditionnels depuis la
        // révision du 14/09/2026 — les QUATRE mentions possibles et les DEUX sous-titres
        // doivent exister dans les deux catalogues, pas seulement celui du cas nominal.
        foreach (var continuous in new[] { false, true })
        foreach (var palette in new[] { false, true })
        {
            var key = OnboardingGestures.MentionKey(continuous, palette);
            Assert.True(neutral.ContainsKey(key), key);
            Assert.True(english.ContainsKey(key), key);
        }

        foreach (var count in new[] { 1, 2 })
        {
            var key = OnboardingGestures.SubtitleKey(count);
            Assert.True(neutral.ContainsKey(key), key);
            Assert.True(english.ContainsKey(key), key);
        }
    }

    // ------------------------------------------------------------ ⑦ « c'est prêt »

    [Fact]
    public void Une_ecriture_reussie_termine_vraiment_le_parcours()
    {
        var settings = NewSettingsService();
        var screen = new OnboardingFinish(settings, _log);

        var verdict = screen.Complete();

        Assert.Equal(FinishVerdict.Done, verdict);
        Assert.True(screen.LastWrite.Succeeded);
        Assert.True(settings.Current.Onboarding.Completed);
        Assert.True(OnDisk().Onboarding.Completed);   // et sur le DISQUE, pas seulement en mémoire
    }

    [Fact]
    public void Une_ecriture_ratee_ne_s_annonce_jamais_c_est_pret()
    {
        var settings = NewSettingsService();

        // Un fichier existe déjà, avec un parcours NON terminé : c'est l'état d'une
        // installation neuve arrivée au septième écran.
        Assert.True(settings.Save().Succeeded);
        Assert.False(OnDisk().Onboarding.Completed);

        _storage.WriteFailure = new IOException("disque plein (simulé)");
        var screen = new OnboardingFinish(settings, _log);

        var verdict = screen.Complete();

        Assert.Equal(FinishVerdict.WriteFailed, verdict);
        Assert.True(OnboardingFinish.IsFailure(verdict));
        Assert.False(screen.LastWrite.Succeeded);

        // §9.7 : ni en mémoire, ni sur le disque. Sans le retour en mémoire, la prochaine
        // écriture réussie — celle d'un tout autre réglage — persisterait la fin par surprise.
        Assert.False(settings.Current.Onboarding.Completed);
        Assert.False(OnDisk().Onboarding.Completed);
    }

    [Fact]
    public void Apres_un_echec_le_parcours_se_rejoue_au_demarrage_suivant()
    {
        var settings = NewSettingsService();
        Assert.True(settings.Save().Succeeded);

        _storage.WriteFailure = new IOException("disque plein (simulé)");
        Assert.Equal(FinishVerdict.WriteFailed, new OnboardingFinish(settings, _log).Complete());

        // Le démarrage suivant relit le fichier : `completed` y est faux, donc le parcours
        // se rejoue (§17.7). Désagréable, mais VRAI — c'est tout le contrat.
        Assert.False(new SettingsService(_log, _dir).Load().Onboarding.Completed);
    }

    [Fact]
    public void Reessayer_apres_un_echec_enregistre_pour_de_bon()
    {
        var settings = NewSettingsService();
        var screen = new OnboardingFinish(settings, _log);

        _storage.WriteFailure = new IOException("disque plein (simulé)");
        Assert.Equal(FinishVerdict.WriteFailed, screen.Complete());

        // « Réessayer » n'est rien d'autre qu'un second appel (§17.4, ⑦).
        _storage.WriteFailure = null;
        Assert.Equal(FinishVerdict.Done, screen.Complete());
        Assert.True(OnDisk().Onboarding.Completed);
    }

    [Fact]
    public void Chaque_verdict_a_son_message_et_son_bouton()
    {
        Assert.Equal("", OnboardingFinish.MessageKey(FinishVerdict.Pending));
        Assert.Equal("", OnboardingFinish.MessageKey(FinishVerdict.Done));
        Assert.Equal("Parcours_Pret_EchecEcriture", OnboardingFinish.MessageKey(FinishVerdict.WriteFailed));

        Assert.False(OnboardingFinish.IsFailure(FinishVerdict.Pending));
        Assert.False(OnboardingFinish.IsFailure(FinishVerdict.Done));
        Assert.True(OnboardingFinish.IsFailure(FinishVerdict.WriteFailed));

        // Le bouton PROPOSE de réessayer (§17.4, ⑦) : il ne promet plus de commencer.
        Assert.Equal("Parcours_Commencer", OnboardingFinish.ButtonKey(FinishVerdict.Pending));
        Assert.Equal("Parcours_Commencer", OnboardingFinish.ButtonKey(FinishVerdict.Done));
        Assert.Equal("Commun_Reessayer", OnboardingFinish.ButtonKey(FinishVerdict.WriteFailed));

        var neutral = Loc.Snapshot(new CultureInfo("fr"));
        var english = Loc.Snapshot(new CultureInfo("en"));
        foreach (var verdict in Enum.GetValues<FinishVerdict>())
        {
            var button = OnboardingFinish.ButtonKey(verdict);
            Assert.True(neutral.ContainsKey(button), button);
            Assert.True(english.ContainsKey(button), button);

            var message = OnboardingFinish.MessageKey(verdict);
            if (message.Length == 0) continue;
            Assert.True(neutral.ContainsKey(message), message);
            Assert.True(english.ContainsKey(message), message);
        }
    }

    // ------------------------------------------- la vue ne ferme jamais sans le verdict

    [Fact]
    public void La_vue_ne_ferme_le_parcours_qu_apres_une_fin_enregistree()
    {
        // Le défaut vivrait dans la VUE : fermer la fenêtre sur un échec, c'est promettre
        // « c'est prêt » à un parcours qui se rejouera. La garde vérifie que la fermeture
        // est GARDÉE par `FinishOnboarding`. Contre-testée juste en dessous.
        var source = WithoutComments(File.ReadAllText(
            Path.Combine(RepoRoot(), "UI", "OnboardingWindow.xaml.cs")));

        Assert.Empty(UnguardedCloses(source));
    }

    [Fact]
    public void La_garde_de_la_vue_parle_sur_une_fermeture_non_gardee()
    {
        // Contre-test : sans lui, un motif mal écrit déclarerait gardée une vue qui ne
        // l'est pas (vécu : un `[A-Z_]*` qui ratait les noms à chiffres a fait déclarer
        // manquante une variable présente).
        Assert.NotEmpty(UnguardedCloses("        if (_screen == OnboardingScreen.Ready)\n        {\n            Close();\n        }"));
        Assert.NotEmpty(UnguardedCloses("            Finish?.Complete();\n            Close();"));
        Assert.Empty(UnguardedCloses("            if (!FinishOnboarding()) return;\n\n            Close();"));

        // La forme de « Passer » (§17.10 point 10) : la condition ouvre un bloc.
        Assert.Empty(UnguardedCloses(
            "        if (!FinishOnboarding())\n        {\n            ShowScreen(x);\n"
            + "            return;\n        }\n\n        Close();"));

        // Et la complaisance reste exclue : un appel SANS refus testé n'est pas une garde.
        Assert.NotEmpty(UnguardedCloses("        FinishOnboarding();\n        Close();"));
    }

    /// <summary>
    /// Fonction PURE — les <c>Close()</c> qui ne sont pas précédés, dans les huit lignes
    /// qui précèdent, du refus rendu par <c>FinishOnboarding</c>.
    ///
    /// <para>Révision du 14/09/2026 (§17.10 point 10) : « Passer » ferme lui aussi le
    /// parcours, et il le fait sur un bloc — la garde reconnaît donc la CONDITION, plus
    /// seulement sa forme d'une ligne. Le contre-test vérifie qu'elle n'est pas devenue
    /// complaisante pour autant.</para>
    /// </summary>
    private static List<string> UnguardedCloses(string code)
    {
        var rows = code.Replace("\r\n", "\n").Split('\n');
        var offending = new List<string>();

        for (var i = 0; i < rows.Length; i++)
        {
            if (!Regex.IsMatch(rows[i], @"(?<![\w.])Close\(\)\s*;")) continue;

            var guard = false;
            for (var j = Math.Max(0, i - 8); j < i; j++)
                if (Regex.IsMatch(rows[j], @"if\s*\(\s*!\s*FinishOnboarding\(\)\s*\)"))
                    guard = true;

            if (!guard) offending.Add(rows[i]);
        }

        return offending;
    }

    private static string WithoutComments(string source)
        => Regex.Replace(Regex.Replace(source, @"/\*.*?\*/", " ", RegexOptions.Singleline), @"//[^\n]*", " ");

    private static string RepoRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "VoxLocal.csproj")))
            folder = folder.Parent;

        Assert.True(folder is not null, "racine du dépôt introuvable depuis " + AppContext.BaseDirectory);
        return folder!.FullName;
    }
}
