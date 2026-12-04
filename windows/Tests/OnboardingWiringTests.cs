// Tests/OnboardingWiringTests.cs — les RACCORDEMENTS du parcours de premier
// lancement (§17.10), et eux seuls.
//
// Raison d'être, et elle est nommée à l'Annexe D 186 : la campagne du plan 31 s'est close
// sur 1 381 tests verts, et la relecture de production du 14/09/2026 a pourtant conclu que
// le parcours n'était pas livrable. Les 1 381 tests étaient vrais — ils éprouvaient les
// CLASSES. Douze mutations sur vingt-cinq ont survécu à la suite complète, toutes du même
// patron : la classe fait ce qu'il faut, personne ne l'appelle. Neutraliser le gestionnaire
// d'appui de la vue laissait 16 tests `OnboardingHotkeyTests` verts ; renvoyer « terminé »
// sans jamais appeler `OnboardingFinish.Terminer` en laissait 12.
//
// Ce fichier pose donc la question qu'aucun test de fonction pure ne pose : QUI appelle, et
// AVEC QUELS ARGUMENTS. Les tests de la vue construisent la vraie fenêtre sur un thread STA
// et déclenchent les vrais gestionnaires (clic du bouton du gabarit, appui de raccourci) ;
// les tests d'`App` passent par les seams injectables, parce qu'une `Application` WPF ne
// s'instancie pas deux fois par AppDomain.
//
// Rien ici n'ouvre de micro, ne charge de moteur, n'enregistre de raccourci global ni ne
// touche au réseau : tout ce qui agit entre par un délégué (doctrine `BuildInvocation`,
// Annexe D 92-93).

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

/// <summary>§17.10 points 1, 3, 7, 11, 12 et 14 — les raccordements, éprouvés sur la vraie
/// vue et sur les seams d'<c>App</c>.</summary>
[Collection("WPF")]
public class OnboardingWiringTests : IDisposable
{
    private readonly string _dir;
    private readonly Logger _log = TestLog.Create();

