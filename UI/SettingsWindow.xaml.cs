// UI/SettingsWindow.xaml.cs — fenêtre de paramètres (§9).
// Application immédiate des réglages, persistance atomique via SettingsService.
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
using NAudio.CoreAudioApi;
using VoxLocal.Core;
using VoxLocal.Models;
using VoxLocal.Services;
using VoxLocal.UI.Glass;

namespace VoxLocal.UI;

public partial class SettingsWindow : Window
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "VoxLocal";

    private readonly Logger _log;
    private readonly SettingsService _settings;
    private readonly AudioDeviceManager _devices;
    private readonly AudioCapture _capture;
    private readonly StateMachine _state;
    private readonly TranscriptionSession _session;
    private readonly SpeechEngine _engine;
    private readonly HotkeyManager _hotkeys;
    private readonly HistoryService _history;
    private readonly BadgeWindow _badge;
    private readonly ModelDownloader _downloader;
    private readonly Action _hotkeyChanged;

    private readonly DispatcherTimer _micMeterTimer;
    private readonly DispatcherTimer _micStopTimer;
    private CancellationTokenSource? _downloadCts;
    // true DÈS la construction (initialiseur de champ exécuté avant InitializeComponent) :
    // pendant le parse XAML, poser Minimum sur un Slider coerce sa Value (0 → Minimum) et
    // lève ValueChanged AVANT que _settings ne soit assigné. Le garde-fou doit donc déjà
    // être actif à ce moment-là, sinon NullReferenceException à l'ouverture des réglages.
    private bool _initializing = true;
    private bool _refreshingDevices;

    public SettingsWindow(
        Logger log,
        SettingsService settings,
        AudioDeviceManager devices,
        AudioCapture capture,
        StateMachine state,
        TranscriptionSession session,
        SpeechEngine engine,
        HotkeyManager hotkeys,
        HistoryService history,
        BadgeWindow badge,
        ModelDownloader downloader,
        Action hotkeyChanged)
    {
        InitializeComponent();
        _log = log;
        _settings = settings;
        _devices = devices;
        _capture = capture;
        _state = state;
        _session = session;
        _engine = engine;
        _hotkeys = hotkeys;
        _history = history;
        _badge = badge;
        _downloader = downloader;
        _hotkeyChanged = hotkeyChanged;

        // §5.1.7 : vumètre du test micro — mêmes contraintes que §7.5
        _micMeterTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(1000.0 / 15.0),
        };
        _micMeterTimer.Tick += (_, _) => MicMeter.Level = Math.Min(1.0, _capture.RmsLevel * 3.0);

        _micStopTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _micStopTimer.Tick += (_, _) => StopMicTest();

        Recorder.HotkeyCaptured += OnHotkeyCaptured;
        _devices.DevicesChanged += OnDevicesChanged;
        _state.StateChanged += OnStateChanged;

        LoadValues();
    }

    private void LoadValues()
    {
        _initializing = true;
        try
        {
            var s = _settings.Current;

            Recorder.Text = s.Hotkey.Display;
            StartWithWindowsBox.IsChecked = ReadStartWithWindows();
            SoundFeedbackBox.IsChecked = s.Behavior.SoundFeedback;
            CheckUpdatesBox.IsChecked = s.Behavior.CheckForUpdates;

            RefreshDevices();

            SilenceSlider.Value = s.Audio.SilenceDurationMs;
            AutoStopBox.IsChecked = s.Transcription.AutoStopEnabled;
            AutoStopSlider.Value = s.Transcription.AutoStopSilenceMs;
            PartialSlider.Value = s.Transcription.PartialIntervalMs;
            ThreadsSlider.Value = s.Transcription.FinalThreads;
            ShowPartialBox.IsChecked = s.Transcription.ShowPartialText;
            LowMemoryBox.IsChecked = s.Transcription.LowMemoryMode;

            GlassEffectsCombo.SelectedIndex = GlassEnvironment.ParseMode(s.Appearance.GlassEffects) switch
            {
                GlassMode.Always => 1,
                GlassMode.Never => 2,
                _ => 0,
            };
            UpdateGlassStatus();

            BadgeEnabledBox.IsChecked = s.Badge.Enabled;
            OpacitySlider.Value = Math.Round(s.Badge.Opacity * 100);
            TextSizeCombo.SelectedIndex = s.Badge.TextSize switch
            {
                "Petite" => 0,
                "Grande" => 2,
                _ => 1,
            };

            // §7.9.7 : bulles de notes
            BubbleEnabledBox.IsChecked = s.Bubble.Enabled;
            BubbleCloseAfterUseBox.IsChecked = s.Bubble.CloseAfterUse;
            BubbleMaxBox.Text = s.Bubble.MaxVisible.ToString();

            PreserveClipboardBox.IsChecked = s.Behavior.PreserveClipboard;
            HistoryMaxBox.Text = s.History.MaxEntries.ToString();
            ModelDirBox.Text = SpeechEngine.Validate().ModelDir ?? SpeechEngine.ModelsRoot;

            DefaultModeCombo.SelectedIndex = (int)s.Transcription.DefaultMode;   // Prompt=0, Literal=1
            RemoveHesitationsBox.IsChecked = s.Transcription.RemoveHesitations;
            RefreshVocabularyList();
            RefreshTechTermList();

            UpdateDeviceControlsForState(_state.State);
        }
        finally
        {
            _initializing = false;
        }
    }

    // ─── Raccourci (§6.5) ────────────────────────────────────────────────────

    private void OnHotkeyCaptured(uint modifiers, uint virtualKey, string display)
    {
        // Tester l'enregistrement AVANT de sauvegarder (§6.5). En cas de conflit,
        // TryRegister restaure l'ancien raccourci (§6.4).
        if (_hotkeys.TryRegister(modifiers, virtualKey, out var error))
        {
            var hotkey = _settings.Current.Hotkey;
            hotkey.Modifiers = modifiers;
            hotkey.VirtualKey = virtualKey;
            hotkey.Display = display;
            _settings.Save();
            _hotkeyChanged();
            HotkeyStatus.Text = $"Raccourci enregistré : {display}";
        }
        else
        {
            Recorder.Text = _settings.Current.Hotkey.Display;
            HotkeyStatus.Text = error;
        }
    }

    private void OnSoundFeedbackChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        _settings.Current.Behavior.SoundFeedback = SoundFeedbackBox.IsChecked == true;
        _settings.Save();
    }

    // §12.5 : vérification automatique des mises à jour (désactivable pour préserver
    // la promesse « aucune donnée envoyée »).
    private void OnCheckUpdatesChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        _settings.Current.Behavior.CheckForUpdates = CheckUpdatesBox.IsChecked == true;
        _settings.Save();
    }

    // ─── Démarrage avec Windows (§9.2) ───────────────────────────────────────

    private static bool ReadStartWithWindows()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
        return key?.GetValue(RunValueName) is not null;
    }

    private void OnStartWithWindowsChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        bool enable = StartWithWindowsBox.IsChecked == true;
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath);
            if (enable)
                key.SetValue(RunValueName, $"\"{Environment.ProcessPath}\"");
            else
                key.DeleteValue(RunValueName, throwOnMissingValue: false);
            _settings.Current.Behavior.StartWithWindows = enable;
            _settings.Save();
        }
        catch (Exception ex)
        {
            _log.Error("Écriture de la clé Run impossible", ex);
        }
    }

    // ─── Périphériques (§5.1.2, §5.1.5, §5.1.6) ──────────────────────────────

    private void OnDevicesChanged(object? sender, EventArgs e)
        => Dispatcher.BeginInvoke(new Action(RefreshDevices));

    private void OnStateChanged(object? sender, AppStateChangedEventArgs e)
        => Dispatcher.BeginInvoke(new Action(() =>
        {
            UpdateDeviceControlsForState(e.To);
            if (e.To is AppState.Listening or AppState.Speaking)
                StopMicTest(stopCapture: false);   // la session a repris la capture
        }));

    private void UpdateDeviceControlsForState(AppState state)
    {
        bool idle = state == AppState.Idle;
        DeviceCombo.IsEnabled = idle;
        DeviceCombo.ToolTip = idle ? null : "Terminez la dictée en cours pour changer de micro";
        MicTestButton.IsEnabled = idle;
        RedownloadButton.IsEnabled = idle && _downloadCts is null;
    }

    private void RefreshDevices()
    {
        _refreshingDevices = true;
        try
        {
            var current = _settings.Current.Audio.DeviceId;
            DeviceCombo.Items.Clear();
            DeviceCombo.Items.Add(new ComboBoxItem { Content = "Périphérique par défaut de Windows", Tag = null });
            int selected = 0;
            foreach (var d in _devices.EnumerateCaptureDevices())
            {
                DeviceCombo.Items.Add(new ComboBoxItem
                {
                    Content = d.IsDefault ? $"{d.FriendlyName}  (défaut)" : d.FriendlyName,
                    Tag = d,
                });
                if (current is not null && d.Id == current)
                    selected = DeviceCombo.Items.Count - 1;
            }
            DeviceCombo.SelectedIndex = selected;
        }
        finally
        {
            _refreshingDevices = false;
        }
    }

    private void OnRefreshDevicesClick(object sender, RoutedEventArgs e) => RefreshDevices();

    private void OnDeviceSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing || _refreshingDevices) return;
        // §5.1.6 : à l'état Idle, la sélection est appliquée et persistée immédiatement
        var info = (DeviceCombo.SelectedItem as ComboBoxItem)?.Tag as AudioDeviceInfo;
        var audio = _settings.Current.Audio;
        audio.DeviceId = info?.Id;
        audio.DeviceName = info?.FriendlyName;
        _settings.Save();
        _log.Info(info is null
            ? "Périphérique sélectionné : défaut Windows"
            : $"Périphérique sélectionné : {info.FriendlyName}");
    }

    // ─── Test micro (§5.1.7) ─────────────────────────────────────────────────

    private void OnMicTestClick(object sender, RoutedEventArgs e)
    {
        if (_session.IsActive) return;
        if (_capture.IsCapturing)
        {
            StopMicTest();
            return;
        }

        var info = (DeviceCombo.SelectedItem as ComboBoxItem)?.Tag as AudioDeviceInfo;
        MMDevice? device = info is null ? _devices.GetDefaultCaptureDevice() : _devices.GetDeviceById(info.Id);
        if (device is null)
        {
            MicTestStatus.Text = "Aucun micro détecté.";
            return;
        }

        try
        {
            _capture.Start(device);
            _micMeterTimer.Start();
            _micStopTimer.Start();
            MicTestButton.Content = "Arrêter";
            MicTestStatus.Text = $"Parlez — {device.FriendlyName}";
        }
        catch (Exception ex)
        {
            _log.Error("Échec du test micro", ex);
            MicTestStatus.Text = $"Échec : {ex.Message}";
        }
    }

    private void StopMicTest(bool stopCapture = true)
    {
        _micMeterTimer.Stop();
        _micStopTimer.Stop();
        MicMeter.Level = 0;
        MicTestButton.Content = "Tester (5 s)";
        MicTestStatus.Text = "";
        // Ne jamais couper la capture d'une session en cours (§5.1.7)
        if (stopCapture && !_session.IsActive && _capture.IsCapturing)
            _capture.Stop();
    }

    // ─── Transcription (§9.3) ────────────────────────────────────────────────

    private void OnTranscriptionValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => SaveTranscription();

    private void OnTranscriptionCheckChanged(object sender, RoutedEventArgs e)
        => SaveTranscription();

    private void SaveTranscription()
    {
        if (_initializing) return;
        var s = _settings.Current;
        s.Audio.SilenceDurationMs = (int)SilenceSlider.Value;
        s.Transcription.AutoStopEnabled = AutoStopBox.IsChecked == true;
        s.Transcription.AutoStopSilenceMs = (int)AutoStopSlider.Value;
        // §4.4 : l'arrêt automatique doit rester strictement supérieur à la fin de segment
        if (s.Transcription.AutoStopSilenceMs <= s.Audio.SilenceDurationMs)
        {
            s.Transcription.AutoStopSilenceMs = Math.Min(5000, s.Audio.SilenceDurationMs + 600);
            AutoStopSlider.Value = s.Transcription.AutoStopSilenceMs;
        }
        s.Transcription.PartialIntervalMs = (int)PartialSlider.Value;
        s.Transcription.FinalThreads = (int)ThreadsSlider.Value;
        s.Transcription.ShowPartialText = ShowPartialBox.IsChecked == true;
        s.Transcription.LowMemoryMode = LowMemoryBox.IsChecked == true;
        _settings.Save();
    }

    // ─── Badge (§9.4) ────────────────────────────────────────────────────────

    /// <summary>§7.10.6 : effets de verre — automatique, forcés ou désactivés.</summary>
    private void OnGlassEffectsChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing) return;

        string value = GlassEffectsCombo.SelectedIndex switch
        {
            1 => "Toujours",
            2 => "Jamais",
            _ => "Auto",
        };
        _settings.Current.Appearance.GlassEffects = value;
        _settings.Save();

        GlassEnvironment.SetMode(GlassEnvironment.ParseMode(value));
        UpdateGlassStatus();
        _log.Info($"Apparence : {GlassEnvironment.Describe()}");
    }

    private void UpdateGlassStatus()
    {
        GlassEffectsStatus.Text = GlassEnvironment.HighContrast
            ? "Contraste élevé actif : les surfaces restent opaques (accessibilité)."
            : GlassEnvironment.AllowMaterial
                ? "Verre actif — le badge et les bulles laissent voir le fond, flouté."
                : "Verre inactif — les effets de transparence sont désactivés dans Windows " +
                  "(Paramètres → Personnalisation → Couleurs). Choisissez « Toujours activés » " +
                  "pour les conserver dans VoxLocal uniquement.";
    }

    private void OnBadgeChanged(object sender, RoutedEventArgs e) => SaveBadge();

    private void OnBadgeValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => SaveBadge();

    private void SaveBadge()
    {
        if (_initializing) return;
        var badge = _settings.Current.Badge;
        badge.Enabled = BadgeEnabledBox.IsChecked == true;
        badge.Opacity = OpacitySlider.Value / 100.0;
        badge.TextSize = TextSizeCombo.SelectedIndex switch
        {
            0 => "Petite",
            2 => "Grande",
            _ => "Normal",
        };
        _settings.Save();
        _badge.RefreshAppearance();
    }

    private void OnResetPositionClick(object sender, RoutedEventArgs e) => _badge.ResetPosition();

    // ─── Bulles de notes (§7.9.7) ────────────────────────────────────────────

    private void OnBubbleChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        var bubble = _settings.Current.Bubble;
        bubble.Enabled = BubbleEnabledBox.IsChecked == true;
        bubble.CloseAfterUse = BubbleCloseAfterUseBox.IsChecked == true;
        _settings.Save();
    }

    private void OnBubbleMaxChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        var bubble = _settings.Current.Bubble;
        if (int.TryParse(BubbleMaxBox.Text, out int max))
            bubble.MaxVisible = Math.Clamp(max, 1, 12);   // §7.9.6
        BubbleMaxBox.Text = bubble.MaxVisible.ToString();
        _settings.Save();
    }

    // ─── Post-traitement : mode + hésitations (lot 16, §3/§A3) ───────────────

    private void OnPostProcessChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        var t = _settings.Current.Transcription;
        // DefaultModeCombo : index 0 = Prompt, 1 = Littéral (aligné sur l'enum).
        t.DefaultMode = DefaultModeCombo.SelectedIndex == 1
            ? TranscriptionMode.Literal
            : TranscriptionMode.Prompt;
        t.RemoveHesitations = RemoveHesitationsBox.IsChecked == true;
        _settings.Save();
    }

    // ─── Vocabulaire (§9.6) ──────────────────────────────────────────────────

    private void RefreshVocabularyList()
    {
        VocabList.Items.Clear();
        foreach (var rule in _settings.Current.Vocabulary.Rules)
            VocabList.Items.Add(new ListBoxItem { Content = $"{rule.From}  →  {rule.To}", Tag = rule });
    }

    private void OnVocabAddClick(object sender, RoutedEventArgs e)
    {
        var from = VocabFromBox.Text.Trim();
        var to = VocabToBox.Text.Trim();
        if (from.Length == 0 || to.Length == 0) return;

        var rules = _settings.Current.Vocabulary.Rules;
        // une seule règle par mot source : la nouvelle remplace l'ancienne
        rules.RemoveAll(r => string.Equals(r.From, from, StringComparison.OrdinalIgnoreCase));
        rules.Add(new VocabularyRule { From = from, To = to });
        _settings.Save();
        RefreshVocabularyList();
        VocabFromBox.Clear();
        VocabToBox.Clear();
        VocabFromBox.Focus();
    }

    private void OnVocabRemoveClick(object sender, RoutedEventArgs e)
    {
        if ((VocabList.SelectedItem as ListBoxItem)?.Tag is not VocabularyRule rule) return;
        _settings.Current.Vocabulary.Rules.Remove(rule);
        _settings.Save();
        RefreshVocabularyList();
    }

    // ─── Termes techniques (fuzzy, lot 16 §A2) ───────────────────────────────

    private void RefreshTechTermList()
    {
        TechTermList.Items.Clear();
        foreach (var term in _settings.Current.Vocabulary.TechnicalTerms)
            TechTermList.Items.Add(new ListBoxItem { Content = term, Tag = term });
    }

    private void OnTechTermAddClick(object sender, RoutedEventArgs e)
    {
        var term = TechTermBox.Text.Trim();
        if (term.Length == 0) return;

        var terms = _settings.Current.Vocabulary.TechnicalTerms;
        // un seul exemplaire par terme (insensible à la casse) : le nouveau remplace l'ancien
        terms.RemoveAll(t => string.Equals(t, term, StringComparison.OrdinalIgnoreCase));
        terms.Add(term);
        _settings.Save();
        RefreshTechTermList();
        TechTermBox.Clear();
        TechTermBox.Focus();
    }

    private void OnTechTermRemoveClick(object sender, RoutedEventArgs e)
    {
        if ((TechTermList.SelectedItem as ListBoxItem)?.Tag is not string term) return;
        _settings.Current.Vocabulary.TechnicalTerms.RemoveAll(
            t => string.Equals(t, term, StringComparison.OrdinalIgnoreCase));
        _settings.Save();
        RefreshTechTermList();
    }

    // ─── Avancé (§9.5) ───────────────────────────────────────────────────────

    private void OnAdvancedChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        _settings.Current.Behavior.PreserveClipboard = PreserveClipboardBox.IsChecked == true;
        _settings.Save();
    }

    private void OnHistoryMaxChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        if (int.TryParse(HistoryMaxBox.Text, out int value))
        {
            _settings.Current.History.MaxEntries = Math.Clamp(value, 1, 10_000);
            _settings.Save();
        }
        HistoryMaxBox.Text = _settings.Current.History.MaxEntries.ToString();
    }

    private void OnClearHistoryClick(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show("Effacer tout l'historique des transcriptions ?", "VoxLocal",
                MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            _history.Clear();
    }

    private void OnOpenModelDirClick(object sender, RoutedEventArgs e)
        => TryOpenFolder(ModelDirBox.Text);

    private void OnOpenLogsClick(object sender, RoutedEventArgs e)
        => TryOpenFolder(_log.LogDirectory);

    private void TryOpenFolder(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = false });
        }
        catch (Exception ex)
        {
            _log.Warn($"Ouverture du dossier impossible : {ex.Message}");
        }
    }

    // ─── Retéléchargement du modèle (§3.4, §9.5) ─────────────────────────────

    private async void OnRedownloadClick(object sender, RoutedEventArgs e)
    {
        if (_session.IsActive || _downloadCts is not null) return;
        if (MessageBox.Show(
                "Retélécharger le modèle (~650 Mo) ?\n\nLe moteur sera indisponible pendant l'opération, puis rechargé.",
                "VoxLocal", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        _downloadCts = new CancellationTokenSource();
        RedownloadButton.IsEnabled = false;
        RedownloadCancelButton.IsEnabled = true;
        DownloadProgress.Visibility = Visibility.Visible;
        DownloadProgress.IsIndeterminate = true;

        // Libérer les fichiers du modèle avant de les remplacer
        _state.TryTransition(AppState.Loading, "retéléchargement du modèle (§3.4)");
        _engine.Dispose();

        try
        {
            await _downloader.DownloadAndInstallAsync(
                new Progress<string>(s => DownloadStatus.Text = s),
                new Progress<double>(p =>
                {
                    if (p < 0)
                    {
                        DownloadProgress.IsIndeterminate = true;
                    }
                    else
                    {
                        DownloadProgress.IsIndeterminate = false;
                        DownloadProgress.Value = p;
                    }
                }),
                _downloadCts.Token);
        }
        catch (OperationCanceledException)
        {
            DownloadStatus.Text = "Téléchargement annulé.";
        }
        catch (Exception ex)
        {
            _log.Error("Échec du retéléchargement du modèle", ex);
            DownloadStatus.Text = $"Échec : {ex.Message}";
        }

        // Recharger le moteur dans tous les cas : le modèle en place peut être valide
        DownloadStatus.Text += "  Rechargement du moteur…";
        bool loaded = await Task.Run(() => _engine.Load(_settings.Current));
        _state.TryTransition(loaded ? AppState.Idle : AppState.Error,
            loaded ? "moteur rechargé" : "modèle absent ou invalide");
        DownloadStatus.Text = loaded
            ? "Modèle prêt."
            : _engine.LoadFailureMessage ?? "Modèle indisponible.";

        _downloadCts.Dispose();
        _downloadCts = null;
        RedownloadCancelButton.IsEnabled = false;
        DownloadProgress.Visibility = Visibility.Collapsed;
        UpdateDeviceControlsForState(_state.State);
        ModelDirBox.Text = SpeechEngine.Validate().ModelDir ?? SpeechEngine.ModelsRoot;
    }

    private void OnRedownloadCancelClick(object sender, RoutedEventArgs e)
        => _downloadCts?.Cancel();

    // ─── Fermeture ───────────────────────────────────────────────────────────

    /// <summary>§7.10.7 : backdrop DWM. Acrylic plutôt que Mica : Mica ne floute que
    /// le FOND D'ÉCRAN, si bien qu'au-dessus d'autres fenêtres il ne se voit pas du
    /// tout — un aplat gris. Acrylic floute ce qui est réellement derrière, seul
    /// moyen d'obtenir un matériau visible. Si DWM refuse (Windows 10, RDP,
    /// transparence désactivée), la fenêtre garde son fond opaque : le mode dégradé
    /// doit être beau, pas cassé (règle 11.7).</summary>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ApplyBackdrop();
        GlassEnvironment.Changed += OnAppearanceChanged;
    }

    private void ApplyBackdrop()
    {
        if (WindowBackdrop.TryApply(this, WindowBackdrop.Kind.Transient))
        {
            Root.Background = TryFindResource("Glass.Window.Scrim") as System.Windows.Media.Brush;
            return;
        }
        // Repli — ou retour au repli si la transparence vient d'être coupée alors que
        // le backdrop était actif : sans ça, la fenêtre resterait un trou transparent.
        Background = TryFindResource("Glass.Window.Solid") as System.Windows.Media.Brush;
        Root.Background = null;
    }

    private void OnAppearanceChanged(object? sender, EventArgs e) => ApplyBackdrop();

    protected override void OnClosed(EventArgs e)
    {
        StopMicTest();
        _downloadCts?.Cancel();
        Recorder.HotkeyCaptured -= OnHotkeyCaptured;
        _devices.DevicesChanged -= OnDevicesChanged;
        _state.StateChanged -= OnStateChanged;
        GlassEnvironment.Changed -= OnAppearanceChanged;
        base.OnClosed(e);
    }
}
