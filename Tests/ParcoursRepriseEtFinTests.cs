// Tests/ParcoursRepriseEtFinTests.cs — la reprise, « Passer », la fin et le retour
// arrière du raccourci (§17.10 points 9, 10, 12 et 13).
//
// Quatre défauts de la relecture du 14/09/2026, et un seul patron : la décision existait,
// le raccordement manquait.
//
//   G01 — reprendre à l'écran ② ou ③ ne relançait jamais le téléchargement (l'écran ① est
//         le seul à le lancer), et ne réévaluait pas les écrans conditionnels : on
//         rouvrait l'écran ③ alors que le raccourci était toujours confisqué, et l'écran ④
//         alors que le modèle n'était pas là. Reproduction du rapport : reprise à 2 sans
//         modèle, « Continuer » ⇒ attente, 0 tentative, PasDemarre — pour toujours.
//   G02 — « Passer » naviguait vers l'écran ⑦ sans rien écrire : l'utilisateur devait
//         encore cliquer « Commencer ». Et toute fermeture annulait la tentative
//         d'installation, y compris une fin volontaire réussie.
//   G09 — « C'est prêt » s'affichait en titre AVANT toute écriture, et restait en place
//         après un échec, au-dessus du message disant que rien n'avait pu s'enregistrer.
//   G12 — un remplaçant accepté par Windows mais refusé par le disque laissait Windows et
//         l'écran sur deux combinaisons différentes.

using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using VoxLocal.Core;
using VoxLocal.Models;
using VoxLocal.Services;
using VoxLocal.UI;
using Xunit;

namespace VoxLocal.Tests;

[Collection("WPF")]
public class ParcoursRepriseEtFinTests : IDisposable
{
    private readonly string _dir;
    private readonly Logger _log = TestLog.Create();

    /// <summary>Ce que le délégué d'enregistrement a reçu — rien ne part vers Windows.</summary>
    private readonly List<(uint Modificateurs, uint Touche)> _essais = new();

    /// <summary>Les combinaisons que le faux Windows REFUSE (modificateurs, touche).</summary>
    private readonly HashSet<(uint, uint)> _confisquees = new();

    public ParcoursRepriseEtFinTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort */ }
        GC.SuppressFinalize(this);
    }

    // ════════════ §17.10 point 13 — la reprise reconstruit ses prérequis ═════════════════

    /// <summary>
    /// Le cœur de G01 : l'écran ① est le SEUL à lancer l'installation. Reprendre ailleurs
    /// sans modèle doit donc la rattraper — sinon l'écran d'attente montre « pas démarré »
    /// indéfiniment, les boutons de relance exigeant un échec préalable.
    /// </summary>
    [Theory]
    // reprise à l'écran ① : il lancera lui-même en sortant, on ne double pas.
    [InlineData(OnboardingScreen.Bonjour, false, false, false)]
    // reprise plus loin, modèle absent, rien de lancé : c'est exactement le trou.
    [InlineData(OnboardingScreen.Micro, false, false, true)]
    [InlineData(OnboardingScreen.Touche, false, false, true)]
    [InlineData(OnboardingScreen.Ia, false, false, true)]
    // modèle déjà là : rien à installer.
    [InlineData(OnboardingScreen.Micro, true, false, false)]
    // une tentative court déjà : on n'en lance pas une seconde (§3.4 point 7).
    [InlineData(OnboardingScreen.Micro, false, true, false)]
    public void Une_reprise_rattrape_le_depart_du_telechargement(
        OnboardingScreen ecran, bool modelePret, bool dejaDemarre, bool attendu)
        => Assert.Equal(attendu, OnboardingFlow.DepartARattraper(ecran, modelePret, dejaDemarre));

    /// <summary>
    /// L'autre moitié de G01 : les écrans conditionnels ne sont jamais persistés (§17.7),
    /// ils se DÉDUISENT. Une reprise doit donc appliquer les mêmes substitutions que
    /// <c>NextStep</c> — sinon on rouvre l'écran ③ sur un raccourci toujours confisqué.
    /// </summary>
    [Fact]
    public void Une_reprise_reevalue_les_ecrans_conditionnels()
    {
        var ordinaire = new OnboardingState(ModelePret: true, RaccourciEnConflit: false, IaConfiguree: false);

        // Sans rien de particulier, la reprise rend l'écran mémorisé.
        Assert.Equal(OnboardingScreen.Touche, OnboardingFlow.Reprendre(2, ordinaire));
        Assert.Equal(OnboardingScreen.Dictee, OnboardingFlow.Reprendre(3, ordinaire));

        // Raccourci confisqué : l'écran de conflit prend la place de l'écran ③ (§17.5).
        Assert.Equal(OnboardingScreen.ConflitTouche,
                     OnboardingFlow.Reprendre(2, ordinaire with { RaccourciEnConflit = true }));

        // Modèle absent : l'attente prend la place de l'écran ④ — c'est la reproduction
        // exacte du rapport, « étape persistée 3 → Dictee, même sans modèle ».
        Assert.Equal(OnboardingScreen.Attente,
                     OnboardingFlow.Reprendre(3, ordinaire with { ModelePret = false }));

        // Et les autres écrans ne bougent pas : la reprise n'invente aucune substitution.
        Assert.Equal(OnboardingScreen.Ia, OnboardingFlow.Reprendre(4, ordinaire with { ModelePret = false }));
        Assert.Equal(OnboardingScreen.Bonjour, OnboardingFlow.Reprendre(0, ordinaire with { RaccourciEnConflit = true }));
    }

    /// <summary>Le raccordement : <c>App</c> ouvre le parcours par la reprise RÉÉVALUÉE et
    /// rattrape le départ. Une <see cref="Application"/> WPF ne s'instancie pas dans une
    /// suite de tests ; la garde lit donc le point d'appel.</summary>
    [Fact]
    public void Le_demarrage_ouvre_le_parcours_sur_la_reprise_reevaluee_et_rattrape_le_depart()
    {
        var code = File.ReadAllText(Path.Combine(RacineDepot(), "App.xaml.cs"));

        Assert.Contains("OnboardingFlow.Reprendre(etape, fenetre.Etat)", code, StringComparison.Ordinal);
        Assert.Contains("OnboardingFlow.DepartARattraper(", code, StringComparison.Ordinal);

        // Et le rattrapage est joué AVANT que la fenêtre ne prenne la main.
        var rattrapage = code.IndexOf("ReconstruireLesPrerequis(fenetre", StringComparison.Ordinal);
        var modale = code.IndexOf("fenetre.ShowDialog()", StringComparison.Ordinal);
        Assert.True(rattrapage > 0 && rattrapage < modale,
                    "les prérequis de la reprise doivent être reconstruits avant ShowDialog (§17.10 point 13)");
    }

    // ════════════════ §17.10 point 10 — « Passer » TERMINE le parcours ═══════════════════

    /// <summary>
    /// Le constat G02, sur la vraie fenêtre : « Passer » écrit <c>completed</c> et referme.
    /// Avant, il déposait l'utilisateur sur l'écran ⑦ avec <c>completed = false</c>, et lui
    /// demandait un clic de plus.
    /// </summary>
    [Fact]
    public void Passer_ecrit_la_fin_du_parcours_et_referme_la_fenetre()
    {
        SurUnThreadSta(() =>
        {
            var reglages = new SettingsService(_log, _dir);
            var fermetures = 0;

            var fenetre = new OnboardingWindow(0) { Fin = new OnboardingFin(reglages, _log) };
            fenetre.Closed += (_, _) => fermetures++;
            fenetre.Afficher(OnboardingScreen.Micro);
            fenetre.Show();

            Assert.False(reglages.Current.Onboarding.Completed);

            ((Button)fenetre.FindName("PasserBouton")).RaiseEvent(new RoutedEventArgs(Clic));

            Assert.True(reglages.Current.Onboarding.Completed);
            Assert.Equal(1, fermetures);

            // Et il voyage par le fichier : c'est lui que `StartupRoute` relira (§17.8).
            Assert.True(new SettingsService(_log, _dir).Load().Onboarding.Completed);
        });
    }

    /// <summary>
    /// §9.7 : une écriture refusée ne referme rien et ne promet rien. L'écran ⑦ prend la
    /// place, dit l'échec et propose de réessayer — se fermer sur un refus promettrait un
    /// parcours terminé qui se rejouerait au prochain démarrage (patron AST-10).
    /// </summary>
    [Fact]
    public void Passer_sur_un_disque_qui_refuse_n_annonce_rien_et_reste()
    {
        SurUnThreadSta(() =>
        {
            var stockage = new StockageCapricieux();
            var reglages = new SettingsService(_log, _dir, stockage);
            var fermetures = 0;

            var fenetre = new OnboardingWindow(0) { Fin = new OnboardingFin(reglages, _log) };
            fenetre.Closed += (_, _) => fermetures++;
            fenetre.Afficher(OnboardingScreen.Micro);
            fenetre.Show();

            stockage.EchecEcriture = new IOException("disque plein");
            ((Button)fenetre.FindName("PasserBouton")).RaiseEvent(new RoutedEventArgs(Clic));

            Assert.False(reglages.Current.Onboarding.Completed);
            Assert.Equal(0, fermetures);
            Assert.Equal(OnboardingScreen.Pret, fenetre.EcranCourant);

            fenetre.Close();
        });
    }

    /// <summary>
    /// La seconde moitié de G02 : une fin VOLONTAIRE ne doit pas annuler l'installation
    /// encore nécessaire (§17.6). <c>App</c> distingue désormais l'abandon de la fin ; la
    /// garde lit le point d'appel, faute de pouvoir instancier l'application.
    /// </summary>
    [Fact]
    public void Seule_une_fermeture_d_abandon_annule_le_telechargement()
    {
        var code = File.ReadAllText(Path.Combine(RacineDepot(), "App.xaml.cs"));
        var position = code.IndexOf("telechargement.Annuler();", StringComparison.Ordinal);

        Assert.True(position > 0, "App.xaml.cs n'annule plus jamais la tentative d'installation");
        Assert.Equal(-1, code.IndexOf("telechargement.Annuler();", position + 1, StringComparison.Ordinal));

        var avant = code.Substring(Math.Max(0, position - 500), Math.Min(500, position));
        Assert.Contains("!_settings.Current.Onboarding.Completed", avant, StringComparison.Ordinal);
    }

    // ═════════════════ §17.10 point 9 — l'écran ⑦ dit l'état réel ════════════════════════

    [Fact]
    public void Le_titre_de_la_fin_suit_ce_qui_a_ete_reellement_enregistre()
    {
        // Avant toute tentative : on ne promet pas, on annonce ce qui est en place.
        Assert.Equal("Parcours_Pret_Avant_Titre", OnboardingFin.Entete(FinVerdict.EnAttente, true).Titre);

        // Modèle absent (arrivée par « Continuer » depuis la panne réseau, §17.5 point 3).
        Assert.Equal("Parcours_Pret_SansModele_Titre", OnboardingFin.Entete(FinVerdict.EnAttente, false).Titre);

        // Enregistré : et SEULEMENT là.
        Assert.Equal("Parcours_Pret_Titre", OnboardingFin.Entete(FinVerdict.Termine, true).Titre);

        // Refusé : le titre le dit, il ne laisse pas le message le démentir tout seul.
        Assert.Equal("Parcours_Pret_Echec_Titre", OnboardingFin.Entete(FinVerdict.EchecDEcriture, true).Titre);
        Assert.Equal("Parcours_Pret_Echec_SousTitre", OnboardingFin.Entete(FinVerdict.EchecDEcriture, true).SousTitre);

        // « C'est prêt » n'apparaît QUE sur le verdict enregistré — les trois autres états
        // ne doivent jamais pouvoir le rendre (c'est le défaut G09 en une assertion).
        foreach (var verdict in new[] { FinVerdict.EnAttente, FinVerdict.EchecDEcriture })
        {
            Assert.NotEqual("Parcours_Pret_Titre", OnboardingFin.Entete(verdict, true).Titre);
            Assert.NotEqual("Parcours_Pret_Titre", OnboardingFin.Entete(verdict, false).Titre);
        }
    }

    /// <summary>
    /// Le raccordement, sur la vraie fenêtre : après une fin refusée, le TITRE affiché
    /// change lui aussi. C'est la reproduction exacte du rapport — « completed=False,
    /// message d'échec et bouton Réessayer, avec “C'est prêt” toujours en titre ».
    /// </summary>
    [Fact]
    public void Apres_une_fin_refusee_la_vue_ne_dit_plus_c_est_pret()
    {
        SurUnThreadSta(() =>
        {
            var stockage = new StockageCapricieux();
            var reglages = new SettingsService(_log, _dir, stockage);

            var fenetre = new OnboardingWindow(0)
            {
                Fin = new OnboardingFin(reglages, _log),
                Etat = new OnboardingState(ModelePret: true, RaccourciEnConflit: false, IaConfiguree: false),
            };
            fenetre.Afficher(OnboardingScreen.Pret);

            var titre = (TextBlock)fenetre.FindName("TitreTexte");
            Assert.Equal(VoxLocal.Resources.Loc.T("Parcours_Pret_Avant_Titre"), titre.Text);

            stockage.EchecEcriture = new IOException("disque plein");
            ((Button)fenetre.FindName("BoutonPrincipal")).RaiseEvent(new RoutedEventArgs(Clic));

            Assert.False(reglages.Current.Onboarding.Completed);
            Assert.Equal(VoxLocal.Resources.Loc.T("Parcours_Pret_Echec_Titre"), titre.Text);
            Assert.NotEqual(VoxLocal.Resources.Loc.T("Parcours_Pret_Titre"), titre.Text);

            // Le bouton propose de réessayer, et un second essai réussi ferme le parcours.
            var bouton = (Button)fenetre.FindName("BoutonPrincipal");
            Assert.Equal(VoxLocal.Resources.Loc.T("Commun_Reessayer"), bouton.Content);
        });
    }

    // ══════ §17.10 point 12 — l'état système revient quand l'écriture ne suit pas ═════════

    /// <summary>
    /// Le constat G12 : Windows gardait la combinaison que le disque avait refusée, tandis
    /// que les réglages, les capuchons et l'écran ⑥ décrivaient l'ancienne. Le
    /// remplacement rejoue donc l'enregistrement de la PRÉCÉDENTE quand l'écriture échoue.
    /// </summary>
    [Fact]
    public void Un_remplacant_non_ecrit_rend_aussi_l_enregistrement_systeme()
    {
        var stockage = new StockageCapricieux();
        var reglages = Reglages(stockage);
        var ecran = new OnboardingHotkey(reglages, _log, Enregistrer);

        stockage.EchecEcriture = new IOException("disque plein");
        var resultat = ecran.Remplacer(0x0002, 0x44, "Ctrl + D");   // Ctrl + D

        Assert.True(resultat.Enregistre);
        Assert.False(resultat.Retenu);
        Assert.True(resultat.SystemeCoherent);

        // Deux essais : la nouvelle, puis la PRÉCÉDENTE qu'on rétablit.
        Assert.Equal(2, _essais.Count);
        Assert.Equal((0x0002u, 0x44u), _essais[0]);
        Assert.Equal((0x0002u, 0xDEu), _essais[1]);

        // Et la mémoire est revenue à ce que le fichier porte (§9.7).
        Assert.Equal(0xDEu, reglages.Current.Hotkey.VirtualKey);
    }

    /// <summary>
    /// Le cas qui a mené là : l'ANCIENNE combinaison était justement confisquée. On ne peut
    /// pas la rétablir — et prétendre que rien n'a bougé serait faux. L'écran doit dire que
    /// la nouvelle marche jusqu'au redémarrage, pas au-delà.
    /// </summary>
    [Fact]
    public void Quand_l_ancienne_combinaison_est_confisquee_l_ecran_dit_le_provisoire()
    {
        var stockage = new StockageCapricieux();
        var reglages = Reglages(stockage);
        _confisquees.Add((0x0002u, 0xDEu));   // l'ancienne est prise : c'est pour ça qu'on en change

        var ecran = new OnboardingHotkey(reglages, _log, Enregistrer);

        stockage.EchecEcriture = new IOException("disque plein");
        var resultat = ecran.Remplacer(0x0002, 0x44, "Ctrl + D");

        Assert.True(resultat.Enregistre);
        Assert.False(resultat.Retenu);
        Assert.False(resultat.SystemeCoherent);
        Assert.Equal(0xDEu, reglages.Current.Hotkey.VirtualKey);
    }

    /// <summary>Sur le chemin nominal, rien n'est rejoué : un seul essai part vers
    /// Windows, et l'état est cohérent.</summary>
    [Fact]
    public void Un_remplacant_retenu_ne_rejoue_rien()
    {
        var ecran = new OnboardingHotkey(Reglages(), _log, Enregistrer);

        var resultat = ecran.Remplacer(0x0002, 0x44, "Ctrl + D");

        Assert.True(resultat.Retenu);
        Assert.True(resultat.SystemeCoherent);
        Assert.Single(_essais);
    }

    /// <summary>
    /// Le raccordement : après un remplacement NON retenu, la vue réaffiche le libellé que
    /// le FICHIER porte — le champ de capture ne garde pas la combinaison tentée pendant
    /// que les capuchons décrivent l'ancienne.
    /// </summary>
    [Fact]
    public void Apres_un_remplacement_refuse_la_vue_revient_au_libelle_du_fichier()
    {
        SurUnThreadSta(() =>
        {
            var stockage = new StockageCapricieux();
            var reglages = Reglages(stockage);

            var fenetre = new OnboardingWindow(0)
            {
                Touche = new OnboardingHotkey(reglages, _log, Enregistrer, "Déjà prise."),
            };
            fenetre.Afficher(OnboardingScreen.ConflitTouche);

            // Le champ porte la combinaison TENTÉE, comme après une vraie frappe : c'est
            // exactement l'état que le rapport décrit — « le champ peut montrer la
            // combinaison tentée tandis que les capuchons décrivent l'ancienne ».
            Capteur(fenetre).Text = "Ctrl + D";

            stockage.EchecEcriture = new IOException("disque plein");
            fenetre.OnRaccourciCapture(0x0002, 0x44, "Ctrl + D");

            // Les capuchons et le champ portent de nouveau « Ctrl + ² » : ce que le fichier dit.
            Assert.Equal("Ctrl + ²", Capteur(fenetre).Text);
            Assert.Equal("Ctrl + ²", reglages.Current.Hotkey.Display);
        });
    }

    // ────────────────────────────────────────────────────────────────────────── outillage

    private static readonly RoutedEvent Clic = System.Windows.Controls.Primitives.ButtonBase.ClickEvent;

    private SettingsService Reglages(IPersistentStore? stockage = null)
    {
        var reglages = new SettingsService(_log, _dir, stockage);
        reglages.Current.Hotkey = new HotkeySettings { Modifiers = 0x0002, VirtualKey = 0xDE, Display = "Ctrl + ²" };
        return reglages;
    }

    private bool Enregistrer(uint modificateurs, uint toucheVirtuelle, out string? erreur)
    {
        _essais.Add((modificateurs, toucheVirtuelle));

        if (_confisquees.Contains((modificateurs, toucheVirtuelle)))
        {
            erreur = "Ce raccourci est déjà utilisé par une autre application.";
            return false;
        }

        erreur = null;
        return true;
    }

    private static UI.Controls.HotkeyRecorder Capteur(OnboardingWindow fenetre)
    {
        var contenu = (StackPanel)((ContentControl)fenetre.FindName("Contenu")).Content;
        return contenu.Children.OfType<UI.Controls.HotkeyRecorder>().Single();
    }

    private static void SurUnThreadSta(Action action)
    {
        Exception? capturee = null;
        var fil = new Thread(() =>
        {
            try
            {
                SynchronizationContext.SetSynchronizationContext(
                    new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));

                if (Application.Current is null)
                {
                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    app.Resources.MergedDictionaries.Add(new ResourceDictionary
                    {
                        Source = new Uri("pack://application:,,,/VoxLocal;component/UI/Glass/Theme.xaml"),
                    });
                }

                VoxLocal.UI.Glass.GlassTheme.Initialize();
                action();
            }
            catch (Exception ex)
            {
                capturee = ex;
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });

        fil.SetApartmentState(ApartmentState.STA);
        fil.Start();
        Assert.True(fil.Join(TimeSpan.FromSeconds(60)), "Le thread STA ne s'est pas terminé.");
        if (capturee is not null) throw capturee;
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
