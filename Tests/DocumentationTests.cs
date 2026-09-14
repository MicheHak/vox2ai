// Tests/DocumentationTests.cs — la documentation dit ce que le code fait (tâche [Z1]).
//
// Règle n° 1 du dépôt : `docs/SPEC.md` est normative, et une divergence se documente
// AVANT d'être codée. Le risque symétrique est plus discret : du code livré qu'aucune
// section ne décrit, ou — pire — une section qui décrit encore le monde d'avant. Un
// lecteur qui suit §4.1 ne trouve pas `Resources/`, un lecteur qui suit §5.8 croit que
// l'écran de téléchargement s'ouvre au premier lancement, et personne ne le remarque
// parce qu'un document ne compile pas.
//
// D'où ces cinq gardes. Elles ne jugent pas la prose : elles vérifient qu'un fichier
// présent sur le disque est cité dans l'arborescence, et qu'aucune des trois sections
// touchées par le plan 31 ne promet ce que le code ne fait pas. Le jour où quelqu'un
// ajoute un écran au parcours sans l'écrire dans la spec, la première garde vire au
// rouge — c'est tout ce qu'on lui demande.

using System.IO;
using Xunit;

namespace VoxLocal.Tests;

public class DocumentationTests
{
    // ------------------------------------------------------------ §4.1 : l'arborescence

    [Fact]
    public void L_arborescence_du_4_1_cite_chaque_fichier_neuf_du_parcours_et_des_langues()
    {
        var racine = RacineDepot();
        var arborescence = Section(Spec(racine), "### 4.1 Arborescence du projet", "### 4.2 ");

        foreach (var chemin in FichiersNeufsDuPlan31(racine))
        {
            // La liste est DÉCOUVERTE sur le disque, jamais recopiée : un fichier neuf
            // du parcours ou de la localisation devra être documenté pour passer ici.
            var nom = Path.GetFileName(chemin);
            Assert.True(arborescence.Contains(nom, StringComparison.Ordinal),
                        $"§4.1 ne cite pas {nom}, qui existe pourtant dans le dépôt");
        }
    }

    [Fact]
    public void L_arborescence_du_4_1_cite_le_cache_de_reprise_du_telechargement()
    {
        // `ModelPartialCache` n'a pas de fichier à lui (il vit dans `ModelDownloader.cs`) :
        // sans cette ligne, la reprise `Range` du §3.4 serait invisible à l'arborescence.
        var racine = RacineDepot();
        var arborescence = Section(Spec(racine), "### 4.1 Arborescence du projet", "### 4.2 ");

        Assert.Contains("ModelPartialCache", arborescence, StringComparison.Ordinal);
    }

    // ------------------------------------------- la convention « tout en français » (§18.2)

    [Fact]
    public void La_convention_du_CLAUDE_md_porte_l_exception_des_chaines_visibles()
    {
        // §18.2 : les chaînes VISIBLES sortent de la règle, le reste y entre. Tant que la
        // ligne de convention dit « tout en français » sans son exception, le premier
        // agent qui la lit rapatriera des libellés en dur dans le XAML.
        var racine = RacineDepot();
        var ligne = LigneDeLaConvention(File.ReadAllText(Path.Combine(racine, "CLAUDE.md")));

        Assert.Contains("Resources/", ligne, StringComparison.Ordinal);
        Assert.Contains("§18", ligne, StringComparison.Ordinal);
        Assert.Contains("visibles", ligne, StringComparison.OrdinalIgnoreCase);
    }

    // --------------------------------------------------- les sections qui disaient le passé

    [Fact]
    public void Le_5_8_ne_fait_plus_du_premier_lancement_l_ecran_de_telechargement()
    {
        // §17.8 : les deux chemins ne se fondent pas. §5.8 étiquetait « Premier lancement »
        // un paragraphe qui ouvrait l'écran dédié — l'ancien monde, devenu la RÉPARATION et
        // jamais l'accueil. La garde porte sur la PHRASE DE TÊTE, pas sur une note de bas de
        // section : une note qui contredit sa propre tête ne corrige rien, le lecteur pressé
        // s'arrête à la tête (même défaut, même remède qu'au §18.4).
        var racine = RacineDepot();
        var chargement = SurUneSeuleLigne(
            Section(Spec(racine), "### 5.8 Chargement du modèle", "## 6. "));

        foreach (var tournure in PremierLancementSousLEcranDedie)
        {
            Assert.False(chargement.Contains(tournure, StringComparison.OrdinalIgnoreCase),
                         $"§5.8 remet le premier lancement sous l'écran dédié (« {tournure} »), "
                         + "alors que celui-ci est la réparation du §17.8");
        }

        // Le contrat positif : le paragraphe est étiqueté par la situation qu'il décrit — le
        // modèle absent —, et il renvoie au branchement qui tranche entre les deux chemins.
        Assert.Contains("**Modèle absent au démarrage", chargement, StringComparison.Ordinal);
        Assert.Contains("premier lancement", chargement, StringComparison.OrdinalIgnoreCase);
        Assert.True(chargement.Contains("§17.8", StringComparison.Ordinal),
                    "§5.8 parle du premier lancement sans renvoyer au branchement du §17.8");
    }

