// Tests/OnboardingResumeAndFinishTests.cs — la reprise, « Passer », la fin et le retour
// arrière du raccourci (§17.10 points 9, 10, 12 et 13).
//
// Quatre défauts de la relecture du 14/09/2026, et un seul patron : la décision existait,
// le raccordement manquait.
//
//   G01 — reprendre à l'écran ② ou ③ ne relançait jamais le téléchargement (l'écran ① est
//         le seul à le lancer), et ne réévaluait pas les écrans conditionnels : on
//         rouvrait l'écran ③ alors que le raccourci était toujours confisqué, et l'écran ④
//         alors que le modèle n'était pas là. Reproduction du rapport : reprise à 2 sans
//         modèle, « Continuer » ⇒ attente, 0 tentative, NotStarted — pour toujours.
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
public class OnboardingResumeAndFinishTests : IDisposable
{
    private readonly string _dir;
    private readonly Logger _log = TestLog.Create();

    /// <summary>Ce que le délégué d'enregistrement a reçu — rien ne part vers Windows.</summary>
    private readonly List<(uint Modifiers, uint Hotkey)> _attempts = new();

    /// <summary>Les combinaisons que le faux Windows REFUSE (modificateurs, touche).</summary>
    private readonly HashSet<(uint, uint)> _confiscated = new();

    public OnboardingResumeAndFinishTests()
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
    [InlineData(OnboardingScreen.Welcome, false, false, false)]
    // reprise plus loin, modèle absent, rien de lancé : c'est exactement le trou.
    [InlineData(OnboardingScreen.Mic, false, false, true)]
    [InlineData(OnboardingScreen.Hotkey, false, false, true)]
    [InlineData(OnboardingScreen.Ai, false, false, true)]
    // modèle déjà là : rien à installer.
    [InlineData(OnboardingScreen.Mic, true, false, false)]
    // une tentative court déjà : on n'en lance pas une seconde (§3.4 point 7).
    [InlineData(OnboardingScreen.Mic, false, true, false)]
    public void Une_reprise_rattrape_le_depart_du_telechargement(
        OnboardingScreen screen, bool modelReady, bool alreadyStarted, bool expected)
        => Assert.Equal(expected, OnboardingFlow.PendingDownloadStart(screen, modelReady, alreadyStarted));

    /// <summary>
    /// L'autre moitié de G01 : les écrans conditionnels ne sont jamais persistés (§17.7),
    /// ils se DÉDUISENT. Une reprise doit donc appliquer les mêmes substitutions que
    /// <c>NextStep</c> — sinon on rouvre l'écran ③ sur un raccourci toujours confisqué.
    /// </summary>
    [Fact]
    public void Une_reprise_reevalue_les_ecrans_conditionnels()
    {
        var ordinary = new OnboardingState(ModelReady: true, HotkeyInConflict: false, AiConfigured: false);

        // Sans rien de particulier, la reprise rend l'écran mémorisé.
        Assert.Equal(OnboardingScreen.Hotkey, OnboardingFlow.Resume(2, ordinary));
        Assert.Equal(OnboardingScreen.Dictation, OnboardingFlow.Resume(3, ordinary));

        // Raccourci confisqué : l'écran de conflit prend la place de l'écran ③ (§17.5).
        Assert.Equal(OnboardingScreen.HotkeyConflict,
                     OnboardingFlow.Resume(2, ordinary with { HotkeyInConflict = true }));

        // Modèle absent : l'attente prend la place de l'écran ④ — c'est la reproduction
        // exacte du rapport, « étape persistée 3 → Dictee, même sans modèle ».
        Assert.Equal(OnboardingScreen.Waiting,
                     OnboardingFlow.Resume(3, ordinary with { ModelReady = false }));

        // Et les autres écrans ne bougent pas : la reprise n'invente aucune substitution.
        Assert.Equal(OnboardingScreen.Ai, OnboardingFlow.Resume(4, ordinary with { ModelReady = false }));
        Assert.Equal(OnboardingScreen.Welcome, OnboardingFlow.Resume(0, ordinary with { HotkeyInConflict = true }));
    }

