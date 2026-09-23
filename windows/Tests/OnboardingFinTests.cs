// Tests/OnboardingFinTests.cs — les écrans ⑥ (gestes) et ⑦ (« c'est prêt ») du parcours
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

public class OnboardingFinTests : IDisposable
{
    /// <summary>Les capuchons attendus sur une disposition NON française (§6.1) — le seul
    /// cas où un « Ctrl + ² » codé en dur dirait faux à l'écran qui enseigne le geste.</summary>
    private static readonly string[] CapuchonsDeDictee = { "Ctrl", "`" };
    private static readonly string[] CapuchonsDeRetouche = { "Ctrl", "Alt", "`" };

    private readonly string _dir;
    private readonly Logger _log = TestLog.Create();
    private readonly StockageCapricieux _stockage = new();

    public OnboardingFinTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort */ }
        GC.SuppressFinalize(this);
    }

    private SettingsService Reglages() => new(_log, _dir, _stockage);

    private Settings SurLeDisque() => new SettingsService(_log, _dir).Load();

    // ------------------------------------------------------------ ⑥ les gestes

    [Fact]
    public void Sans_IA_Retoucher_est_absent_de_la_liste_rendue()
    {
        var sansIa = new OnboardingState(ModelePret: true, RaccourciEnConflit: false, IaConfiguree: false);

        var lignes = OnboardingGestes.Lignes(sansIa, "Ctrl + ²", "Ctrl + Alt + ²");

        // Absent, pas présent-et-grisé : la vue ne peut pas peindre ce qu'elle n'a pas.
        Assert.Single(lignes);
        Assert.Equal(OnboardingGesture.Dicter, lignes[0].Geste);
        Assert.DoesNotContain(lignes, l => l.Geste == OnboardingGesture.Retoucher);
    }

    [Fact]
    public void Avec_une_IA_configuree_les_deux_gestes_sont_la_et_dans_cet_ordre()
    {
        var avecIa = new OnboardingState(ModelePret: true, RaccourciEnConflit: false,
                                         IaConfiguree: true, RetoucheActive: true);

        var lignes = OnboardingGestes.Lignes(avecIa, "Ctrl + ²", "Ctrl + Alt + ²");

        Assert.Equal(2, lignes.Count);
        Assert.Equal(OnboardingGesture.Dicter, lignes[0].Geste);
        Assert.Equal(OnboardingGesture.Retoucher, lignes[1].Geste);

        // DEUX raccourcis, pas quatre (§17.4, ⑥) : la dictée continue et la palette de
        // favoris sont une MENTION, pas des lignes de plus.
        Assert.Equal(2, Enum.GetValues<OnboardingGesture>().Length);
    }

    [Fact]
    public void Les_capuchons_viennent_du_libelle_reel_et_jamais_d_un_Ctrl_code_en_dur()
    {
        // La disposition non française (§6.1) : le raccourci de dictée y est « Ctrl + ` ».
        var avecIa = new OnboardingState(ModelePret: true, RaccourciEnConflit: false,
                                         IaConfiguree: true, RetoucheActive: true);

        var lignes = OnboardingGestes.Lignes(avecIa, "Ctrl + `", "Ctrl + Alt + `");

        Assert.Equal(CapuchonsDeDictee, lignes[0].Capuchons);
        Assert.Equal(CapuchonsDeRetouche, lignes[1].Capuchons);
    }

    [Fact]
    public void Un_libelle_vide_ne_fabrique_aucun_capuchon_et_ne_leve_pas()
    {
        var avecIa = new OnboardingState(ModelePret: true, RaccourciEnConflit: false,
                                         IaConfiguree: true, RetoucheActive: true);

        var lignes = OnboardingGestes.Lignes(avecIa, null, "   ");

        Assert.Empty(lignes[0].Capuchons);
        Assert.Empty(lignes[1].Capuchons);
    }

    [Fact]
    public void Les_textes_de_l_ecran_des_gestes_existent_dans_les_deux_catalogues()
    {
        // §18.1 : une clé annoncée par une fonction pure et absente du catalogue
        // s'afficherait comme sa propre clé, en toutes lettres, à l'écran.
        var neutre = Loc.Instantane(new CultureInfo("fr"));
        var anglais = Loc.Instantane(new CultureInfo("en"));

        var avecIa = new OnboardingState(ModelePret: true, RaccourciEnConflit: false,
                                         IaConfiguree: true, RetoucheActive: true);
        foreach (var ligne in OnboardingGestes.Lignes(avecIa, "Ctrl + ²", "Ctrl + Alt + ²"))
        {
            Assert.True(neutre.ContainsKey(ligne.CleDuNom), ligne.CleDuNom);
            Assert.True(anglais.ContainsKey(ligne.CleDuNom), ligne.CleDuNom);
            Assert.True(neutre.ContainsKey(ligne.CleDeLaDescription), ligne.CleDeLaDescription);
            Assert.True(anglais.ContainsKey(ligne.CleDeLaDescription), ligne.CleDeLaDescription);
        }

        // §17.10 point 16 : la mention et le sous-titre sont conditionnels depuis la
        // révision du 14/09/2026 — les QUATRE mentions possibles et les DEUX sous-titres
        // doivent exister dans les deux catalogues, pas seulement celui du cas nominal.
        foreach (var continu in new[] { false, true })
        foreach (var palette in new[] { false, true })
        {
            var cle = OnboardingGestes.CleDeLaMention(continu, palette);
            Assert.True(neutre.ContainsKey(cle), cle);
            Assert.True(anglais.ContainsKey(cle), cle);
        }

        foreach (var nombre in new[] { 1, 2 })
        {
            var cle = OnboardingGestes.CleDuSousTitre(nombre);
            Assert.True(neutre.ContainsKey(cle), cle);
            Assert.True(anglais.ContainsKey(cle), cle);
        }
    }

    // ------------------------------------------------------------ ⑦ « c'est prêt »

    [Fact]
    public void Une_ecriture_reussie_termine_vraiment_le_parcours()
    {
        var reglages = Reglages();
        var ecran = new OnboardingFin(reglages, _log);

        var verdict = ecran.Terminer();

        Assert.Equal(FinVerdict.Termine, verdict);
        Assert.True(ecran.DerniereEcriture.Succeeded);
        Assert.True(reglages.Current.Onboarding.Completed);
        Assert.True(SurLeDisque().Onboarding.Completed);   // et sur le DISQUE, pas seulement en mémoire
    }

    [Fact]
    public void Une_ecriture_ratee_ne_s_annonce_jamais_c_est_pret()
    {
        var reglages = Reglages();

        // Un fichier existe déjà, avec un parcours NON terminé : c'est l'état d'une
        // installation neuve arrivée au septième écran.
        Assert.True(reglages.Save().Succeeded);
        Assert.False(SurLeDisque().Onboarding.Completed);

        _stockage.EchecEcriture = new IOException("disque plein (simulé)");
        var ecran = new OnboardingFin(reglages, _log);

        var verdict = ecran.Terminer();

        Assert.Equal(FinVerdict.EchecDEcriture, verdict);
        Assert.True(OnboardingFin.EstUnEchec(verdict));
        Assert.False(ecran.DerniereEcriture.Succeeded);

        // §9.7 : ni en mémoire, ni sur le disque. Sans le retour en mémoire, la prochaine
        // écriture réussie — celle d'un tout autre réglage — persisterait la fin par surprise.
        Assert.False(reglages.Current.Onboarding.Completed);
        Assert.False(SurLeDisque().Onboarding.Completed);
    }

    [Fact]
    public void Apres_un_echec_le_parcours_se_rejoue_au_demarrage_suivant()
    {
        var reglages = Reglages();
        Assert.True(reglages.Save().Succeeded);

        _stockage.EchecEcriture = new IOException("disque plein (simulé)");
        Assert.Equal(FinVerdict.EchecDEcriture, new OnboardingFin(reglages, _log).Terminer());

        // Le démarrage suivant relit le fichier : `completed` y est faux, donc le parcours
        // se rejoue (§17.7). Désagréable, mais VRAI — c'est tout le contrat.
        Assert.False(new SettingsService(_log, _dir).Load().Onboarding.Completed);
    }

    [Fact]
    public void Reessayer_apres_un_echec_enregistre_pour_de_bon()
    {
        var reglages = Reglages();
        var ecran = new OnboardingFin(reglages, _log);

        _stockage.EchecEcriture = new IOException("disque plein (simulé)");
        Assert.Equal(FinVerdict.EchecDEcriture, ecran.Terminer());

        // « Réessayer » n'est rien d'autre qu'un second appel (§17.4, ⑦).
        _stockage.EchecEcriture = null;
        Assert.Equal(FinVerdict.Termine, ecran.Terminer());
        Assert.True(SurLeDisque().Onboarding.Completed);
    }

    [Fact]
    public void Chaque_verdict_a_son_message_et_son_bouton()
    {
        Assert.Equal("", OnboardingFin.CleDuMessage(FinVerdict.EnAttente));
        Assert.Equal("", OnboardingFin.CleDuMessage(FinVerdict.Termine));
        Assert.Equal("Parcours_Pret_EchecEcriture", OnboardingFin.CleDuMessage(FinVerdict.EchecDEcriture));

        Assert.False(OnboardingFin.EstUnEchec(FinVerdict.EnAttente));
        Assert.False(OnboardingFin.EstUnEchec(FinVerdict.Termine));
        Assert.True(OnboardingFin.EstUnEchec(FinVerdict.EchecDEcriture));

        // Le bouton PROPOSE de réessayer (§17.4, ⑦) : il ne promet plus de commencer.
        Assert.Equal("Parcours_Commencer", OnboardingFin.CleDuBouton(FinVerdict.EnAttente));
        Assert.Equal("Parcours_Commencer", OnboardingFin.CleDuBouton(FinVerdict.Termine));
        Assert.Equal("Commun_Reessayer", OnboardingFin.CleDuBouton(FinVerdict.EchecDEcriture));

        var neutre = Loc.Instantane(new CultureInfo("fr"));
        var anglais = Loc.Instantane(new CultureInfo("en"));
        foreach (var verdict in Enum.GetValues<FinVerdict>())
        {
            var bouton = OnboardingFin.CleDuBouton(verdict);
            Assert.True(neutre.ContainsKey(bouton), bouton);
            Assert.True(anglais.ContainsKey(bouton), bouton);

            var message = OnboardingFin.CleDuMessage(verdict);
            if (message.Length == 0) continue;
            Assert.True(neutre.ContainsKey(message), message);
            Assert.True(anglais.ContainsKey(message), message);
        }
    }

    // ------------------------------------------- la vue ne ferme jamais sans le verdict

    [Fact]
    public void La_vue_ne_ferme_le_parcours_qu_apres_une_fin_enregistree()
    {
        // Le défaut vivrait dans la VUE : fermer la fenêtre sur un échec, c'est promettre
        // « c'est prêt » à un parcours qui se rejouera. La garde vérifie que la fermeture
        // est GARDÉE par `TerminerLeParcours`. Contre-testée juste en dessous.
        var source = SansCommentaires(File.ReadAllText(
            Path.Combine(RacineDepot(), "UI", "OnboardingWindow.xaml.cs")));

        Assert.Empty(FermeturesNonGardees(source));
    }

    [Fact]
    public void La_garde_de_la_vue_parle_sur_une_fermeture_non_gardee()
    {
        // Contre-test : sans lui, un motif mal écrit déclarerait gardée une vue qui ne
        // l'est pas (vécu : un `[A-Z_]*` qui ratait les noms à chiffres a fait déclarer
        // manquante une variable présente).
        Assert.NotEmpty(FermeturesNonGardees("        if (_ecran == OnboardingScreen.Pret)\n        {\n            Close();\n        }"));
        Assert.NotEmpty(FermeturesNonGardees("            Fin?.Terminer();\n            Close();"));
        Assert.Empty(FermeturesNonGardees("            if (!TerminerLeParcours()) return;\n\n            Close();"));

        // La forme de « Passer » (§17.10 point 10) : la condition ouvre un bloc.
        Assert.Empty(FermeturesNonGardees(
            "        if (!TerminerLeParcours())\n        {\n            Afficher(x);\n"
            + "            return;\n        }\n\n        Close();"));

        // Et la complaisance reste exclue : un appel SANS refus testé n'est pas une garde.
        Assert.NotEmpty(FermeturesNonGardees("        TerminerLeParcours();\n        Close();"));
    }

    /// <summary>
    /// Fonction PURE — les <c>Close()</c> qui ne sont pas précédés, dans les huit lignes
    /// qui précèdent, du refus rendu par <c>TerminerLeParcours</c>.
    ///
    /// <para>Révision du 14/09/2026 (§17.10 point 10) : « Passer » ferme lui aussi le
    /// parcours, et il le fait sur un bloc — la garde reconnaît donc la CONDITION, plus
    /// seulement sa forme d'une ligne. Le contre-test vérifie qu'elle n'est pas devenue
    /// complaisante pour autant.</para>
    /// </summary>
    private static List<string> FermeturesNonGardees(string code)
    {
        var lignes = code.Replace("\r\n", "\n").Split('\n');
        var fautives = new List<string>();

        for (var i = 0; i < lignes.Length; i++)
        {
            if (!Regex.IsMatch(lignes[i], @"(?<![\w.])Close\(\)\s*;")) continue;

            var garde = false;
            for (var j = Math.Max(0, i - 8); j < i; j++)
                if (Regex.IsMatch(lignes[j], @"if\s*\(\s*!\s*TerminerLeParcours\(\)\s*\)"))
                    garde = true;

            if (!garde) fautives.Add(lignes[i]);
        }

        return fautives;
    }

    private static string SansCommentaires(string source)
        => Regex.Replace(Regex.Replace(source, @"/\*.*?\*/", " ", RegexOptions.Singleline), @"//[^\n]*", " ");

    private static string RacineDepot()
    {
        var dossier = new DirectoryInfo(AppContext.BaseDirectory);
        while (dossier is not null && !File.Exists(Path.Combine(dossier.FullName, "VoxLocal.csproj")))
            dossier = dossier.Parent;

        Assert.True(dossier is not null, "racine du dépôt introuvable depuis " + AppContext.BaseDirectory);
        return dossier!.FullName;
    }
}