    public OnboardingWiringTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort */ }
        GC.SuppressFinalize(this);
    }

    // ══════════════════ §17.10 point 1 — la session d'essai n'a PAS de cible ══════════════

    /// <summary>
    /// Le cœur du constat B01. Les trois arguments SONT le contrat du §17.9 point 4 : sans
    /// cible il n'y a rien où injecter, sans repli rien n'est copié, sans sonde
    /// `FocusProbe` (§7.9) n'est pas sur le chemin. Le test regarde ce que la bascule PASSE
    /// au démarrage, pas ce qu'elle prétend faire.
    /// </summary>
    [Fact]
    public void La_dictee_d_essai_demarre_sans_cible_sans_repli_presse_papiers_et_sans_sonde_de_focus()
    {
        TrialArguments? received = null;
        var trial = new OnboardingDictation(
            _log,
            (TrialArguments arguments, out string? error) => { received = arguments; error = null; return true; },
            () => Assert.Fail("aucun arrêt attendu depuis Idle"),
            () => Assert.Fail("aucune annulation attendue depuis Idle"));

        Assert.Null(trial.Toggle(AppState.Idle));

        Assert.NotNull(received);
        Assert.Equal(IntPtr.Zero, received!.Value.Target);
        Assert.False(received.Value.ClipboardFallback);
        Assert.False(received.Value.FocusProbing);

        // Et d'un bloc, pour qu'un argument ajouté demain ne passe pas au travers.
        Assert.Equal(new TrialArguments(IntPtr.Zero, false, false), received.Value);
    }

    [Fact]
    public void Les_arguments_de_l_essai_sont_ceux_du_contrat_et_ne_dependent_de_rien()
        => Assert.Equal(new TrialArguments(IntPtr.Zero, false, false), OnboardingDictation.Arguments());

    [Theory]
    [InlineData(AppState.Idle, TrialGesture.Start)]
    [InlineData(AppState.Listening, TrialGesture.Stop)]
    [InlineData(AppState.Speaking, TrialGesture.Stop)]
    [InlineData(AppState.Loading, TrialGesture.None)]
    [InlineData(AppState.Processing, TrialGesture.None)]
    [InlineData(AppState.Injecting, TrialGesture.None)]
    [InlineData(AppState.Error, TrialGesture.None)]
    public void L_appui_a_l_ecran_quatre_fait_ce_que_l_etat_permet(AppState state, TrialGesture expected)
        => Assert.Equal(expected, OnboardingDictation.Gesture(state));

    /// <summary>Un refus de démarrage se DIT — et il se dit sur l'écran, pas en
    /// notification de la zone de notification, qui passerait derrière la fenêtre.</summary>
    [Fact]
    public void Un_refus_de_demarrage_remonte_son_message_pour_l_ecran()
    {
        var trial = new OnboardingDictation(
            _log,
            (TrialArguments _, out string? error) => { error = "Aucun micro détecté."; return false; },
            () => { },
            () => { });

        Assert.Equal("Aucun micro détecté.", trial.Toggle(AppState.Idle));
    }

    // ══════════ §17.10 point 7 — une session d'essai se termine par son orchestrateur ══════

    [Fact]
    public void Quitter_l_ecran_quatre_annule_la_session_vivante_par_son_orchestrateur()
    {
        var cancellations = 0;
        var stops = 0;
        var trial = new OnboardingDictation(
            _log,
            (TrialArguments _, out string? error) => { error = null; return true; },
            () => stops++,
            () => cancellations++);

        trial.EndIfAlive(sessionActive: true);
        Assert.Equal(1, cancellations);
        Assert.Equal(0, stops);

        trial.EndIfAlive(sessionActive: false);
        Assert.Equal(1, cancellations);
    }

    // ══════════════ §17.10 point 11 — « Continuer » saute l'essai indisponible ════════════

    [Fact]
    public void Continuer_depuis_l_attente_saute_l_essai_quand_le_modele_manque()
    {
        var withoutModel = new OnboardingState(ModelReady: false, HotkeyInConflict: false, AiConfigured: false);
        var withModel = withoutModel with { ModelReady = true };

        Assert.Equal(OnboardingScreen.Ai, OnboardingFlow.NextStep(OnboardingScreen.Waiting, withoutModel));
        Assert.Equal(OnboardingScreen.Dictation, OnboardingFlow.NextStep(OnboardingScreen.Waiting, withModel));
    }

    // ═══════════ §17.10 point 2 — aucune vérification de mise à jour avant la fin ═════════

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, false)]
    public void La_verification_des_mises_a_jour_attend_la_fin_du_parcours(
        bool setting, bool done, bool expected)
    {
        var onboarding = new OnboardingSettings { Completed = done };
        Assert.Equal(expected, OnboardingFlow.UpdateCheckAllowed(setting, onboarding));
    }

    /// <summary>Un nœud absent — donc pas encore lu — ne vaut jamais « parcours
    /// terminé » : dans le doute, on ne contacte personne.</summary>
    [Fact]
    public void Sans_noeud_onboarding_aucune_verification_ne_part()
        => Assert.False(OnboardingFlow.UpdateCheckAllowed(true, null));

    /// <summary>
    /// Le raccordement lui-même : <c>App</c> n'est pas instanciable dans une suite de
    /// tests (une seule <see cref="Application"/> par AppDomain, et son démarrage ouvre le
    /// micro, le moteur et la zone de notification). La garde lit donc le SEUL appel à
    /// <c>CheckForUpdateAsync</c> du produit et exige qu'il soit sous la fonction pure.
    /// Elle rougit sur la mutation exacte du constat B02 — retirer la condition.
    /// </summary>
    [Fact]
    public void L_appel_de_verification_des_mises_a_jour_est_sous_la_fonction_pure()
    {
        var code = File.ReadAllText(Path.Combine(RepoRoot(), "App.xaml.cs"));
        var position = code.IndexOf("CheckForUpdateAsync", StringComparison.Ordinal);
        Assert.True(position > 0, "App.xaml.cs n'appelle plus CheckForUpdateAsync");
        Assert.Equal(-1, code.IndexOf("CheckForUpdateAsync", position + 1, StringComparison.Ordinal));

        // Les 400 caractères qui précèdent l'appel portent la condition qui l'autorise.
        var before = code.Substring(Math.Max(0, position - 400), Math.Min(400, position));
        Assert.Contains("UpdateCheckAllowed", before, StringComparison.Ordinal);
    }

    // ═══════════════ §17.10 point 3 — l'appui appartient au PARCOURS ══════════════════════

    /// <summary>
    /// Le constat G03 : <c>SignalPress</c> existait, mais aucun appel de production ne
    /// lui transmettait <c>HotkeyPressed</c> — l'événement partait droit vers
    /// <c>ToggleDictation</c>. La garde exige que le gestionnaire rende la main au parcours
    /// AVANT d'envisager une dictée ordinaire, et elle rougit sur la mutation M04.
    /// </summary>
    [Fact]
    public void Le_gestionnaire_d_appui_rend_la_main_au_parcours_avant_toute_dictee_ordinaire()
    {
        var code = File.ReadAllText(Path.Combine(RepoRoot(), "App.xaml.cs"));
        var handler = code.IndexOf("_hotkeys.HotkeyPressed +=", StringComparison.Ordinal);
        Assert.True(handler > 0, "le gestionnaire de raccourci global est introuvable");

        var block = code.Substring(handler, Math.Min(900, code.Length - handler));
        var routing = block.IndexOf("_onboarding.SignalPress", StringComparison.Ordinal);
        var toggle = block.IndexOf("ToggleDictation()", StringComparison.Ordinal);

        Assert.True(routing > 0, "les appuis ne sont pas remis au parcours (§17.10 point 3)");
        Assert.True(toggle > 0, "le gestionnaire ne bascule plus la dictée ordinaire");
        Assert.True(routing < toggle,
                    "le parcours doit recevoir l'appui AVANT la dictée ordinaire (§17.10 point 3)");
    }

    // ═════════════════ La VUE : les gestionnaires réels, sur un thread STA ════════════════

    /// <summary>
    /// §17.10 point 3, éprouvé sur la vraie fenêtre : à l'écran ③, l'appui de DICTÉE fait
    /// avancer ; un autre identifiant ne bouge rien. C'est le test qui rougit quand le
    /// gestionnaire de la vue est neutralisé (mutation M04).
    /// </summary>
    [Fact]
    public void A_l_ecran_de_la_touche_l_appui_de_dictee_fait_avancer_et_lui_seul()
    {
        OnAStaThread(() =>
        {
            var window = ReadingsWindow();
            window.Hotkey = new OnboardingHotkey(NewSettingsService(), _log, Accept);
            window.ShowScreen(OnboardingScreen.Hotkey);

            window.SignalPress(HotkeyManager.SelectionRewriteId);
            Assert.Equal(OnboardingScreen.Hotkey, window.CurrentScreen);

            window.SignalPress(HotkeyManager.DictationId);
            Assert.NotEqual(OnboardingScreen.Hotkey, window.CurrentScreen);
        });
    }

    /// <summary>
    /// §17.10 point 1, éprouvé sur la vraie fenêtre : à l'écran ④, l'appui ouvre la
    /// BASCULE D'ESSAI — pas une dictée ordinaire, et pas une navigation. Sans ce
    /// raccordement, le constat B01 revient intact.
    /// </summary>
    [Fact]
    public void A_l_ecran_de_la_premiere_dictee_l_appui_ouvre_la_bascule_d_essai()
    {
        OnAStaThread(() =>
        {
            var toggles = 0;
            var window = ReadingsWindow();
            window.ToggleTrial = () => { toggles++; return null; };
            window.ShowScreen(OnboardingScreen.Dictation);

            window.SignalPress(HotkeyManager.DictationId);
            Assert.Equal(1, toggles);

            // L'écran n'a pas navigué : l'appui DICTE, il ne valide pas.
            Assert.Equal(OnboardingScreen.Dictation, window.CurrentScreen);

            // La retouche et la dictée continue partagent la touche à un modificateur près
            // (§7.13, §7.19.2) : elles ne déclenchent pas l'essai.
            window.SignalPress(HotkeyManager.SelectionRewriteId);
            window.SignalPress(HotkeyManager.ContinuousId);
            Assert.Equal(1, toggles);
        });
    }

    /// <summary>Un appui reçu sur un écran qui n'enseigne rien ne déclenche aucune
    /// dictée : le parcours capte TOUS les appuis (§17.10 point 3), il n'en laisse pas
    /// filtrer un vers le chemin ordinaire.</summary>
    [Fact]
    public void Sur_les_autres_ecrans_l_appui_ne_declenche_aucune_dictee()
    {
        OnAStaThread(() =>
        {
            var toggles = 0;
            var window = ReadingsWindow();
            window.ToggleTrial = () => { toggles++; return null; };

            foreach (var screen in new[] { OnboardingScreen.Welcome, OnboardingScreen.Ai, OnboardingScreen.Gestures })
            {
                window.ShowScreen(screen);
                window.SignalPress(HotkeyManager.DictationId);
                Assert.Equal(screen, window.CurrentScreen);
            }

            Assert.Equal(0, toggles);
        });
    }

    /// <summary>
    /// §17.10 point 7, éprouvé sur la vraie fenêtre : quitter l'écran ④ — par « Continuer »
    /// comme par « Passer » — fait terminer la session par son ORCHESTRATEUR. Le constat
    /// G07 tenait à ce que la vue coupait la capture à la place.
    /// </summary>
    [Fact]
    public void Quitter_l_ecran_de_la_premiere_dictee_fait_terminer_la_session_par_l_orchestrateur()
    {
        OnAStaThread(() =>
        {
            var finishes = 0;
            var window = ReadingsWindow();
            window.EndRunningTrial = () => finishes++;
            window.ShowScreen(OnboardingScreen.Dictation);

            ((Button)window.FindName("PrimaryButton")).RaiseEvent(new RoutedEventArgs(ButtonBase_Click));
            Assert.Equal(1, finishes);

            window.ShowScreen(OnboardingScreen.Dictation);
            ((Button)window.FindName("SkipButton")).RaiseEvent(new RoutedEventArgs(ButtonBase_Click));
            Assert.Equal(2, finishes);
        });
    }

    /// <summary>Fermer la fenêtre au beau milieu d'une phrase la fait terminer de la même
    /// façon : une session suspendue ne survit pas au parcours (§5.6.1).</summary>
    [Fact]
    public void Fermer_le_parcours_pendant_une_dictee_la_fait_terminer_aussi()
    {
        OnAStaThread(() =>
        {
            var finishes = 0;
            var window = ReadingsWindow();
            window.EndRunningTrial = () => finishes++;
            window.ShowScreen(OnboardingScreen.Dictation);
            window.Show();
            window.Close();

            Assert.Equal(1, finishes);
        });
    }

    /// <summary>
    /// §17.4 ④ : l'écoute de la session est POSÉE à l'entrée de l'écran et retirée à la
    /// sortie. La mutation M05 du rapport — retirer là où il faut poser — survivait aux 19
    /// tests d'`OnboardingTrialTests` : ils éprouvaient la classe, jamais la fenêtre.
    /// </summary>
    [Fact]
    public void L_ecoute_de_la_session_est_posee_a_l_entree_de_l_ecran_quatre_et_retiree_a_la_sortie()
    {
        OnAStaThread(() =>
        {
            var source = new DictationSourceDouble();
            var trial = new OnboardingTrial(_log, source);
            var window = ReadingsWindow();
            window.Trial = trial;

            window.ShowScreen(OnboardingScreen.Ai);
            Assert.False(trial.Listening);

            window.ShowScreen(OnboardingScreen.Dictation);
            Assert.True(trial.Listening);

            // Et ce qui arrive PENDANT l'écran arrive bien jusqu'à l'écran.
            source.Publish("bonjour");
            Assert.Equal("bonjour", trial.Text);

            window.ShowScreen(OnboardingScreen.Ai);
            Assert.False(trial.Listening);

            // Une dictée faite après la sortie ne repeint plus rien (§5.6.1).
            source.Publish("après coup");
            Assert.Equal("bonjour", trial.Text);
        });
    }

    // ═════════════ §17.10 point 12 — l'écran ④ distingue quatre états ═════════════════════

    [Theory]
    [InlineData(false, false, "", TrialStep.EngineLoading)]
    [InlineData(true, false, "", TrialStep.ReadyToPress)]
    [InlineData(true, false, "   ", TrialStep.ReadyToPress)]
    [InlineData(true, true, "", TrialStep.Listening)]
    [InlineData(true, false, "bonjour", TrialStep.Result)]
    [InlineData(false, false, "bonjour", TrialStep.Result)]
    public void L_ecran_de_la_premiere_dictee_dit_ou_l_on_en_est(
        bool engineReady, bool sessionActive, string text, TrialStep expected)
        => Assert.Equal(expected, OnboardingTrial.Step(engineReady, sessionActive, text));

    /// <summary>« Écoute en cours… » n'appartient qu'à l'écoute : c'est la phrase que le
    /// constat G11 trouvait affichée avant tout appui et sans moteur.</summary>
    [Fact]
    public void L_indication_d_ecoute_n_appartient_qu_a_l_ecoute()
    {
        Assert.Equal("Parcours_Dictee_Ecoute", OnboardingTrial.HintKey(TrialStep.Listening));
        Assert.Equal("Parcours_Dictee_Appuyer", OnboardingTrial.HintKey(TrialStep.ReadyToPress));
        Assert.Equal("Parcours_Dictee_Chargement", OnboardingTrial.HintKey(TrialStep.EngineLoading));
        Assert.Equal("Parcours_Dictee_Reussi", OnboardingTrial.HintKey(TrialStep.Result));
    }

    /// <summary>Et sur la vraie fenêtre : l'indication suit ce que l'appelant POUSSE, et
    /// pas la seule absence de texte reçu.</summary>
    [Fact]
    public void La_vue_n_annonce_l_ecoute_que_lorsqu_une_session_est_ouverte()
    {
        OnAStaThread(() =>
        {
            var window = ReadingsWindow();
            window.ShowScreen(OnboardingScreen.Dictation);

            var indication = Indication(window);
            Assert.Equal(VoxLocal.Resources.Loc.T("Parcours_Dictee_Chargement"), indication().Text);

            window.SignalEngine(true);
            Assert.Equal(VoxLocal.Resources.Loc.T("Parcours_Dictee_Appuyer"), indication().Text);

            window.SignalSession(true);
            Assert.Equal(VoxLocal.Resources.Loc.T("Parcours_Dictee_Ecoute"), indication().Text);
        });
    }

    // ══════════════════ §17.10 point 14 — une étape hors bornes ramène au début ═══════════

    [Theory]
    [InlineData(-1, OnboardingScreen.Welcome)]
    [InlineData(0, OnboardingScreen.Welcome)]
    [InlineData(3, OnboardingScreen.Dictation)]
    [InlineData(6, OnboardingScreen.Ready)]
    [InlineData(7, OnboardingScreen.Welcome)]
    [InlineData(99, OnboardingScreen.Welcome)]
    [InlineData(int.MaxValue, OnboardingScreen.Welcome)]
    public void Une_etape_hors_bornes_ramene_au_premier_ecran(int step, OnboardingScreen expected)
        => Assert.Equal(expected, OnboardingFlow.Resume(step));

    // ────────────────────────────────────────────────────────────────────────── outillage

    private static readonly RoutedEvent ButtonBase_Click = System.Windows.Controls.Primitives
        .ButtonBase.ClickEvent;

    /// <summary>Une source de dictée qu'on pilote à la main : aucun micro, aucun moteur.</summary>
    private sealed class DictationSourceDouble : IDictationListener
    {
        public event Action<string>? AccumulatedTextChanged;
        public event Action<SessionResult>? SessionEnded;

        public void Publish(string text) => AccumulatedTextChanged?.Invoke(text);

        public void Complete(SessionResult result) => SessionEnded?.Invoke(result);
    }

    private SettingsService NewSettingsService()
    {
        var settings = new SettingsService(_log, _dir);
        settings.Current.Hotkey = new HotkeySettings { Modifiers = 0x0002, VirtualKey = 0xDE, Display = "Ctrl + ²" };
        return settings;
    }

    private static bool Accept(uint modifiers, uint virtualKey, out string? error)
    {
        error = null;
        return true;
    }

    /// <summary>
    /// L'indication de l'écran ④. Depuis la révision du 14/09/2026 (§17.10 point 15), le
    /// texte dicté vit dans un `ScrollViewer` BORNÉ : le premier `TextBlock` direct du
    /// panneau est donc l'indication, et le second l'alerte de démarrage.
    /// </summary>
    private static Func<TextBlock> Indication(OnboardingWindow window)
        => () =>
        {
            var content = (StackPanel)((ContentControl)window.FindName("ScreenSlot")).Content;
            return content.Children.OfType<TextBlock>().First();
        };

    /// <summary>La vraie fenêtre du parcours, construite comme en production — mais sans
    /// aucun collaborateur qui toucherait au micro, au moteur ou au disque : la coquille
    /// tolère leur absence (§17.1), et c'est le RACCORDEMENT qu'on éprouve.</summary>
    private static OnboardingWindow ReadingsWindow() => new(0);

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

                // Le rendu hors écran sans jetons de couleur ne prouverait rien (§7.11) :
                // les `DynamicResource` seraient tous vides. Ici on n'éprouve que des
                // raccordements, mais l'initialisation ne coûte rien et rend la fenêtre
                // représentative.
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
