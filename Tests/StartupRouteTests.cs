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
    private static OnboardingSettings Noeud(bool termine, int etape = 0)
        => new() { Completed = termine, Step = etape };

    // ------------------------------------------------------------ les quatre situations

    [Fact]
    public void Une_installation_neuve_ouvre_le_parcours()
    {
        // Le cas du premier lancement : rien n'est fait, et le modèle n'est pas encore là
        // (installeur léger, §3.2). C'est le parcours qui pilotera le téléchargement.
        Assert.Equal(StartupRouteKind.Parcours,
                     OnboardingFlow.StartupRoute(Noeud(termine: false), modelePresent: false));
    }

    [Fact]
    public void Une_installation_terminee_avec_son_modele_ne_montre_aucun_ecran()
    {
        Assert.Equal(StartupRouteKind.Normal,
                     OnboardingFlow.StartupRoute(Noeud(termine: true, etape: 6), modelePresent: true));
    }

    [Fact]
    public void Un_modele_disparu_apres_coup_ouvre_la_reparation_pas_le_parcours()
    {
        // §17.8 deuxième point : dossier supprimé, installation corrompue. Une réparation
        // courte et sans cérémonie — surtout pas sept écrans d'accueil.
        Assert.Equal(StartupRouteKind.Telechargement,
                     OnboardingFlow.StartupRoute(Noeud(termine: true, etape: 6), modelePresent: false));
    }

    [Fact]
    public void Un_parcours_interrompu_a_la_troisieme_etape_reste_le_parcours()
    {
        // Modèle déjà installé (le téléchargement avait abouti avant la coupure) : cela ne
        // termine pas le parcours pour autant. `step` dit où reprendre (§17.7), il ne dit
        // jamais s'il faut reprendre.
        Assert.Equal(StartupRouteKind.Parcours,
                     OnboardingFlow.StartupRoute(Noeud(termine: false, etape: 3), modelePresent: true));
    }

    // --------------------------------------- « ne revoit jamais les sept écrans » (§17.8)

    [Fact]
    public void Une_installation_deja_faite_ne_revoit_jamais_les_sept_ecrans()
    {
        // Toutes les étapes plausibles, y compris hors bornes (un `settings.json` édité à
        // la main, §10.1 point 2), et les deux états possibles du modèle : `completed`
        // suffit à fermer le parcours, quoi que dise le reste du nœud.
        for (int etape = -3; etape <= 9; etape++)
        {
            foreach (bool modele in new[] { true, false })
            {
                var route = OnboardingFlow.StartupRoute(Noeud(termine: true, etape), modele);
                Assert.NotEqual(StartupRouteKind.Parcours, route);
                Assert.Equal(modele ? StartupRouteKind.Normal : StartupRouteKind.Telechargement, route);
            }
        }
    }

    [Fact]
    public void Un_noeud_repare_ne_rejoue_pas_le_parcours_au_parc_installe()
    {
        // §10.1 point 4 : un nœud absent ou nul appartient à un fichier ANTÉRIEUR au
        // parcours, donc à une installation existante. Le réparer en « pas terminé »
        // rejouerait l'accueil à tout le parc au premier redémarrage après la mise à jour.
        var repare = OnboardingSettings.CreateRepaired();

        Assert.Equal(StartupRouteKind.Normal, OnboardingFlow.StartupRoute(repare, modelePresent: true));
        Assert.Equal(StartupRouteKind.Telechargement, OnboardingFlow.StartupRoute(repare, modelePresent: false));
    }

    [Fact]
    public void Un_noeud_absent_est_refuse_jamais_deduit()
    {
        // Un `null` ne vaut pas « installation neuve » : la réparation du §10.1 a lieu au
        // chargement des réglages, pas ici, et deviner à ce point-là rejouerait le parcours.
        Assert.Throws<ArgumentNullException>(() => OnboardingFlow.StartupRoute(null!, modelePresent: true));
    }

    // -------------------------------------------- la garde : deux chemins qui ne fondent pas

    [Fact]
    public void Chacun_des_deux_ecrans_na_quun_seul_point_douverture()
    {
        var code = SansCommentaires(SourceDeApp());

        Assert.Equal(1, Occurrences(code, "new OnboardingWindow("));
        Assert.Equal(1, Occurrences(code, "new ModelDownloadWindow("));
    }

    [Fact]
    public void Le_parcours_nouvre_jamais_lecran_de_reparation_et_reciproquement()
    {
        var code = SansCommentaires(SourceDeApp());

        var parcours = CorpsDeMethode(code, "LancerLeParcours");
        Assert.Contains("new OnboardingWindow(", parcours, StringComparison.Ordinal);
        Assert.DoesNotContain("ModelDownloadWindow", parcours, StringComparison.Ordinal);

        var reparation = CorpsDeMethode(code, "ReparerLeModeleManquant");
        Assert.Contains("new ModelDownloadWindow(", reparation, StringComparison.Ordinal);
        Assert.DoesNotContain("Onboarding", reparation, StringComparison.Ordinal);
    }

    [Fact]
    public void Le_demarrage_obeit_a_la_fonction_pure_il_ne_decide_pas_lui_meme()
    {
        // §17.8 : le choix est la fonction pure, et rien d'autre. Un `if` sur `completed`
        // écrit à la main ici serait un second décideur, non testé, qui divergerait.
        var demarrage = CorpsDeMethode(SansCommentaires(SourceDeApp()), "EnsureModelThenLoad");

        Assert.Contains("OnboardingFlow.StartupRoute(", demarrage, StringComparison.Ordinal);
        Assert.DoesNotContain("new OnboardingWindow(", demarrage, StringComparison.Ordinal);
        Assert.DoesNotContain("new ModelDownloadWindow(", demarrage, StringComparison.Ordinal);
        Assert.DoesNotContain("Completed", demarrage, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------------- outillage

    private static string SourceDeApp()
    {
        var chemin = Path.Combine(RacineDepot(), "App.xaml.cs");
        Assert.True(File.Exists(chemin), "App.xaml.cs introuvable : " + chemin);
        return File.ReadAllText(chemin);
    }

    /// <summary>Retire commentaires de ligne, de bloc et de documentation : ils citent les
    /// deux fenêtres pour dire laquelle ouvre quoi, et doivent pouvoir continuer.</summary>
    private static string SansCommentaires(string source)
        => Regex.Replace(Regex.Replace(source, @"/\*.*?\*/", " ", RegexOptions.Singleline), @"//[^\n]*", " ");

    private static int Occurrences(string source, string motif)
    {
        int compte = 0;
        for (int i = source.IndexOf(motif, StringComparison.Ordinal); i >= 0;
             i = source.IndexOf(motif, i + motif.Length, StringComparison.Ordinal))
            compte++;
        return compte;
    }

    /// <summary>Le corps d'une méthode, par équilibre des accolades depuis sa déclaration.
    /// Les interpolations (`{etape}`) s'équilibrent d'elles-mêmes.</summary>
    private static string CorpsDeMethode(string code, string nom)
    {
        var declaration = Regex.Match(code, @"\bprivate\b[^\n]*\b" + nom + @"\s*\(");
        Assert.True(declaration.Success, "méthode introuvable dans App.xaml.cs : " + nom);

        int ouvrante = code.IndexOf('{', declaration.Index);
        Assert.True(ouvrante > 0, "corps introuvable pour " + nom);

        int profondeur = 0;
        for (int i = ouvrante; i < code.Length; i++)
        {
            if (code[i] == '{') profondeur++;
            else if (code[i] == '}' && --profondeur == 0)
                return code.Substring(ouvrante, i - ouvrante + 1);
        }

        Assert.Fail("accolades déséquilibrées autour de " + nom);
        return "";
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
