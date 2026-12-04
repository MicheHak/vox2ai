// Tests/StartupRouteTests.cs — le branchement au démarrage (§17.8).
//
// Le choix entre les deux écrans d'ouverture est une fonction PURE : elle se prouve sans
// fenêtre, sans disque et sans réseau, comme `BuildInvocation` (Annexe D 92-93). C'est ce
// que la décision du §17.8 achète — sinon, « une installation déjà faite ne revoit jamais
// les sept écrans » resterait une phrase que personne ne peut vérifier autrement qu'en
// réinstallant l'application sur une machine neuve.
//
// La seconde moitié du fichier est une GARDE de structure sur `App.xaml.cs` : les deux
// chemins ne se fondent pas (§17.8), et ce qui les sépare est la disposition du code — un
// `ModelDownloadWindow` ouvert au milieu du parcours passerait toutes les assertions de
// la fonction pure et détruirait quand même le contrat.

using System.IO;
using System.Text.RegularExpressions;
using VoxLocal.Core;
using VoxLocal.Models;
using Xunit;

namespace VoxLocal.Tests;

public class StartupRouteTests
{
    private static OnboardingSettings Node(bool done, int step = 0)
        => new() { Completed = done, Step = step };

    // ------------------------------------------------------------ les quatre situations

    [Fact]
    public void Une_installation_neuve_ouvre_le_parcours()
    {
        // Le cas du premier lancement : rien n'est fait, et le modèle n'est pas encore là
        // (installeur léger, §3.2). C'est le parcours qui pilotera le téléchargement.
        Assert.Equal(StartupRouteKind.Onboarding,
                     OnboardingFlow.StartupRoute(Node(done: false), modelPresent: false));
    }

    [Fact]
    public void Une_installation_terminee_avec_son_modele_ne_montre_aucun_ecran()
    {
        Assert.Equal(StartupRouteKind.Normal,
                     OnboardingFlow.StartupRoute(Node(done: true, step: 6), modelPresent: true));
    }

    [Fact]
    public void Un_modele_disparu_apres_coup_ouvre_la_reparation_pas_le_parcours()
    {
        // §17.8 deuxième point : dossier supprimé, installation corrompue. Une réparation
        // courte et sans cérémonie — surtout pas sept écrans d'accueil.
        Assert.Equal(StartupRouteKind.Download,
                     OnboardingFlow.StartupRoute(Node(done: true, step: 6), modelPresent: false));
    }

    [Fact]
    public void Un_parcours_interrompu_a_la_troisieme_etape_reste_le_parcours()
    {
        // Modèle déjà installé (le téléchargement avait abouti avant la coupure) : cela ne
        // termine pas le parcours pour autant. `step` dit où reprendre (§17.7), il ne dit
        // jamais s'il faut reprendre.
        Assert.Equal(StartupRouteKind.Onboarding,
                     OnboardingFlow.StartupRoute(Node(done: false, step: 3), modelPresent: true));
    }

    // --------------------------------------- « ne revoit jamais les sept écrans » (§17.8)

    [Fact]
    public void Une_installation_deja_faite_ne_revoit_jamais_les_sept_ecrans()
    {
        // Toutes les étapes plausibles, y compris hors bornes (un `settings.json` édité à
        // la main, §10.1 point 2), et les deux états possibles du modèle : `completed`
        // suffit à fermer le parcours, quoi que dise le reste du nœud.
        for (int step = -3; step <= 9; step++)
        {
            foreach (bool model in new[] { true, false })
            {
                var route = OnboardingFlow.StartupRoute(Node(done: true, step), model);
                Assert.NotEqual(StartupRouteKind.Onboarding, route);
                Assert.Equal(model ? StartupRouteKind.Normal : StartupRouteKind.Download, route);
            }
        }
    }

    [Fact]
    public void Un_noeud_repare_ne_rejoue_pas_le_parcours_au_parc_installe()
    {
        // §10.1 point 4 : un nœud absent ou nul appartient à un fichier ANTÉRIEUR au
        // parcours, donc à une installation existante. Le réparer en « pas terminé »
        // rejouerait l'accueil à tout le parc au premier redémarrage après la mise à jour.
        var repaired = OnboardingSettings.CreateRepaired();

        Assert.Equal(StartupRouteKind.Normal, OnboardingFlow.StartupRoute(repaired, modelPresent: true));
        Assert.Equal(StartupRouteKind.Download, OnboardingFlow.StartupRoute(repaired, modelPresent: false));
    }

