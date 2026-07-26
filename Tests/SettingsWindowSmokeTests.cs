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
        var log = new Logger();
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

        // Lot 19 : magasin de jetons dans un dossier TEMPORAIRE — écrire dans
        // %APPDATA%\VoxLocal écraserait les vrais jetons de qui lance la suite.
        var mcpDir = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(mcpDir);
        var mcpTokens = new McpCredentialStore(log, mcpDir);
        var actions = new McpActionService(log, settings, credentials, mcpTokens);

        return new SettingsWindow(log, settings, devices, capture, state, session, engine,
            hotkeys, history, badge, new ModelDownloader(log), credentials, ai,
            mcpTokens, actions,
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
            Assert.Equal(settings.Current.SelectionRewrite.MaxCharacters.ToString("N0"), max.Text);

            // Désactivée, la capture de raccourci ne doit pas être manipulable : elle
            // enregistrerait une combinaison qui ne sert à rien.
            if (!settings.Current.SelectionRewrite.Enabled)
                Assert.False(recorder.IsEnabled);

            window.Close();
        });
    }

    /// <summary>§7.14.1, §9.9 (lot 19) : l'onglet Actions se charge, et rien n'y est
    /// armé tant que l'utilisateur n'a pas déclaré de serveur.</summary>
    [Fact]
    public void LOngletActionsSeChargeEtResteInerteSansServeur()
    {
        RunOnStaThread(() =>
        {
            var window = NewWindow(out var settings);
            window.Show();
            window.UpdateLayout();

            var box = (CheckBox)window.FindName("ActionsEnabledBox");
            var editor = (FrameworkElement)window.FindName("ServerEditor");
            var selector = (Panel)window.FindName("ServerSelector");

            Assert.Equal(settings.Current.Actions.Enabled, box.IsChecked == true);
            Assert.Equal(settings.Current.Actions.Servers.Count, selector.Children.Count);

            // Sans serveur sélectionné, l'éditeur (jeton, test de connexion, outils)
            // n'existe pas à l'écran — on ne peut pas tester une connexion inexistante.
            if (settings.Current.Actions.Servers.Count == 0)
            {
                Assert.Equal(Visibility.Collapsed, editor.Visibility);
                Assert.False(settings.Current.Actions.Enabled);   // Sanitize l'impose
            }

            window.Close();
        });
    }
}
