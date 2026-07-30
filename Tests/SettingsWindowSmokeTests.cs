// Test de fumée de la fenêtre de paramètres (§9.7, §9.8, §7.13).
//
// Même raison d'être que NoteBubbleSmokeTests : une clé de style inexistante dans le
// XAML ne se voit NI à la compilation NI au démarrage de l'application — seulement
// quand quelqu'un ouvre les Paramètres. Le lot 18 ajoute des contrôles à l'onglet IA,
// donc un chargement réel de la fenêtre est la seule vérification honnête.
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using VoxLocal.Core;
using VoxLocal.Models;
using VoxLocal.Services;
using VoxLocal.UI;
using VoxLocal.UI.Controls;
using Xunit;

namespace VoxLocal.Tests;

/// <summary>Même collection que les bulles : xUnit paralléliserait les classes, or
/// une seule instance de <see cref="Application"/> peut exister par AppDomain — deux
/// threads STA qui la créent en même temps se marchent dessus.</summary>
[Collection("WPF")]
public class SettingsWindowSmokeTests
{
    private static void RunOnStaThread(Action action)
    {
        Exception? captured = null;
        var thread = new Thread(() =>
        {
            try
            {
                // RefreshModelInfo() reprend la main sur le thread UI par
                // TaskScheduler.FromCurrentSynchronizationContext() : sans contexte de
                // dispatcher installé, il lève. Dans l'application, la boucle de
                // messages WPF le pose elle-même.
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
                // GlassTheme est interne : les jetons de couleur ne sont pas posés ici.
                // Sans conséquence pour ce test — ils sont consommés par DynamicResource,
                // qui tolère l'absence. Ce sont les StaticResource (styles, tailles) qui
                // lèvent à l'ouverture, et ce sont eux qu'on veut prendre en défaut.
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

    /// <summary>Construit la fenêtre avec les vraies dépendances, mais SANS charger le
    /// moteur : rien n'écrit dans settings.json (LoadValues pose _initializing) ni dans
    /// credentials.dat (seule la présence du fichier est lue).</summary>
    private static SettingsWindow NewWindow(out SettingsService settings)
    {
        var log = TestLog.Create();
        settings = new SettingsService(log);
        settings.Load();

        var devices = new AudioDeviceManager(log);
        var capture = new AudioCapture(log);
        var state = new StateMachine(log);
        var engine = new SpeechEngine(log);
        var injector = new TextInjector(log);
        var history = new HistoryService(log, settings);
        var session = new TranscriptionSession(log, state, capture, devices, engine, settings, injector, history);
        var hotkeys = new HotkeyManager(log);
        var badge = new BadgeWindow(log, settings, state, capture, session);
        var credentials = new CredentialStore(log);
        var ai = new AiRewriteService(log, settings, credentials);

        // Lot 19 (décision D1′) : plus aucun secret à isoler — VoxLocal ne détient ni
        // jeton ni URL de service (§10.5). Le service est créé tel quel ; il ne lance
        // rien tant qu'on ne le lui demande pas, et la suite n'atteint ni réseau ni
        // processus externe.
        var actions = new ActionService(log, settings, new ClaudeCodeAgent(log));

        // Lot 22 (§7.16) : le contrôleur ne touche au disque qu'après un anti-rebond, et
        // aucun test ne déplace de cran — rien n'est écrit.
        var power = new AiPowerController(log, settings, ai);

        return new SettingsWindow(log, settings, devices, capture, state, session, engine,
            hotkeys, history, badge, new ModelDownloader(log), credentials, ai,
            actions, power,
            hotkeyChanged: () => { });
    }

    [Fact]
    public void LeXamlDesParametresSeChargeEtSAffiche()
    {
        RunOnStaThread(() =>
        {
            var window = NewWindow(out _);
            window.Show();
            window.UpdateLayout();
            Assert.True(window.ActualHeight > 0, "La fenêtre n'a aucune hauteur mesurée.");
            window.Close();
        });
    }

    /// <summary>§7.13.1 : les contrôles du lot 18 existent, sont dans l'onglet IA, et
    /// reflètent l'état RÉEL des réglages — décochés par défaut.</summary>
    [Fact]
    public void LesControlesDeRetoucheDeSelectionRefletentLesReglages()
    {
        RunOnStaThread(() =>
        {
            var window = NewWindow(out var settings);
            window.Show();
            window.UpdateLayout();

            var box = (CheckBox)window.FindName("SelectionRewriteBox");
            var recorder = (HotkeyRecorder)window.FindName("SelectionRecorder");
            var max = (TextBlock)window.FindName("SelectionMaxText");

            Assert.Equal(settings.Current.SelectionRewrite.Enabled, box.IsChecked == true);
            Assert.Equal(settings.Current.SelectionRewrite.Hotkey.Display, recorder.Text);
            Assert.Equal(settings.Current.SelectionRewrite.MaxCharacters.ToString("N0", System.Globalization.CultureInfo.CurrentCulture), max.Text);

            // Désactivée, la capture de raccourci ne doit pas être manipulable : elle
            // enregistrerait une combinaison qui ne sert à rien.
            if (!settings.Current.SelectionRewrite.Enabled)
                Assert.False(recorder.IsEnabled);

            window.Close();
        });
    }

    /// <summary>§7.15.4 (lot 20) : les contrôles de la correction automatique existent, et
    /// l'interrupteur est GRISÉ tant qu'il ne peut rien produire (Annexe D 81) — sans
    /// retouche IA activée ni clé API, la correction n'a aucun moyen d'aboutir, et la
    /// raison doit être lisible dans sa propre légende, pas ailleurs.</summary>
    [Fact]
    public void LesControlesDeCorrectionAutomatiqueRefletentLesReglages()
    {
        RunOnStaThread(() =>
        {
            var window = NewWindow(out var settings);
            window.Show();
            window.UpdateLayout();

            var box = (CheckBox)window.FindName("AutoCorrectBox");
            var model = (ComboBox)window.FindName("AutoCorrectModelCombo");
            var timeout = (TextBlock)window.FindName("AutoCorrectTimeoutText");
            var hint = (TextBlock)window.FindName("AutoCorrectHint");

            var ai = settings.Current.Ai;
            Assert.Equal(ai.AutoCorrect, box.IsChecked == true);
            Assert.Equal($"{ai.AutoCorrectTimeoutSeconds} s", timeout.Text);

            // Le sélecteur dédié est peuplé du même catalogue et pointe le bon modèle —
            // une clé de style absente ou un Tag oublié se verraient ici et nulle part
            // ailleurs avant l'ouverture réelle des Paramètres.
            Assert.Equal(AiSettings.AvailableModels.Length, model.Items.Count);
            Assert.Equal(ai.AutoCorrectModel,
                ((ComboBoxItem)model.Items[model.SelectedIndex]).Tag);

            // La RÈGLE, pas un résultat figé : cette fenêtre lit le vrai settings.json.
            if (!ai.Enabled) Assert.False(box.IsEnabled);
            Assert.False(string.IsNullOrWhiteSpace(hint.Text));

            window.Close();
        });
    }

    /// <summary>§7.16 (lot 22) : le pas-à-pas de puissance existe, reflète le cran déduit
    /// des réglages, et l'ancienne liste de modèles a DISPARU. Cette dernière assertion
    /// épingle la décision : garder les deux contrôles rendrait possible une paire hors
    /// échelle choisie à la souris, et proposerait deux cases impossibles (Haiku + effort,
    /// 400 systématique — Annexe D 113).</summary>
    [Fact]
    public void LesControlesDePuissanceRefletentLesReglages()
    {
        RunOnStaThread(() =>
        {
            var window = NewWindow(out var settings);
            window.Show();
            window.UpdateLayout();

            var meter = (PowerMeter)window.FindName("AiPowerMeter");
            var valeur = (TextBlock)window.FindName("AiPowerValue");
            var legende = (TextBlock)window.FindName("AiPowerLabel");

            var ai = settings.Current.Ai;
            var niveau = AiPower.LevelOf(ai.Model, ai.Effort);
            Assert.Equal(niveau, meter.Level);
            Assert.Equal($"{niveau}/{AiPower.MaxLevel}", valeur.Text);
            Assert.Contains(AiPower.Rung(niveau).ShortLabel, legende.Text);
            // L'info-bulle nomme la PAIRE réelle, pas le libellé du cran (§7.16.3).
            Assert.Contains(ai.Model, (string)meter.ToolTip);

            Assert.Null(window.FindName("AiModelCombo"));

            window.Close();
        });
    }

    /// <summary>§7.14.1, §9.9 (lot 19) : l'onglet Actions se charge, et rien n'y est armé
    /// tant qu'aucun connecteur n'est sélectionné. La liste des connecteurs vient d'un
    /// processus externe que la suite ne lance pas (elle n'atteint ni réseau ni micro) :
    /// l'onglet doit donc rester cohérent dans son état « rien de détecté ».</summary>
    [Fact]
    public void LOngletActionsSeChargeEtResteInerteSansConnecteur()
    {
        RunOnStaThread(() =>
        {
            var window = NewWindow(out var settings);
            window.Show();
            window.UpdateLayout();

            var box = (CheckBox)window.FindName("ActionsEnabledBox");
            var editor = (FrameworkElement)window.FindName("ServerEditor");
            var selector = (Panel)window.FindName("ServerSelector");
            var hint = (TextBlock)window.FindName("ActionsEnabledHint");

            Assert.Equal(settings.Current.Actions.Enabled, box.IsChecked == true);
            Assert.Empty(selector.Children);
            Assert.Equal(Visibility.Collapsed, editor.Visibility);

            // Annexe D 81 : l'interrupteur est GRISÉ tant qu'il ne peut rien produire, et
            // la raison est lisible sans rien déplier.
            //
            // On vérifie la RÈGLE, pas un résultat figé : cette fenêtre lit le vrai
            // settings.json, donc l'issue dépend de ce que la machine a configuré. Le
            // test affirmait « l'interrupteur est grisé » et ne passait que tant que les
            // actions n'étaient configurées nulle part — il a cassé à la première
            // configuration réelle, sans qu'aucun code de production ne soit en cause.
            bool bulles = settings.Current.Bubble.Enabled;
            bool unDroitAuMoins = settings.Current.Actions.Servers
                .Any(s => s.ReadTools.Count > 0 || s.WriteTools.Count > 0);
            if (!bulles || !unDroitAuMoins)
                Assert.False(box.IsEnabled);   // rien à produire ⇒ rien à armer
            Assert.False(string.IsNullOrWhiteSpace(hint.Text));

            window.Close();
        });
    }
}