    [Fact]
    public void Un_noeud_absent_est_refuse_jamais_deduit()
    {
        // Un `null` ne vaut pas « installation neuve » : la réparation du §10.1 a lieu au
        // chargement des réglages, pas ici, et deviner à ce point-là rejouerait le parcours.
        Assert.Throws<ArgumentNullException>(() => OnboardingFlow.StartupRoute(null!, modelPresent: true));
    }

    // -------------------------------------------- la garde : deux chemins qui ne fondent pas

    [Fact]
    public void Chacun_des_deux_ecrans_na_quun_seul_point_douverture()
    {
        var code = WithoutComments(AppSource());

        Assert.Equal(1, Occurrences(code, "new OnboardingWindow("));
        Assert.Equal(1, Occurrences(code, "new ModelDownloadWindow("));
    }

    [Fact]
    public void Le_parcours_nouvre_jamais_lecran_de_reparation_et_reciproquement()
    {
        var code = WithoutComments(AppSource());

        var onboarding = MethodBody(code, "StartOnboarding");
        Assert.Contains("new OnboardingWindow(", onboarding, StringComparison.Ordinal);
        Assert.DoesNotContain("ModelDownloadWindow", onboarding, StringComparison.Ordinal);

        var repair = MethodBody(code, "RepairMissingModel");
        Assert.Contains("new ModelDownloadWindow(", repair, StringComparison.Ordinal);
        Assert.DoesNotContain("Onboarding", repair, StringComparison.Ordinal);
    }

    [Fact]
    public void Le_demarrage_obeit_a_la_fonction_pure_il_ne_decide_pas_lui_meme()
    {
        // §17.8 : le choix est la fonction pure, et rien d'autre. Un `if` sur `completed`
        // écrit à la main ici serait un second décideur, non testé, qui divergerait.
        var startup = MethodBody(WithoutComments(AppSource()), "EnsureModelThenLoad");

        Assert.Contains("OnboardingFlow.StartupRoute(", startup, StringComparison.Ordinal);
        Assert.DoesNotContain("new OnboardingWindow(", startup, StringComparison.Ordinal);
        Assert.DoesNotContain("new ModelDownloadWindow(", startup, StringComparison.Ordinal);
        Assert.DoesNotContain("Completed", startup, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------------- outillage

    private static string AppSource()
    {
        var path = Path.Combine(RepoRoot(), "App.xaml.cs");
        Assert.True(File.Exists(path), "App.xaml.cs introuvable : " + path);
        return File.ReadAllText(path);
    }

    /// <summary>Retire commentaires de ligne, de bloc et de documentation : ils citent les
    /// deux fenêtres pour dire laquelle ouvre quoi, et doivent pouvoir continuer.</summary>
    private static string WithoutComments(string source)
        => Regex.Replace(Regex.Replace(source, @"/\*.*?\*/", " ", RegexOptions.Singleline), @"//[^\n]*", " ");

    private static int Occurrences(string source, string pattern)
    {
        int count = 0;
        for (int i = source.IndexOf(pattern, StringComparison.Ordinal); i >= 0;
             i = source.IndexOf(pattern, i + pattern.Length, StringComparison.Ordinal))
            count++;
        return count;
    }

    /// <summary>Le corps d'une méthode, par équilibre des accolades depuis sa déclaration.
    /// Les interpolations (`{etape}`) s'équilibrent d'elles-mêmes.</summary>
    private static string MethodBody(string code, string name)
    {
        var declaration = Regex.Match(code, @"\bprivate\b[^\n]*\b" + name + @"\s*\(");
        Assert.True(declaration.Success, "méthode introuvable dans App.xaml.cs : " + name);

        int opening = code.IndexOf('{', declaration.Index);
        Assert.True(opening > 0, "corps introuvable pour " + name);

        int depth = 0;
        for (int i = opening; i < code.Length; i++)
        {
            if (code[i] == '{') depth++;
            else if (code[i] == '}' && --depth == 0)
                return code.Substring(opening, i - opening + 1);
        }

        Assert.Fail("accolades déséquilibrées autour de " + name);
        return "";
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
