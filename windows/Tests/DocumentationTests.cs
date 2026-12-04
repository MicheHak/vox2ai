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
        var root = RepoRoot();
        var tree = Section(Spec(root), "### 4.1 Arborescence du projet", "### 4.2 ");

        foreach (var path in NewFilesOfPlan31(root))
        {
            // La liste est DÉCOUVERTE sur le disque, jamais recopiée : un fichier neuf
            // du parcours ou de la localisation devra être documenté pour passer ici.
            var name = Path.GetFileName(path);
            Assert.True(tree.Contains(name, StringComparison.Ordinal),
                        $"§4.1 ne cite pas {name}, qui existe pourtant dans le dépôt");
        }
    }

    [Fact]
    public void L_arborescence_du_4_1_cite_le_cache_de_reprise_du_telechargement()
    {
        // `ModelPartialCache` n'a pas de fichier à lui (il vit dans `ModelDownloader.cs`) :
        // sans cette ligne, la reprise `Range` du §3.4 serait invisible à l'arborescence.
        var root = RepoRoot();
        var tree = Section(Spec(root), "### 4.1 Arborescence du projet", "### 4.2 ");

        Assert.Contains("ModelPartialCache", tree, StringComparison.Ordinal);
    }

    // ------------------------------------------- la convention « tout en français » (§18.2)

    [Fact]
    public void La_convention_du_CLAUDE_md_porte_l_exception_des_chaines_visibles()
    {
        // §18.2 : les chaînes VISIBLES sortent de la règle, le reste y entre. Tant que la
        // ligne de convention dit « tout en français » sans son exception, le premier
        // agent qui la lit rapatriera des libellés en dur dans le XAML.
        var root = RepoRoot();
        var line = ConventionLine(File.ReadAllText(Path.Combine(root, "CLAUDE.md")));

        Assert.Contains("Resources/", line, StringComparison.Ordinal);
        Assert.Contains("§18", line, StringComparison.Ordinal);
        Assert.Contains("visibles", line, StringComparison.OrdinalIgnoreCase);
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
        var root = RepoRoot();
        var loading = OnOneLine(
            Section(Spec(root), "### 5.8 Chargement du modèle", "## 6. "));

        foreach (var phrasing in FirstLaunchUnderDedicatedScreen)
        {
            Assert.False(loading.Contains(phrasing, StringComparison.OrdinalIgnoreCase),
                         $"§5.8 remet le premier lancement sous l'écran dédié (« {phrasing} »), "
                         + "alors que celui-ci est la réparation du §17.8");
        }

        // Le contrat positif : le paragraphe est étiqueté par la situation qu'il décrit — le
        // modèle absent —, et il renvoie au branchement qui tranche entre les deux chemins.
        Assert.Contains("**Modèle absent au démarrage", loading, StringComparison.Ordinal);
        Assert.Contains("premier lancement", loading, StringComparison.OrdinalIgnoreCase);
        Assert.True(loading.Contains("§17.8", StringComparison.Ordinal),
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
        var root = RepoRoot();
        if (SettingsExposeLanguage(root))
            return;

        var spec = Spec(root);
        var eighteenThree = OnOneLine(Section(spec, "### 18.3 ", "### 18.4 "));
        var eighteenFour = OnOneLine(Section(spec, "### 18.4 ", "### 18.5 "));

        foreach (var (title, text) in new[] { ("§18.3", eighteenThree), ("§18.4", eighteenFour) })
        {
            foreach (var promise in SelectorPromises)
            {
                Assert.False(text.Contains(promise, StringComparison.OrdinalIgnoreCase),
                             $"{title} annonce la langue « {promise} », alors qu'aucun "
                             + "sélecteur n'y est posé (§9.4)");
            }
        }

        // Et le dire, pour que l'absence soit un contrat et non un oubli.
        Assert.Contains("n'expose pas la langue", eighteenFour, StringComparison.OrdinalIgnoreCase);
    }

    // ------------------------------------------------------------------------- outillage

    /// <summary>
    /// Les tournures qui font du PREMIER lancement le moment où l'écran dédié télécharge.
    /// Nommées une à une, comme celles du sélecteur de langue : un motif large sur « premier
    /// lancement » interdirait aussi d'écrire que ce n'est PAS cet écran-là qui télécharge
    /// alors, ce qui est précisément ce que §5.8 doit dire depuis le §17.8.
    /// </summary>
    private static readonly string[] FirstLaunchUnderDedicatedScreen =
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
    private static readonly string[] SelectorPromises =
    [
        "modifiable dans Paramètres › Apparence",
        "modifiable depuis Paramètres › Apparence",
        "modifiable dans l'onglet Apparence",
        "changement de langue depuis Paramètres › Apparence",
    ];

    private static readonly char[] Blanks = [' ', '\t', '\r', '\n'];

    /// <summary>
    /// Le texte replié sur une seule ligne. La spec coupe ses phrases à 90 colonnes : un
    /// retour à la ligne tombe au milieu de « Paramètres › Apparence », et une recherche
    /// littérale passerait à côté de la promesse qu'on traque.
    /// </summary>
    private static string OnOneLine(string text)
        => string.Join(' ', text.Split(Blanks, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// Les fichiers de production nés du plan 31 : tout `Resources/`, les décisions
    /// d'écran de `Core/` et la fenêtre du parcours. Découverts, pas recopiés.
    /// </summary>
    private static IEnumerable<string> NewFilesOfPlan31(string root)
    {
        foreach (var file in Directory.GetFiles(Path.Combine(root, "Resources")))
            yield return file;

        foreach (var file in Directory.GetFiles(Path.Combine(root, "Core"), "Onboarding*.cs"))
            yield return file;

        foreach (var file in Directory.GetFiles(Path.Combine(root, "UI"), "OnboardingWindow.*"))
            yield return file;

        // Le verdict du micro (§17.4) ne porte pas le préfixe : il est nommé.
        yield return Path.Combine(root, "Core", "MicCheck.cs");
    }

    private static bool SettingsExposeLanguage(string root)
    {
        foreach (var file in Directory.GetFiles(Path.Combine(root, "UI"), "SettingsWindow*"))
        {
            var content = File.ReadAllText(file);
            if (content.Contains("appearance.language", StringComparison.OrdinalIgnoreCase)
                || content.Contains("Appearance.Language", StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private static string ConventionLine(string claudeMd)
    {
        foreach (var line in claudeMd.Split('\n'))
        {
            if (line.Contains("Tout en français", StringComparison.Ordinal))
                return line;
        }

        Assert.Fail("la ligne de convention « Tout en français » a disparu du CLAUDE.md");
        return "";
    }

    private static string Spec(string root)
        => File.ReadAllText(Path.Combine(root, "docs", "SPEC.md"));

    /// <summary>Le texte compris entre deux titres de la spec, bornes comprises.</summary>
    private static string Section(string text, string start, string end)
    {
        var startIndex = text.IndexOf(start, StringComparison.Ordinal);
        Assert.True(startIndex >= 0, $"section introuvable dans docs/SPEC.md : {start}");

        var arrival = text.IndexOf(end, startIndex + start.Length, StringComparison.Ordinal);
        Assert.True(arrival >= 0, $"fin de section introuvable dans docs/SPEC.md : {end}");

        return text[startIndex..arrival];
    }

    private static string RepoRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "VoxLocal.csproj")))
            folder = folder.Parent;

        Assert.True(folder is not null, "racine du dépôt introuvable depuis " + AppContext.BaseDirectory);
        return folder!.FullName;
    }
}
