// UI/SettingsWindow.xaml.cs — fenêtre de paramètres (§9).
// Application immédiate des réglages, persistance atomique via SettingsService.
// §9.7 : la fenêtre n'a AUCUN bouton « Enregistrer » — chaque modification est écrite
// aussitôt, et la barre d'état en accuse réception. Tous les chemins de sauvegarde
// passent donc par Save() ci-dessous, jamais par _settings.Save() directement.
using System.Globalization;
using System.IO;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;
using NAudio.CoreAudioApi;
using VoxLocal.Core;
using VoxLocal.Models;
using VoxLocal.Resources;
using VoxLocal.Services;
using VoxLocal.UI.Glass;

namespace VoxLocal.UI;

// CA1001 (audit 29/07, H1 / lot L2) : fenêtre à vie courte. _downloadCts est disposé en
// fin de OnRedownloadClick (chemin linéaire, l.895). Le disposer aussi dans OnClosed
// risquerait un ObjectDisposedException sur le retéléchargement encore en vol (son Token
// est capturé par DownloadAndInstallAsync). Faux positif structurel d'un Window, justifié.
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable",
    Justification = "_downloadCts disposé en fin de OnRedownloadClick ; le disposer dans OnClosed risquerait un ObjectDisposedException sur le retéléchargement en vol. Fenêtre à vie courte.")]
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
    private readonly CredentialStore _credentials;
    private readonly AiRewriteService _ai;
    private readonly ActionService _actions;          // §7.14, lot 19
    private readonly AiPowerController _power;        // §7.16, lot 22
    /// <summary>§7.17 — nullable : les tests de fumée construisent la fenêtre sans stock de
    /// favoris, et la section n'a alors qu'un interrupteur à afficher.</summary>
    private readonly FavoritesService? _favorites;

    /// <summary>§12.5 (AST-13) — nullable : sans service de mise à jour (build de
    /// développement, test de fumée), la ligne d'état reste masquée.</summary>
    private readonly UpdateService? _updates;

    /// <summary>Reste de molette du pas-à-pas de puissance, et horodatage du dernier
    /// événement — un pavé tactile envoie des deltas partiels (§7.16.4).</summary>
    private int _powerWheelRemainder;
    private int _powerWheelTimestamp;
    private readonly Action _hotkeyChanged;

    /// <summary>§9.4 (correction C-1) — relais de l'opacité vers les bulles et le HUD, câblé
    /// par la racine de composition : la fenêtre ne connaît ni l'un ni l'autre.</summary>
    private readonly Action? _appearanceChanged;

    private readonly DispatcherTimer _micMeterTimer;
    private readonly DispatcherTimer _micStopTimer;
    private readonly DispatcherTimer _savedTimer;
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
        CredentialStore credentials,
        AiRewriteService ai,
        ActionService actions,
        AiPowerController power,
        Action hotkeyChanged,
        FavoritesService? favorites = null,
        UpdateService? updates = null,
        Action? appearanceChanged = null)
    {
        InitializeComponent();
        // §9.1 (audit des Paramètres, constat C-8) : 756 de haut, non redimensionnable — sur
        // une zone de travail plus basse, la barre d'état sortirait de l'écran. Les onglets
        // défilent déjà ; posé une fois, la fenêtre est à vie courte.
        MaxHeight = SystemParameters.WorkArea.Height;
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
        _credentials = credentials;
        _ai = ai;
        _actions = actions;
        _power = power;
        _favorites = favorites;
        _updates = updates;
        _hotkeyChanged = hotkeyChanged;
        _appearanceChanged = appearanceChanged;

        // §12.5 point 3 : la vérification tourne en fond ; son issue arrive donc sur un
        // thread de travail. Comme partout ailleurs, l'UI est rejointe par le dispatcher.
        if (_updates is not null) _updates.StatusChanged += OnUpdateStatusChanged;

        // §7.16.7 : la molette d'une bulle ou du badge peut déplacer le cran pendant que
        // cette fenêtre est ouverte. Sans cet abonnement, le pas-à-pas afficherait une
        // valeur périmée — le défaut exact que l'ancienne liste de modèles avait, sans
        // que rien ne le rattrape.
        _power.LevelChanged += OnPowerLevelChanged;
        // L'écriture est différée : l'accusé se joue sur CE signal, jamais en rappelant
        // Save() derrière — ce serait une seconde écriture pour rien.
        _power.Saved += OnPowerSaved;
        _power.SaveFailed += OnPowerSaveFailed;   // §10.1 contrat 4 : l'échec se voit aussi

        // §5.1.7 : vumètre du test micro — mêmes contraintes que §7.5
        _micMeterTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(1000.0 / 15.0),
        };
        _micMeterTimer.Tick += (_, _) => MicMeter.Level = Math.Min(1.0, _capture.RmsLevel * 3.0);

        _micStopTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _micStopTimer.Tick += (_, _) => StopMicTest();

        // §9.7 : l'accusé de réception s'efface tout seul — il informe, il n'encombre pas.
        _savedTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.4) };
        _savedTimer.Tick += (_, _) =>
        {
            _savedTimer.Stop();
            SavedText.BeginAnimation(OpacityProperty,
                new DoubleAnimation(0, TimeSpan.FromMilliseconds(400)));
        };

        Recorder.HotkeyCaptured += OnHotkeyCaptured;
        SelectionRecorder.HotkeyCaptured += OnSelectionHotkeyCaptured;   // §7.13
        _devices.DevicesChanged += OnDevicesChanged;
        _state.StateChanged += OnStateChanged;
        // §7.17 (audit des Paramètres, constat C-7a) : épingler ou retirer depuis une bulle
        // pendant que la fenêtre est ouverte rafraîchit le compte. Désabonné dans OnClosed.
        if (_favorites is not null) _favorites.Changed += OnFavoritesChanged;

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
            RefreshUpdateStatus();                                   // §12.5 (AST-13)

            RefreshDevices();

            SilenceSlider.Value = s.Audio.SilenceDurationMs;
            AutoStopBox.IsChecked = s.Transcription.AutoStopEnabled;
            AutoStopSlider.Value = s.Transcription.AutoStopSilenceMs;
            ContinuousBox.IsChecked = s.Transcription.ContinuousEnabled;   // §7.19
            // §7.19.2 : le libellé nomme le raccourci réellement configuré (Ctrl + é
            // par défaut — pas d'enregistreur §6.5 sur ce raccourci pour l'instant).
            ContinuousBox.Content =
                Loc.F("Param_Transcription_DicteeContinue_Libelle", s.Transcription.ContinuousHotkey.Display);
            PartialSlider.Value = s.Transcription.PartialIntervalMs;
            ThreadsSlider.Value = s.Transcription.FinalThreads;
            ShowPartialBox.IsChecked = s.Transcription.ShowPartialText;
            LowMemoryBox.IsChecked = s.Transcription.LowMemoryMode;

            switch (GlassEnvironment.ParseTheme(s.Appearance.Theme))   // §9.7
            {
                case ThemeMode.Light: ThemeLightButton.IsChecked = true; break;
                case ThemeMode.Dark: ThemeDarkButton.IsChecked = true; break;
                default: ThemeAutoButton.IsChecked = true; break;
            }

            GlassEffectsCombo.SelectedIndex = GlassEnvironment.ParseMode(s.Appearance.GlassEffects) switch
            {
                GlassMode.Always => 1,
                GlassMode.Never => 2,
                _ => 0,
            };
            AuraBox.IsChecked = s.Appearance.Aura;
            UpdateGlassStatus();

            BadgeEnabledBox.IsChecked = s.Badge.Enabled;
            OpacitySlider.Value = Math.Round(Math.Clamp(s.Badge.Opacity, 0.60, 1.00) * 100);
            switch (s.Badge.TextSize)
            {
                case "Petite": TextSmallButton.IsChecked = true; break;
                case "Grande": TextLargeButton.IsChecked = true; break;
                default: TextNormalButton.IsChecked = true; break;
            }

            // §7.9.7 : bulles de notes
            BubbleEnabledBox.IsChecked = s.Bubble.Enabled;
            BubbleCloseAfterUseBox.IsChecked = s.Bubble.CloseAfterUse;
            BubbleMaxText.Text = s.Bubble.MaxVisible.ToString(CultureInfo.CurrentCulture);

            PreserveClipboardBox.IsChecked = s.Behavior.PreserveClipboard;
            HistoryMaxText.Text = s.History.MaxEntries.ToString(CultureInfo.CurrentCulture);

            // §7.17 : palette des favoris
            FavoritesPaletteBox.IsChecked = s.Favorites.PaletteEnabled;
            RefreshFavoritesCount();
            RefreshModelInfo();

            // Lot 16 (§3) : mode de post-traitement
            if (s.Transcription.DefaultMode == TranscriptionMode.Literal)
                ModeLiteralButton.IsChecked = true;
            else
                ModePromptButton.IsChecked = true;
            RemoveHesitationsBox.IsChecked = s.Transcription.RemoveHesitations;
            RefreshVocabularyList();
            RefreshTechTermList();

            // Plan 27 (§7.18, §9.8) : le PRESTATAIRE d'abord — il commande le reste de
            // l'onglet (panneau « compatible », échelle de puissance, clé affichée). Les
            // libellés viennent des prestataires eux-mêmes : la liste et les consentements
            // ne peuvent pas diverger d'un nom (§7.18.8).
            //
            // §7.18.11 : les entrées sont des DONNÉES (`BrandChoice`), peintes par le
            // gabarit `Ai.BrandChoice` — la marque du prestataire à gauche du nom. Un
            // `ComboBoxItem` portant un visuel ne tiendrait pas : un élément n'a qu'un
            // parent, et le même sauterait de la liste ouverte à la zone fermée.
            AiProviderCombo.Items.Clear();
            foreach (var id in AiSettings.AvailableProviders)
                AiProviderCombo.Items.Add(new BrandChoice(id, AiRewriteService.DisplayNameOf(id),
                    ProviderBrand.Of(id, s.Ai.Compat.Preset)));
            AiProviderCombo.SelectedIndex = Math.Max(0,
                Array.IndexOf(AiSettings.AvailableProviders, s.Ai.Provider));

            // §7.18.4.1 : les cinq préréglages, puis « Personnalisé » — le seul sous lequel
            // la base URL est saisissable.
            CompatPresetCombo.Items.Clear();
            foreach (var (id, label, _) in SettingsBounds.CompatPresets)
                CompatPresetCombo.Items.Add(new BrandChoice(id, label,
                    ProviderBrand.Of(OpenAiCompatProvider.ProviderId, id)));
            CompatPresetCombo.Items.Add(new BrandChoice(
                SettingsBounds.CompatPresetCustom,
                SettingsBounds.CompatPresetCustomLabel,
                ProviderBrand.Of(OpenAiCompatProvider.ProviderId, SettingsBounds.CompatPresetCustom)));
            var iPreset = Array.FindIndex(SettingsBounds.CompatPresets,
                p => p.Id == s.Ai.Compat.Preset);
            // Introuvable ⇒ « Personnalisé », la dernière entrée : même repli que Sanitize.
            CompatPresetCombo.SelectedIndex = iPreset >= 0 ? iPreset : CompatPresetCombo.Items.Count - 1;
            CompatBaseUrlBox.Text = s.Ai.Compat.BaseUrl;
            CompatModelBox.Text = s.Ai.Compat.Model;
            CompatFastModelBox.Text = s.Ai.Compat.FastModel;

            // Lot 17 (§9.8) : retouche IA
            AiEnabledBox.IsChecked = s.Ai.Enabled;
            RefreshAiPowerUi();   // §7.16 : le cran remplace l'ancienne liste de modèles
            RewriteTimeoutText.Text = $"{s.Ai.TimeoutSeconds} s";   // §9.8 (constat C-2)
            RefreshAiKeyUi();

            // Lot 20 (§7.15) : correction automatique de chaque dictée
            AutoCorrectBox.IsChecked = s.Ai.AutoCorrect;
            AutoCorrectModelCombo.Items.Clear();
            foreach (var (id, labelKey) in AiSettings.AvailableModels)
                AutoCorrectModelCombo.Items.Add(new ComboBoxItem { Content = Loc.T(labelKey), Tag = id });
            AutoCorrectModelCombo.SelectedIndex = Math.Max(0,
                Array.FindIndex(AiSettings.AvailableModels, m => m.Id == s.Ai.AutoCorrectModel));
            AutoCorrectTimeoutText.Text = $"{s.Ai.AutoCorrectTimeoutSeconds} s";
            RefreshAutoCorrectUi();

            // Lot 18 (§7.13, §9.8) : retouche de la sélection au raccourci
            SelectionRewriteBox.IsChecked = s.SelectionRewrite.Enabled;
            SelectionRecorder.Text = s.SelectionRewrite.Hotkey.Display;
            // Affichage à l'utilisateur : culture COURANTE (le séparateur de milliers
            // « N0 » suit la locale — « 5 000 » en français). CA1305 exige un provider
            // explicite, on rend donc explicite ce que la conversion implicite faisait.
            SelectionMaxText.Text = s.SelectionRewrite.MaxCharacters.ToString("N0", CultureInfo.CurrentCulture);
            AskWhenNoSelectionBox.IsChecked = s.SelectionRewrite.AskWhenNoSelection;
            // Plan 28 (§7.13.9) : la case précède le rafraîchissement, qui relit la carte
            // « image » — sinon elle s'afficherait décochée sur un réglage actif.
            AttachImagesBox.IsChecked = s.Ai.AttachImages;
            RefreshSelectionRewriteUi();

            // Plan 27 : posé APRÈS les trois blocs ci-dessus — il les relit tous pour les
            // accorder au prestataire courant (§7.18.4).
            RefreshProviderUi();

            // Lot 19 (§7.14, §9.9) : actions déléguées à Claude Code. La liste des
            // connecteurs vient d'un PROCESSUS EXTERNE : elle ne peut pas être connue à
            // la construction. L'onglet s'ouvre donc sur l'état « détection en cours »
            // et se remplit dès que `claude mcp list` a répondu — plutôt que de bloquer
            // l'ouverture de la fenêtre une seconde ou deux.
            ActionsEnabledBox.IsChecked = s.Actions.Enabled;
            RefreshActionsUi();
            Dispatcher.BeginInvoke(new Action(async () => await RefreshServersAsync(announce: false)),
                DispatcherPriority.Background);

            UpdateDeviceControlsForState(_state.State);
            RefreshPreview();
        }
        finally
        {
            _initializing = false;
        }
    }

    /// <summary>Écrit les réglages ET le fait savoir (§9.7). Point de passage unique :
    /// une sauvegarde silencieuse laisserait l'utilisateur chercher un bouton qui
    /// n'existe pas.</summary>
    private void Save() => Announce(_settings.Save());

    /// <summary>L'accusé seul, sans écriture. §7.16.7 : le cran de puissance s'écrit par
    /// le contrôleur (il doit pouvoir sauver depuis une bulle ou le badge, où cette
    /// fenêtre n'existe pas) — ici on ne fait que le dire.
    ///
    /// <para>§10.1 contrat 4 (constat AST-10) : ce que dit la barre d'état est DÉDUIT du
    /// résultat de l'écriture, jamais supposé. Un échec nomme sa cause et RESTE affiché —
    /// le minuteur de 2,4 s ne le concerne pas —, et il ne promet rien : le réglage est
    /// bien appliqué en mémoire, il ne survivra simplement pas à la fermeture.</para></summary>
    private void Announce(PersistResult result)
    {
        SavedText.Text = PersistAnnouncement.For(result);
        SavedText.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(160)));
        _savedTimer.Stop();
        if (PersistAnnouncement.FadesAway(result)) _savedTimer.Start();
    }

    /// <summary>L'accusé de succès, pour les chemins qui écrivent AILLEURS et n'ont qu'à
    /// le dire (§7.16.7).</summary>
    private void AnnounceSaved() => Announce(PersistResult.Ok);

    // ─── Raccourci (§6.5) ────────────────────────────────────────────────────

    private void OnHotkeyCaptured(uint modifiers, uint virtualKey, string display)
    {
        // Tester l'enregistrement AVANT de sauvegarder (§6.5). En cas de conflit,
        // TryRegister restaure l'ancien raccourci (§6.4).
        if (_hotkeys.TryRegister(HotkeyManager.DictationId, modifiers, virtualKey, out var error))
        {
            var hotkey = _settings.Current.Hotkey;
            hotkey.Modifiers = modifiers;
            hotkey.VirtualKey = virtualKey;
            hotkey.Display = display;
            Save();
            _hotkeyChanged();
            HotkeyStatus.Text = Loc.F("Param_General_Raccourci_Actif", display);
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
        Save();
    }

    // §12.5 : vérification automatique des mises à jour (désactivable pour préserver
    // la promesse « aucune donnée envoyée »).
    private void OnCheckUpdatesChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        _settings.Current.Behavior.CheckForUpdates = CheckUpdatesBox.IsChecked == true;
        Save();
    }

    /// <summary>§12.5 point 3 (AST-13) : l'état de vérification, consultable ici. Sans
    /// service de mise à jour, la ligne disparaît plutôt que d'affirmer quoi que ce soit.</summary>
    private void RefreshUpdateStatus()
    {
        if (_updates is null)
        {
            UpdateStatusText.Visibility = Visibility.Collapsed;
            return;
        }

        UpdateStatusText.Visibility = Visibility.Visible;
        UpdateStatusText.Text = UpdateStatusPresenter.Describe(_updates.Status, CultureInfo.CurrentCulture);
    }

    private void OnUpdateStatusChanged(UpdateCheckState state) =>
        Dispatcher.BeginInvoke(new Action(RefreshUpdateStatus));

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
            Save();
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
            UpdateStatusBar(e.To);
            if (e.To is AppState.Listening or AppState.Speaking)
                StopMicTest(stopCapture: false);   // la session a repris la capture
        }));

    private void UpdateDeviceControlsForState(AppState state)
    {
        bool idle = state == AppState.Idle;
        DeviceCombo.IsEnabled = idle;
        DeviceCombo.ToolTip = idle ? null : Loc.T("Param_General_Peripherique_Occupe");
        MicTestButton.IsEnabled = idle;
        RedownloadButton.IsEnabled = idle && _downloadCts is null;
    }

    /// <summary>§9.7 : la barre d'état dit ce que fait le moteur ET rappelle que rien
    /// ne quitte la machine — c'est la promesse centrale du produit (§1.1), elle mérite
    /// d'être visible en permanence plutôt qu'écrite une fois dans un « À propos ».</summary>
    private void UpdateStatusBar(AppState state)
    {
        (string token, string text) = state switch
        {
            AppState.Loading => ("Glass.State.Processing", Loc.T("Param_Etat_Chargement")),
            AppState.Listening => ("Glass.State.Listening", Loc.T("Param_Etat_Ecoute")),
            AppState.Speaking => ("Glass.State.Speaking", Loc.T("Param_Etat_Dictee")),
            AppState.Processing => ("Glass.State.Processing", Loc.T("Param_Etat_Decodage")),
            AppState.Injecting => ("Glass.State.Success", Loc.T("Param_Etat_Insertion")),
            AppState.Error => ("Glass.State.Error", _engine.LoadFailureMessage ?? Loc.T("Param_Etat_Erreur")),
            _ => _engine.IsLoaded
                ? ("Glass.State.Success", Loc.T("Param_Etat_ModeleCharge"))
                : ("Glass.State.Idle", Loc.T("Param_Etat_ModeleNonCharge")),
        };
        StatusDot.Fill = TryFindResource(token) as Brush;
        StatusText.Text = text;
    }

    private void RefreshDevices()
    {
        _refreshingDevices = true;
        try
        {
            var current = _settings.Current.Audio.DeviceId;
            DeviceCombo.Items.Clear();
            DeviceCombo.Items.Add(new ComboBoxItem { Content = Loc.T("Param_General_Peripherique_DefautWindows"), Tag = null });
            int selected = 0;
            foreach (var d in _devices.EnumerateCaptureDevices())
            {
                DeviceCombo.Items.Add(new ComboBoxItem
                {
                    Content = d.IsDefault ? Loc.F("Param_General_Peripherique_Suffixe_Defaut", d.FriendlyName) : d.FriendlyName,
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
        Save();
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
            MicTestStatus.Text = Loc.T("Param_TestMicro_AucunMicro");
            return;
        }

        try
        {
            _capture.Start(device);
            _micMeterTimer.Start();
            _micStopTimer.Start();
            MicTestButton.Content = Loc.T("Param_TestMicro_Arreter");
            MicTestStatus.Text = Loc.F("Param_TestMicro_Parlez", device.FriendlyName);
        }
        catch (Exception ex)
        {
            _log.Error("Échec du test micro", ex);
            // §13 (audit 29/07, S3) : libellé fixe à l'écran, détail au journal (filtré S2).
            MicTestStatus.Text = Loc.T("Param_TestMicro_Echec");
        }
    }

    private void StopMicTest(bool stopCapture = true)
    {
        _micMeterTimer.Stop();
        _micStopTimer.Stop();
        MicMeter.Level = 0;
        MicTestButton.Content = Loc.T("Param_General_TestMicro_Bouton");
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
            s.Transcription.AutoStopSilenceMs = SettingsBounds.AutoStopFloor(s.Audio.SilenceDurationMs);
            AutoStopSlider.Value = s.Transcription.AutoStopSilenceMs;
        }
        s.Transcription.ContinuousEnabled = ContinuousBox.IsChecked == true;   // §7.19
        s.Transcription.PartialIntervalMs = (int)PartialSlider.Value;
        s.Transcription.FinalThreads = (int)ThreadsSlider.Value;
        s.Transcription.ShowPartialText = ShowPartialBox.IsChecked == true;
        s.Transcription.LowMemoryMode = LowMemoryBox.IsChecked == true;
        Save();
    }

    // ─── Apparence (§9.4, §9.7) ──────────────────────────────────────────────

    /// <summary>§9.7 : thème des fenêtres classiques. Windows ne sait pas le régler par
    /// application ; le badge et les bulles gardent leur matériau clair (§7.10.11).</summary>
    private void OnThemeChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;

        string value = ThemeLightButton.IsChecked == true ? "Clair"
            : ThemeDarkButton.IsChecked == true ? "Sombre"
            : "Auto";
        _settings.Current.Appearance.Theme = value;
        Save();

        GlassEnvironment.SetTheme(GlassEnvironment.ParseTheme(value));
        _log.Info($"Apparence : {GlassEnvironment.Describe()}");
    }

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
        Save();

        GlassEnvironment.SetMode(GlassEnvironment.ParseMode(value));
        UpdateGlassStatus();
        RefreshPreview();
        _log.Info($"Apparence : {GlassEnvironment.Describe()}");
    }

    /// <summary>§7.11 : aura d'énergie — indépendante du verre.</summary>
    private void OnAuraChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;

        bool enabled = AuraBox.IsChecked == true;
        _settings.Current.Appearance.Aura = enabled;
        Save();

        GlassEnvironment.SetAura(enabled);
        UpdateGlassStatus();
        RefreshPreview();
        _log.Info($"Apparence : {GlassEnvironment.Describe()}");
    }

    private void UpdateGlassStatus()
    {
        GlassEffectsStatus.Text = GlassEnvironment.HighContrast
            ? Loc.T("Param_Apparence_Verre_ContrasteEleve")
            : GlassEnvironment.AllowMaterial
                ? Loc.T("Param_Apparence_Verre_Actif")
                : Loc.T("Param_Apparence_Verre_Inactif");
    }

    private void OnBadgeChanged(object sender, RoutedEventArgs e) => SaveBadge();

    private void OnBadgeValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => SaveBadge();

    private void SaveBadge()
    {
        if (_initializing) return;
        var badge = _settings.Current.Badge;
        badge.Enabled = BadgeEnabledBox.IsChecked == true;
        badge.Opacity = OpacitySlider.Value / 100.0;
        badge.TextSize = TextSmallButton.IsChecked == true ? "Petite"
            : TextLargeButton.IsChecked == true ? "Grande"
            : "Normal";
        Save();
        _badge.RefreshAppearance();
        _appearanceChanged?.Invoke();   // §9.4 (correction C-1) : bulles et HUD, à chaud
        RefreshPreview();
    }

    /// <summary>§9.7 (constat C-3) : la remise à zéro s'écrit depuis le badge, mais elle est
    /// déclenchée ICI — son résultat s'annonce donc comme toute écriture de la fenêtre, au
    /// lieu d'un clic muet.</summary>
    internal void OnResetPositionClick(object sender, RoutedEventArgs e) => Announce(_badge.ResetPosition());

    // ─── Aperçu du badge (§9.7) ──────────────────────────────────────────────
    // Le seul matériau de la fenêtre, et il ne coûte rien au repos : l'horloge de
    // l'AuraLayer s'arrête d'elle-même dès que l'énergie retombe (§7.11.4). On la
    // coupe donc simplement en quittant l'onglet.

    private void RefreshPreview()
    {
        var badge = _settings.Current.Badge;
        PreviewGlass.MaterialOpacity = Math.Clamp(badge.Opacity, 0.60, 1.00);
        PreviewText.FontSize = SettingsBounds.BadgeFontSize(badge.TextSize);

        var palette = GlassTheme.AuraListening;
        PreviewAura.SetPalette(palette.Colors);
        PreviewAura.Speed = palette.Speed;
        PreviewGlass.SetAura(palette.Primary, palette.Secondary,
            IsPreviewVisible ? palette.Energy : 0, palette.Speed);
        PreviewAura.Glow(IsPreviewVisible ? palette.Energy : 0);
    }

    /// <summary>L'aperçu ne vit que pendant que l'onglet Apparence est affiché. Référence
    /// nommée, pas un index en dur : insérer un onglet avant Apparence ne le casse plus.</summary>
    internal bool IsPreviewVisible =>
        AuraBox.IsChecked == true && AppearanceTab.IsSelected && IsVisible;

    private void OnTabChanged(object sender, SelectionChangedEventArgs e)
    {
        // Le TabControl relaie les SelectionChanged de ses descendants (les ComboBox
        // de la page) : ne réagir qu'aux siens.
        if (!ReferenceEquals(e.OriginalSource, Tabs)) return;
        if (_initializing) return;
        RefreshPreview();
    }

    // ─── Bulles de notes (§7.9.7) ────────────────────────────────────────────

    private void OnBubbleChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        var bubble = _settings.Current.Bubble;
        bubble.Enabled = BubbleEnabledBox.IsChecked == true;
        bubble.CloseAfterUse = BubbleCloseAfterUseBox.IsChecked == true;
        Save();
    }

    /// <summary>Pas-à-pas (§9.7) : borné à la source, donc plus rien à valider ni à
    /// corriger après coup — l'ancien champ de saisie acceptait « 0 » puis le
    /// remplaçait sous les doigts de l'utilisateur. No-op en butée (constat C-7c,
    /// Annexe D 82) : une valeur inchangée n'écrit rien et n'affiche aucun accusé.</summary>
    internal void OnBubbleMaxStep(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        var bubble = _settings.Current.Bubble;
        var next = SettingsBounds.ClampMaxVisible(bubble.MaxVisible + StepOf(sender));   // §7.9.6
        if (next == bubble.MaxVisible) return;   // butée : rien à dire
        bubble.MaxVisible = next;
        BubbleMaxText.Text = next.ToString(CultureInfo.CurrentCulture);
        Save();
    }

    private static int StepOf(object sender)
        => sender is FrameworkElement { Tag: string tag } && int.TryParse(tag, out int step) ? step : 0;

    // ─── Post-traitement : mode + hésitations (lot 16, §3/§A3) ───────────────

    private void OnPostProcessChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        var t = _settings.Current.Transcription;
        t.DefaultMode = ModeLiteralButton.IsChecked == true
            ? TranscriptionMode.Literal
            : TranscriptionMode.Prompt;
        t.RemoveHesitations = RemoveHesitationsBox.IsChecked == true;
        Save();
    }

    // ─── Vocabulaire (§9.6) ──────────────────────────────────────────────────

    private void RefreshVocabularyList()
    {
        var rules = _settings.Current.Vocabulary.Rules;
        // VocabularyRule n'est pas observable : on réaffecte la source, la liste est
        // courte et l'opération n'a lieu qu'à l'ajout ou au retrait.
        VocabItems.ItemsSource = null;
        VocabItems.ItemsSource = new List<VocabularyRule>(rules);
        VocabEmpty.Visibility = rules.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnVocabKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        OnVocabAddClick(sender, e);
    }

    private void OnVocabAddClick(object sender, RoutedEventArgs e)
    {
        var from = VocabFromBox.Text.Trim();
        var to = VocabToBox.Text.Trim();
        if (from.Length == 0 || to.Length == 0)
        {
            (from.Length == 0 ? VocabFromBox : VocabToBox).Focus();
            return;
        }

        var rules = _settings.Current.Vocabulary.Rules;
        // une seule règle par mot source : la nouvelle remplace l'ancienne
        rules.RemoveAll(r => string.Equals(r.From, from, StringComparison.OrdinalIgnoreCase));
        rules.Add(new VocabularyRule { From = from, To = to });
        Save();
        RefreshVocabularyList();
        VocabFromBox.Clear();
        VocabToBox.Clear();
        VocabFromBox.Focus();
    }

    private void OnVocabRemoveClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not VocabularyRule rule) return;
        _settings.Current.Vocabulary.Rules.Remove(rule);
        Save();
        RefreshVocabularyList();
    }

    // ─── Termes techniques (fuzzy, lot 16 §A2) ───────────────────────────────

    private void RefreshTechTermList()
    {
        var terms = _settings.Current.Vocabulary.TechnicalTerms;
        TechTermItems.ItemsSource = null;
        TechTermItems.ItemsSource = new List<string>(terms);
        TechTermEmpty.Visibility = terms.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Une zone défilante imbriquée AVALE la molette : arrivée en butée, WPF
    /// ne repasse pas l'événement au parent et la page semble bloquée. Correctif
    /// classique — on relaie soi-même une fois la butée atteinte.</summary>
    private void OnInnerScroll(object sender, MouseWheelEventArgs e)
    {
        if (sender is not ScrollViewer inner) return;
        bool atTop = e.Delta > 0 && inner.VerticalOffset <= 0;
        bool atBottom = e.Delta < 0 && inner.VerticalOffset >= inner.ScrollableHeight;
        if (!atTop && !atBottom) return;

        e.Handled = true;
        if (VisualTreeHelper.GetParent(inner) is UIElement parent)
            parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
            {
                RoutedEvent = MouseWheelEvent,
                Source = inner,
            });
    }

    private void OnTechTermKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        OnTechTermAddClick(sender, e);
    }

    private void OnTechTermAddClick(object sender, RoutedEventArgs e)
    {
        var term = TechTermBox.Text.Trim();
        if (term.Length == 0)
        {
            TechTermBox.Focus();
            return;
        }

        var terms = _settings.Current.Vocabulary.TechnicalTerms;
        // un seul exemplaire par terme (insensible à la casse) : le nouveau remplace l'ancien
        terms.RemoveAll(t => string.Equals(t, term, StringComparison.OrdinalIgnoreCase));
        terms.Add(term);
        Save();
        RefreshTechTermList();
        TechTermBox.Clear();
        TechTermBox.Focus();
    }

    private void OnTechTermRemoveClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not string term) return;
        _settings.Current.Vocabulary.TechnicalTerms.RemoveAll(
            t => string.Equals(t, term, StringComparison.OrdinalIgnoreCase));
        Save();
        RefreshTechTermList();
    }

    // ─── Avancé (§9.5) ───────────────────────────────────────────────────────

    private void OnAdvancedChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        _settings.Current.Behavior.PreserveClipboard = PreserveClipboardBox.IsChecked == true;
        Save();
    }

    /// <summary>§7.17.5 : l'interrupteur du geste. Rien d'autre à faire que sauver — le
    /// hook relit le réglage à chaque frappe, décocher le coupe donc immédiatement, sans
    /// désinstallation ni redémarrage.</summary>
    private void OnFavoritesPaletteChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        _settings.Current.Favorites.PaletteEnabled = FavoritesPaletteBox.IsChecked == true;
        Save();
    }

    private void OnFavoritesChanged() => Dispatcher.BeginInvoke(new Action(RefreshFavoritesCount));

    private void RefreshFavoritesCount()
    {
        int count = _favorites?.Count ?? 0;
        FavoritesCountText.Text = count switch
        {
            0 => Loc.T("Param_Epingles_Aucun"),
            1 => Loc.T("Param_Epingles_Un"),
            _ => Loc.F("Param_Epingles_Plusieurs", count),
        };
    }

    /// <summary>Pas-à-pas (§9.7), no-op en butée (constat C-7c, Annexe D 82).</summary>
    internal void OnHistoryMaxStep(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        var history = _settings.Current.History;
        var next = Math.Clamp(history.MaxEntries + StepOf(sender), 25, 1000);
        if (next == history.MaxEntries) return;   // butée : rien à dire
        history.MaxEntries = next;
        HistoryMaxText.Text = next.ToString(CultureInfo.CurrentCulture);
        Save();
    }

    private void OnClearHistoryClick(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(Loc.T("Param_Historique_Effacer_Question"), Loc.T("Parcours_Bandeau_Produit"),
                MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            _history.Clear();
    }

    private void OnOpenModelDirClick(object sender, RoutedEventArgs e)
        => TryOpenFolder(ModelDirText.Text);

    private void OnOpenLogsClick(object sender, RoutedEventArgs e)
        => TryOpenFolder(_log.LogDirectory);

    /// <summary>Chemin du modèle + poids et date d'installation (§9.5). Le calcul de
    /// taille parcourt le dossier : il part sur un thread de travail, la fenêtre ne
    /// doit jamais attendre un disque.</summary>
    private void RefreshModelInfo()
    {
        string dir = SpeechEngine.Validate().ModelDir ?? SpeechEngine.ModelsRoot;
        ModelDirText.Text = dir;
        ModelDirText.ToolTip = dir;
        ModelInfoText.Text = "Parakeet TDT 0.6B v3 int8 · sherpa-onnx";

        Task.Run(() =>
        {
            try
            {
                var info = new DirectoryInfo(dir);
                if (!info.Exists)
                    return Loc.T("Param_Modele_Absent");
                long bytes = info.EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);
                return Loc.F("Param_Modele_Details", bytes / 1024 / 1024,
                    info.CreationTime.ToString("d MMMM yyyy", CultureInfo.CurrentCulture));
            }
            catch (Exception ex)
            {
                _log.Warn("Lecture du dossier du modèle impossible", ex);
                return "Parakeet TDT 0.6B v3 int8 · sherpa-onnx";
            }
        }).ContinueWith(t => ModelInfoText.Text = t.Result,
            CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion,
            TaskScheduler.FromCurrentSynchronizationContext());
    }

    private void TryOpenFolder(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = false });
        }
        catch (Exception ex)
        {
            _log.Warn("Ouverture du dossier impossible", ex);
        }
    }

    // ─── Retéléchargement du modèle (§3.4, §9.5) ─────────────────────────────

    private async void OnRedownloadClick(object sender, RoutedEventArgs e)
    {
        if (_session.IsActive || _downloadCts is not null) return;
        if (MessageBox.Show(
                Loc.T("Param_Modele_Retelecharger_Question"),
                Loc.T("Parcours_Bandeau_Produit"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        // §3.4, C2 (audit 29/07/2026) : le MessageBox pompe la boucle de messages — une
        // dictée lancée pendant la boîte a pu démarrer une session sur le même fil (le
        // HWND message-only de HotkeyManager y vit). On re-vérifie IsActive APRÈS la
        // boîte, et on n'entame le démontage QUE si la transition vers Loading est
        // acceptée (§4.3 : Loading n'est atteignable que depuis Idle, donc une session en
        // cours la refuse ; son retour était autrefois ignoré et le moteur disposé quand
        // même). Même garde « vérifié avant tout » que le §7.13.4.
        if (!ShouldProceedRedownload(
                _session.IsActive,
                _state.TryTransition(AppState.Loading, "retéléchargement du modèle (§3.4)")))
            return;

        _downloadCts = new CancellationTokenSource();
        RedownloadButton.IsEnabled = false;
        RedownloadCancelButton.IsEnabled = true;
        DownloadProgress.Visibility = Visibility.Visible;
        DownloadProgress.IsIndeterminate = true;

        // Libérer les fichiers du modèle avant de les remplacer (moteur déjà en Loading)
        _engine.Dispose();

        try
        {
            var result = await _downloader.DownloadAndInstallAsync(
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

            // §3.4 (audit Astra, AST-09a) : la cause vient du téléchargeur, avec son
            // libellé — annulation, délai dépassé, disque plein, archive invalide.
            // §13 (audit 29/07, S3) : libellé fixe à l'écran, détail au journal (filtré S2).
            DownloadStatus.Text = result.Message;
        }
        catch (Exception ex)
        {
            _log.Error("Échec inattendu du retéléchargement du modèle", ex);
            DownloadStatus.Text = ModelDownloader.Describe(ModelInstallIssue.Unknown);
        }

        try
        {
            // Recharger le moteur dans tous les cas : le modèle en place peut être valide
            DownloadStatus.Text += Loc.T("Param_Modele_RechargementMoteur");
            bool loaded = await Task.Run(() => _engine.Load(_settings.Current));
            _state.TryTransition(loaded ? AppState.Idle : AppState.Error,
                loaded ? "moteur rechargé" : "modèle absent ou invalide");
            DownloadStatus.Text = loaded
                ? Loc.T("Param_Modele_Pret")
                : _engine.LoadFailureMessage ?? Loc.T("Param_Modele_Indisponible");
        }
        finally
        {
            // Audit 29/07 (fuite relevée hors périmètre du lot L2a) : la libération
            // était linéaire, donc perdue si le rechargement ci-dessus jetait ou si la
            // fenêtre se fermait pendant son `await`. Le disposer dans `OnClosed`
            // resterait exclu : il frapperait un jeton encore capturé par un
            // téléchargement en vol.
            _downloadCts.Dispose();
            _downloadCts = null;
        }
        RedownloadCancelButton.IsEnabled = false;
        DownloadProgress.Visibility = Visibility.Collapsed;
        UpdateDeviceControlsForState(_state.State);
        RefreshModelInfo();
    }

    /// <summary>§3.4, C2 (audit 29/07/2026) : décide si le retéléchargement peut disposer
    /// le moteur, une fois la confirmation obtenue. On ne démonte QUE si aucune dictée n'a
    /// démarré pendant le <see cref="MessageBox"/> — qui pompe la boucle de messages — ET
    /// si la transition vers <see cref="AppState.Loading"/> a été acceptée (§4.3 : Loading
    /// n'est atteignable que depuis Idle, donc une session en cours la refuse). Fonction
    /// pure : la décision qui garde un démontage irréversible se teste (§7.13.4).</summary>
    internal static bool ShouldProceedRedownload(bool sessionActiveAfterConfirm, bool transitionedToLoading)
        => !sessionActiveAfterConfirm && transitionedToLoading;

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
        UpdateStatusBar(_state.State);
        RefreshPreview();
    }

    private void ApplyBackdrop()
    {
        if (WindowBackdrop.TryApply(this, WindowBackdrop.Kind.Transient))
        {
            Root.Background = TryFindResource("Glass.Window.Scrim") as Brush;
            return;
        }
        // Repli — ou retour au repli si la transparence vient d'être coupée alors que
        // le backdrop était actif : sans ça, la fenêtre resterait un trou transparent.
        Background = TryFindResource("Glass.Window.Solid") as Brush;
        Root.Background = null;
    }

    private void OnAppearanceChanged(object? sender, EventArgs e)
    {
        ApplyBackdrop();
        UpdateGlassStatus();
        RefreshPreview();
    }

    protected override void OnClosed(EventArgs e)
    {
        StopMicTest();
        _savedTimer.Stop();
        // L'aperçu tourne à 20 Hz tant qu'il a de l'énergie : le couper explicitement,
        // la fenêtre n'est plus là pour le faire (§7.11.4).
        PreviewAura.Glow(0, 0);
        PreviewGlass.FadeAura(0);
        _downloadCts?.Cancel();
        Recorder.HotkeyCaptured -= OnHotkeyCaptured;
        SelectionRecorder.HotkeyCaptured -= OnSelectionHotkeyCaptured;
        _devices.DevicesChanged -= OnDevicesChanged;
        _state.StateChanged -= OnStateChanged;
        if (_favorites is not null) _favorites.Changed -= OnFavoritesChanged;   // §7.17 : le service survit à la fenêtre
        _power.LevelChanged -= OnPowerLevelChanged;   // §7.16 : le contrôleur survit à la fenêtre
        _power.Saved -= OnPowerSaved;
        _power.SaveFailed -= OnPowerSaveFailed;
        if (_updates is not null) _updates.StatusChanged -= OnUpdateStatusChanged;  // §12.5
        GlassEnvironment.Changed -= OnAppearanceChanged;
        base.OnClosed(e);
    }
}
