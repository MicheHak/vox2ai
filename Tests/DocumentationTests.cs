// Tests/DocumentationTests.cs — la documentation dit ce que le code fait (tâche [Z1]).
//
// Règle n° 1 du dépôt : `docs/SPEC.md` est normative, et une divergence se documente
// AVANT d'être codée. Le risque symétrique est plus discret : du code livré qu'aucune
// section ne décrit, ou — pire — une section qui décrit encore le monde d'avant. Un
// lecteur qui suit §4.1 ne trouve pas `Resources/`, un lecteur qui suit §5.8 croit que
// l'écran de téléchargement s'ouvre au premier lancement, et personne ne le remarque
// parce qu'un document ne compile pas.
//
// D'où ces quatre gardes. Elles ne jugent pas la prose : elles vérifient qu'un fichier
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
        // §17.8 : les deux chemins ne se fondent pas. §5.8 décrivait l'ancien monde —
        // « l'application lance d'abord le téléchargement du modèle (écran dédié) » —,
        // ce qui est devenu la RÉPARATION, pas l'accueil.
        var racine = RacineDepot();
        var chargement = Section(Spec(racine), "### 5.8 Chargement du modèle", "## 6. ");

        Assert.Contains("premier lancement", chargement, StringComparison.OrdinalIgnoreCase);
        Assert.True(chargement.Contains("§17.8", StringComparison.Ordinal),
                    "§5.8 parle du premier lancement sans renvoyer au branchement du §17.8");
    }

    [Fact]
    public void Le_18_4_ne_promet_pas_un_selecteur_de_langue_que_les_Parametres_n_ont_pas()
    {
        // La garde est branchée sur le CODE : tant que l'onglet Apparence n'expose pas
        // `appearance.language`, la spec doit le dire. Le jour où un humain tranche et
        // pose le sélecteur (reste humain, `harness/BUGS.md`), la garde se tait d'elle-même.
        var racine = RacineDepot();
        if (LesParametresExposentLaLangue(racine))
            return;

        var section = Section(Spec(racine), "### 18.4 ", "### 18.5 ");
        Assert.True(section.Contains("aucun sélecteur de langue", StringComparison.OrdinalIgnoreCase),
                    "§18.4 annonce le réglage modifiable dans Paramètres › Apparence, "
                    + "alors qu'aucun sélecteur n'y est posé : la précision manque");
    }

    // ------------------------------------------------------------------------- outillage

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