    /// <summary>Le raccordement : <c>App</c> ouvre le parcours par la reprise RÉÉVALUÉE et
    /// rattrape le départ. Une <see cref="Application"/> WPF ne s'instancie pas dans une
    /// suite de tests ; la garde lit donc le point d'appel.</summary>
    [Fact]
    public void Le_demarrage_ouvre_le_parcours_sur_la_reprise_reevaluee_et_rattrape_le_depart()
    {
        var code = File.ReadAllText(Path.Combine(RepoRoot(), "App.xaml.cs"));

        Assert.Contains("OnboardingFlow.Resume(step, onboardingWindow.State)", code, StringComparison.Ordinal);
        Assert.Contains("OnboardingFlow.PendingDownloadStart(", code, StringComparison.Ordinal);

        // Et le rattrapage est joué AVANT que la fenêtre ne prenne la main.
        var catchUp = code.IndexOf("RebuildPrerequisites(onboardingWindow", StringComparison.Ordinal);
        var modal = code.IndexOf("onboardingWindow.ShowDialog()", StringComparison.Ordinal);
        Assert.True(catchUp > 0 && catchUp < modal,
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
        OnAStaThread(() =>
        {
            var settings = new SettingsService(_log, _dir);
            var closes = 0;

            var window = new OnboardingWindow(0) { Finish = new OnboardingFinish(settings, _log) };
            window.Closed += (_, _) => closes++;
            window.ShowScreen(OnboardingScreen.Mic);
            window.Show();

            Assert.False(settings.Current.Onboarding.Completed);

            ((Button)window.FindName("SkipButton")).RaiseEvent(new RoutedEventArgs(Click));

            Assert.True(settings.Current.Onboarding.Completed);
            Assert.Equal(1, closes);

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
        OnAStaThread(() =>
        {
            var storage = new FlakyStorage();
            var settings = new SettingsService(_log, _dir, storage);
            var closes = 0;

            var window = new OnboardingWindow(0) { Finish = new OnboardingFinish(settings, _log) };
            window.Closed += (_, _) => closes++;
            window.ShowScreen(OnboardingScreen.Mic);
            window.Show();

            storage.WriteFailure = new IOException("disque plein");
            ((Button)window.FindName("SkipButton")).RaiseEvent(new RoutedEventArgs(Click));

            Assert.False(settings.Current.Onboarding.Completed);
            Assert.Equal(0, closes);
            Assert.Equal(OnboardingScreen.Ready, window.CurrentScreen);

            window.Close();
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
        var code = File.ReadAllText(Path.Combine(RepoRoot(), "App.xaml.cs"));
        var position = code.IndexOf("download.Cancel();", StringComparison.Ordinal);

        Assert.True(position > 0, "App.xaml.cs n'annule plus jamais la tentative d'installation");
        Assert.Equal(-1, code.IndexOf("download.Cancel();", position + 1, StringComparison.Ordinal));

        var before = code.Substring(Math.Max(0, position - 500), Math.Min(500, position));
        Assert.Contains("!_settings.Current.Onboarding.Completed", before, StringComparison.Ordinal);
    }

    // ═════════════════ §17.10 point 9 — l'écran ⑦ dit l'état réel ════════════════════════

    [Fact]
    public void Le_titre_de_la_fin_suit_ce_qui_a_ete_reellement_enregistre()
    {
        // Avant toute tentative : on ne promet pas, on annonce ce qui est en place.
        Assert.Equal("Parcours_Pret_Avant_Titre", OnboardingFinish.Header(FinishVerdict.Pending, true).Title);

        // Modèle absent (arrivée par « Continuer » depuis la panne réseau, §17.5 point 3).
        Assert.Equal("Parcours_Pret_SansModele_Titre", OnboardingFinish.Header(FinishVerdict.Pending, false).Title);

        // Enregistré : et SEULEMENT là.
        Assert.Equal("Parcours_Pret_Titre", OnboardingFinish.Header(FinishVerdict.Done, true).Title);

        // Refusé : le titre le dit, il ne laisse pas le message le démentir tout seul.
        Assert.Equal("Parcours_Pret_Echec_Titre", OnboardingFinish.Header(FinishVerdict.WriteFailed, true).Title);
        Assert.Equal("Parcours_Pret_Echec_SousTitre", OnboardingFinish.Header(FinishVerdict.WriteFailed, true).Subtitle);

        // « C'est prêt » n'apparaît QUE sur le verdict enregistré — les trois autres états
        // ne doivent jamais pouvoir le rendre (c'est le défaut G09 en une assertion).
        foreach (var verdict in new[] { FinishVerdict.Pending, FinishVerdict.WriteFailed })
        {
            Assert.NotEqual("Parcours_Pret_Titre", OnboardingFinish.Header(verdict, true).Title);
            Assert.NotEqual("Parcours_Pret_Titre", OnboardingFinish.Header(verdict, false).Title);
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
        OnAStaThread(() =>
        {
            var storage = new FlakyStorage();
            var settings = new SettingsService(_log, _dir, storage);

            var window = new OnboardingWindow(0)
            {
                Finish = new OnboardingFinish(settings, _log),
                State = new OnboardingState(ModelReady: true, HotkeyInConflict: false, AiConfigured: false),
            };
            window.ShowScreen(OnboardingScreen.Ready);

            var title = (TextBlock)window.FindName("TitleText");
            Assert.Equal(VoxLocal.Resources.Loc.T("Parcours_Pret_Avant_Titre"), title.Text);

            storage.WriteFailure = new IOException("disque plein");
            ((Button)window.FindName("PrimaryButton")).RaiseEvent(new RoutedEventArgs(Click));

            Assert.False(settings.Current.Onboarding.Completed);
            Assert.Equal(VoxLocal.Resources.Loc.T("Parcours_Pret_Echec_Titre"), title.Text);
            Assert.NotEqual(VoxLocal.Resources.Loc.T("Parcours_Pret_Titre"), title.Text);

            // Le bouton propose de réessayer, et un second essai réussi ferme le parcours.
            var button = (Button)window.FindName("PrimaryButton");
            Assert.Equal(VoxLocal.Resources.Loc.T("Commun_Reessayer"), button.Content);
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
        var storage = new FlakyStorage();
        var settings = NewSettingsService(storage);
        var screen = new OnboardingHotkey(settings, _log, Register);

        storage.WriteFailure = new IOException("disque plein");
        var result = screen.Replace(0x0002, 0x44, "Ctrl + D");   // Ctrl + D

        Assert.True(result.Registered);
        Assert.False(result.Kept);
        Assert.True(result.SystemConsistent);

        // Deux essais : la nouvelle, puis la PRÉCÉDENTE qu'on rétablit.
        Assert.Equal(2, _attempts.Count);
        Assert.Equal((0x0002u, 0x44u), _attempts[0]);
        Assert.Equal((0x0002u, 0xDEu), _attempts[1]);

        // Et la mémoire est revenue à ce que le fichier porte (§9.7).
        Assert.Equal(0xDEu, settings.Current.Hotkey.VirtualKey);
    }

    /// <summary>
    /// Le cas qui a mené là : l'ANCIENNE combinaison était justement confisquée. On ne peut
    /// pas la rétablir — et prétendre que rien n'a bougé serait faux. L'écran doit dire que
    /// la nouvelle marche jusqu'au redémarrage, pas au-delà.
    /// </summary>
    [Fact]
    public void Quand_l_ancienne_combinaison_est_confisquee_l_ecran_dit_le_provisoire()
    {
        var storage = new FlakyStorage();
        var settings = NewSettingsService(storage);
        _confiscated.Add((0x0002u, 0xDEu));   // l'ancienne est prise : c'est pour ça qu'on en change

        var screen = new OnboardingHotkey(settings, _log, Register);

        storage.WriteFailure = new IOException("disque plein");
        var result = screen.Replace(0x0002, 0x44, "Ctrl + D");

        Assert.True(result.Registered);
        Assert.False(result.Kept);
        Assert.False(result.SystemConsistent);
        Assert.Equal(0xDEu, settings.Current.Hotkey.VirtualKey);
    }

    /// <summary>Sur le chemin nominal, rien n'est rejoué : un seul essai part vers
    /// Windows, et l'état est cohérent.</summary>
    [Fact]
    public void Un_remplacant_retenu_ne_rejoue_rien()
    {
        var screen = new OnboardingHotkey(NewSettingsService(), _log, Register);

        var result = screen.Replace(0x0002, 0x44, "Ctrl + D");

        Assert.True(result.Kept);
        Assert.True(result.SystemConsistent);
        Assert.Single(_attempts);
    }

    /// <summary>§18.5, Annexe D 207 : le champ de capture ne contient qu'une combinaison —
    /// sans nom, un lecteur d'écran lisait « Ctrl + ² » sans dire à quoi elle servait.</summary>
    [Fact]
    public void Le_champ_de_capture_porte_un_nom_accessible()
    {
        OnAStaThread(() =>
        {
            var window = new OnboardingWindow(0)
            {
                Hotkey = new OnboardingHotkey(NewSettingsService(), _log, Register, "Déjà prise."),
            };
            window.ShowScreen(OnboardingScreen.HotkeyConflict);

            Assert.Equal(VoxLocal.Resources.Loc.T("Parcours_Touche_Titre"),
                System.Windows.Automation.AutomationProperties.GetName(Probe(window)));
        });
    }

    /// <summary>
    /// Le raccordement : après un remplacement NON retenu, la vue réaffiche le libellé que
    /// le FICHIER porte — le champ de capture ne garde pas la combinaison tentée pendant
    /// que les capuchons décrivent l'ancienne.
    /// </summary>
    [Fact]
    public void Apres_un_remplacement_refuse_la_vue_revient_au_libelle_du_fichier()
    {
        OnAStaThread(() =>
        {
            var storage = new FlakyStorage();
            var settings = NewSettingsService(storage);

            var window = new OnboardingWindow(0)
            {
                Hotkey = new OnboardingHotkey(settings, _log, Register, "Déjà prise."),
            };
            window.ShowScreen(OnboardingScreen.HotkeyConflict);

            // Le champ porte la combinaison TENTÉE, comme après une vraie frappe : c'est
            // exactement l'état que le rapport décrit — « le champ peut montrer la
            // combinaison tentée tandis que les capuchons décrivent l'ancienne ».
            Probe(window).Text = "Ctrl + D";

            storage.WriteFailure = new IOException("disque plein");
            window.OnHotkeyCaptured(0x0002, 0x44, "Ctrl + D");

            // Les capuchons et le champ portent de nouveau « Ctrl + ² » : ce que le fichier dit.
            Assert.Equal("Ctrl + ²", Probe(window).Text);
            Assert.Equal("Ctrl + ²", settings.Current.Hotkey.Display);
        });
    }

    // ────────────────────────────────────────────────────────────────────────── outillage

    private static readonly RoutedEvent Click = System.Windows.Controls.Primitives.ButtonBase.ClickEvent;

    private SettingsService NewSettingsService(IPersistentStore? storage = null)
    {
        var settings = new SettingsService(_log, _dir, storage);
        settings.Current.Hotkey = new HotkeySettings { Modifiers = 0x0002, VirtualKey = 0xDE, Display = "Ctrl + ²" };
        return settings;
    }

    private bool Register(uint modifiers, uint virtualKey, out string? error)
    {
        _attempts.Add((modifiers, virtualKey));

        if (_confiscated.Contains((modifiers, virtualKey)))
        {
            error = "Ce raccourci est déjà utilisé par une autre application.";
            return false;
        }

        error = null;
        return true;
    }

    private static UI.Controls.HotkeyRecorder Probe(OnboardingWindow window)
    {
        var content = (StackPanel)((ContentControl)window.FindName("ScreenSlot")).Content;
        return content.Children.OfType<UI.Controls.HotkeyRecorder>().Single();
    }

    private static void OnAStaThread(Action action)
    {
        Exception? captured = null;
        var thread = new Thread(() =>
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
                captured = ex;
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(60)), "Le thread STA ne s'est pas terminé.");
        if (captured is not null) throw captured;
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