    [Fact]
    public void Ni_le_18_3_ni_le_18_4_ne_promettent_un_selecteur_de_langue_absent_des_Parametres()
    {
        // La garde est branchée sur le CODE : tant que l'onglet Apparence n'expose pas
        // `appearance.language`, aucune des deux sections ne doit donner les Paramètres pour
        // un chemin de modification — ni dans sa phrase de tête, ni ailleurs. Une note de
        // bas de section qui contredit sa propre phrase de tête ne corrige rien : le lecteur
        // pressé s'arrête à la phrase. Le jour où un humain tranche et pose le sélecteur
        // (reste humain, `harness/BUGS.md`), la garde se tait d'elle-même.
        var racine = RacineDepot();
        if (LesParametresExposentLaLangue(racine))
            return;

        var spec = Spec(racine);
        var dixHuitTrois = SurUneSeuleLigne(Section(spec, "### 18.3 ", "### 18.4 "));
        var dixHuitQuatre = SurUneSeuleLigne(Section(spec, "### 18.4 ", "### 18.5 "));

        foreach (var (titre, texte) in new[] { ("§18.3", dixHuitTrois), ("§18.4", dixHuitQuatre) })
        {
            foreach (var promesse in PromessesDuSelecteur)
            {
                Assert.False(texte.Contains(promesse, StringComparison.OrdinalIgnoreCase),
                             $"{titre} annonce la langue « {promesse} », alors qu'aucun "
                             + "sélecteur n'y est posé (§9.4)");
            }
        }

        // Et le dire, pour que l'absence soit un contrat et non un oubli.
        Assert.Contains("n'expose pas la langue", dixHuitQuatre, StringComparison.OrdinalIgnoreCase);
    }

    // ------------------------------------------------------------------------- outillage

    /// <summary>
    /// Les tournures qui font du PREMIER lancement le moment où l'écran dédié télécharge.
    /// Nommées une à une, comme celles du sélecteur de langue : un motif large sur « premier
    /// lancement » interdirait aussi d'écrire que ce n'est PAS cet écran-là qui télécharge
    /// alors, ce qui est précisément ce que §5.8 doit dire depuis le §17.8.
    /// </summary>
    private static readonly string[] PremierLancementSousLEcranDedie =
    [
        "l'application lance d'abord le téléchargement du modèle (écran dédié)",
        "**Premier lancement (§3.2, §3.4).**",
    ];

    /// <summary>
    /// Les tournures qui font des Paramètres un chemin de modification de la langue.
    /// Nommées une à une, jamais déduites d'un motif — même doctrine que la liste blanche
    /// du §18.5 : un motif large sur « Apparence » interdirait aussi d'écrire que le
    /// sélecteur n'existe PAS, qui est précisément ce que la spec doit dire aujourd'hui.
    /// </summary>
    private static readonly string[] PromessesDuSelecteur =
    [
        "modifiable dans Paramètres › Apparence",
        "modifiable depuis Paramètres › Apparence",
        "modifiable dans l'onglet Apparence",
        "changement de langue depuis Paramètres › Apparence",
    ];

    private static readonly char[] Blancs = [' ', '\t', '\r', '\n'];

    /// <summary>
    /// Le texte replié sur une seule ligne. La spec coupe ses phrases à 90 colonnes : un
    /// retour à la ligne tombe au milieu de « Paramètres › Apparence », et une recherche
    /// littérale passerait à côté de la promesse qu'on traque.
    /// </summary>
    private static string SurUneSeuleLigne(string texte)
        => string.Join(' ', texte.Split(Blancs, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// Les fichiers de production nés du plan 31 : tout `Resources/`, les décisions
    /// d'écran de `Core/` et la fenêtre du parcours. Découverts, pas recopiés.
    /// </summary>
    private static IEnumerable<string> FichiersNeufsDuPlan31(string racine)
    {
        foreach (var fichier in Directory.GetFiles(Path.Combine(racine, "Resources")))
            yield return fichier;

        foreach (var fichier in Directory.GetFiles(Path.Combine(racine, "Core"), "Onboarding*.cs"))
            yield return fichier;

        foreach (var fichier in Directory.GetFiles(Path.Combine(racine, "UI"), "OnboardingWindow.*"))
            yield return fichier;

        // Le verdict du micro (§17.4) ne porte pas le préfixe : il est nommé.
        yield return Path.Combine(racine, "Core", "MicCheck.cs");
    }

    private static bool LesParametresExposentLaLangue(string racine)
    {
        foreach (var fichier in Directory.GetFiles(Path.Combine(racine, "UI"), "SettingsWindow*"))
        {
            var contenu = File.ReadAllText(fichier);
            if (contenu.Contains("appearance.language", StringComparison.OrdinalIgnoreCase)
                || contenu.Contains("Appearance.Language", StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private static string LigneDeLaConvention(string claudeMd)
    {
        foreach (var ligne in claudeMd.Split('\n'))
        {
            if (ligne.Contains("Tout en français", StringComparison.Ordinal))
                return ligne;
        }

        Assert.Fail("la ligne de convention « Tout en français » a disparu du CLAUDE.md");
        return "";
    }

    private static string Spec(string racine)
        => File.ReadAllText(Path.Combine(racine, "docs", "SPEC.md"));

    /// <summary>Le texte compris entre deux titres de la spec, bornes comprises.</summary>
    private static string Section(string texte, string debut, string fin)
    {
        var depart = texte.IndexOf(debut, StringComparison.Ordinal);
        Assert.True(depart >= 0, $"section introuvable dans docs/SPEC.md : {debut}");

        var arrivee = texte.IndexOf(fin, depart + debut.Length, StringComparison.Ordinal);
        Assert.True(arrivee >= 0, $"fin de section introuvable dans docs/SPEC.md : {fin}");

        return texte[depart..arrivee];
    }

    private static string RacineDepot()
    {
        var dossier = new DirectoryInfo(AppContext.BaseDirectory);
        while (dossier is not null && !File.Exists(Path.Combine(dossier.FullName, "VoxLocal.csproj")))
            dossier = dossier.Parent;

        Assert.True(dossier is not null, "racine du dépôt introuvable depuis " + AppContext.BaseDirectory);
        return dossier!.FullName;
    }
}
