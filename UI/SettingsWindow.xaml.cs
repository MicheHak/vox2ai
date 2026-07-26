// UI/SettingsWindow.xaml.cs — fenêtre de paramètres (§9).
// Application immédiate des réglages, persistance atomique via SettingsService.
// §9.7 : la fenêtre n'a AUCUN bouton « Enregistrer » — chaque modification est écrite
// aussitôt, et la barre d'état en accuse réception. Tous les chemins de sauvegarde
// passent donc par Save() ci-dessous, jamais par _settings.Save() directement.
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
    private readonly CredentialStore _credentials;
    private readonly AiRewriteService _ai;
    private readonly McpCredentialStore _mcpTokens;   // §10.5, lot 19
    private readonly McpActionService _actions;       // §7.14, lot 19
    private readonly Action _hotkeyChanged;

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
        McpCredentialStore mcpTokens,
        McpActionService actions,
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
        _credentials = credentials;
        _ai = ai;
        _mcpTokens = mcpTokens;
        _actions = actions;
        _hotkeyChanged = hotkeyChanged;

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
            BubbleMaxText.Text = s.Bubble.MaxVisible.ToString();

            PreserveClipboardBox.IsChecked = s.Behavior.PreserveClipboard;
            HistoryMaxText.Text = s.History.MaxEntries.ToString();
            RefreshModelInfo();

            // Lot 16 (§3) : mode de post-traitement
            if (s.Transcription.DefaultMode == TranscriptionMode.Literal)
                ModeLiteralButton.IsChecked = true;
            else
                ModePromptButton.IsChecked = true;
            RemoveHesitationsBox.IsChecked = s.Transcription.RemoveHesitations;
            RefreshVocabularyList();
            RefreshTechTermList();

            // Lot 17 (§9.8) : retouche IA
            AiEnabledBox.IsChecked = s.Ai.Enabled;
            AiModelCombo.Items.Clear();
            foreach (var (id, label) in AiSettings.AvailableModels)
                AiModelCombo.Items.Add(new ComboBoxItem { Content = label, Tag = id });
            AiModelCombo.SelectedIndex = Math.Max(0,
                Array.FindIndex(AiSettings.AvailableModels, m => m.Id == s.Ai.Model));
            RefreshAiKeyUi();

            // Lot 18 (§7.13, §9.8) : retouche de la sélection au raccourci
            SelectionRewriteBox.IsChecked = s.SelectionRewrite.Enabled;
            SelectionRecorder.Text = s.SelectionRewrite.Hotkey.Display;
            SelectionMaxText.Text = s.SelectionRewrite.MaxCharacters.ToString("N0");
            RefreshSelectionRewriteUi();

            // Lot 19 (§7.14, §9.9) : actions MCP
            ActionsEnabledBox.IsChecked = s.Actions.Enabled;
            _selectedServer = s.Actions.Servers.Count > 0 ? 0 : -1;
            RefreshActionsUi();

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
    private void Save()
    {
        _settings.Save();
        SavedText.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(160)));
        _savedTimer.Stop();
        _savedTimer.Start();
    }

    // ─── Retouche IA (§9.8, lot 17) ──────────────────────────────────────────

    /// <summary>Vrai quand l'utilisateur est en train de saisir une nouvelle clé.
    /// Hors de ce mode, le champ montre un masque en lecture seule : on ne réaffiche
    /// jamais une clé enregistrée en clair (§10.4).</summary>
    private bool _aiKeyEditing;

    private void RefreshAiKeyUi()
    {
        bool hasKey = _credentials.HasKey;

        if (hasKey && !_aiKeyEditing)
        {
            var key = _credentials.Load();
            AiKeyBox.IsReadOnly = true;
            AiKeyBox.Text = key is null ? "" : CredentialStore.Mask(key);
            AiKeyActionButton.Content = "Modifier";
            AiClearKeyButton.IsEnabled = true;
            if (key is null)
            {
                // Fichier présent mais indéchiffrable : profil Windows différent, ou
                // credentials.dat restauré depuis une autre machine. Le dire, sinon
                // l'utilisateur voit « clé enregistrée » et des échecs inexpliqués.
                AiKeyStatus.Text = "La clé enregistrée n'est pas lisible sous cette session Windows — saisissez-la de nouveau.";
            }
        }
        else
        {
            AiKeyBox.IsReadOnly = false;
            if (!_aiKeyEditing) AiKeyBox.Text = "";
            AiKeyActionButton.Content = "Enregistrer";
            AiClearKeyButton.IsEnabled = hasKey;
        }

        AiTestButton.IsEnabled = hasKey || _aiKeyEditing;
    }

    private void OnAiEnabledChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;

        bool enabled = AiEnabledBox.IsChecked == true;
        _settings.Current.Ai.Enabled = enabled;
        Save();
        _log.Info($"Retouche IA {(enabled ? "activée" : "désactivée")}.");

        if (enabled && !_credentials.HasKey)
            AiKeyStatus.Text = "Renseignez une clé API pour que le bouton IA apparaisse dans les bulles.";

        RefreshSelectionRewriteUi();   // §7.13 : la légende dépend de l'IA et de la clé
    }

    private void OnAiModelChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing) return;
        if (AiModelCombo.SelectedItem is not ComboBoxItem { Tag: string id }) return;

        _settings.Current.Ai.Model = id;
        Save();
        // Le client SDK garde son modèle par appel, mais pas sa clé : invalider ici
        // évite de raisonner sur ce qui est mis en cache et ce qui ne l'est pas.
        _ai.InvalidateClient();
        _log.Info($"Modèle de retouche IA : {id}.");
    }

    private void OnAiKeyKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || AiKeyBox.IsReadOnly) return;
        e.Handled = true;
        OnAiKeyActionClick(sender, e);
    }

    private void OnAiKeyActionClick(object sender, RoutedEventArgs e)
    {
        // Premier clic sur « Modifier » : on vide le champ et on rend la main.
        if (_credentials.HasKey && !_aiKeyEditing)
        {
            _aiKeyEditing = true;
            AiKeyBox.Text = "";
            AiKeyStatus.Text = "";
            RefreshAiKeyUi();
            AiKeyBox.Focus();
            return;
        }

        var typed = AiKeyBox.Text.Trim();
        if (typed.Length == 0)
        {
            AiKeyStatus.Text = "Collez d'abord votre clé API.";
            return;
        }

        if (!_credentials.Save(typed))
        {
            AiKeyStatus.Text = "Impossible d'enregistrer la clé (voir le journal).";
            return;
        }

        _ai.InvalidateClient();
        _aiKeyEditing = false;
        RefreshAiKeyUi();
        RefreshSelectionRewriteUi();
        AiKeyStatus.Text = _settings.Current.Ai.Enabled
            ? "Clé enregistrée et chiffrée. Testez-la pour vérifier qu'elle fonctionne."
            : "Clé enregistrée. Activez la retouche IA ci-dessus pour vous en servir.";
    }

    private void OnAiClearKeyClick(object sender, RoutedEventArgs e)
    {
        _credentials.Clear();
        _ai.InvalidateClient();
        _aiKeyEditing = false;
        RefreshAiKeyUi();
        RefreshSelectionRewriteUi();
        AiKeyStatus.Text = "Clé effacée. La retouche IA est inutilisable tant qu'aucune clé n'est renseignée.";
    }

    /// <summary>Le seul moyen de distinguer une clé fausse d'un problème réseau AVANT
    /// le premier usage réel (§9.8). Teste la clé SAISIE si l'utilisateur est en train
    /// d'en entrer une, sinon celle qui est enregistrée.</summary>
    private async void OnAiTestClick(object sender, RoutedEventArgs e)
    {
        var key = _aiKeyEditing && AiKeyBox.Text.Trim().Length > 0
            ? AiKeyBox.Text.Trim()
            : _credentials.Load();

        if (string.IsNullOrWhiteSpace(key))
        {
            AiKeyStatus.Text = "Aucune clé à tester.";
            return;
        }

        AiTestButton.IsEnabled = false;
        AiKeyStatus.Text = "Test en cours…";
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var result = await _ai.TestKeyAsync(key, _settings.Current.Ai.Model, cts.Token);
            AiKeyStatus.Text = result.IsOk
                ? $"Clé valide — {_settings.Current.Ai.Model} a répondu."
                : result.Message ?? "Test échoué.";
        }
        finally
        {
            // La fenêtre peut avoir été fermée pendant l'appel : ne pas réactiver un
            // bouton détruit.
            if (IsLoaded) AiTestButton.IsEnabled = true;
        }
    }

    // ─── Retouche de la sélection (§7.13, §9.8, lot 18) ──────────────────────

    /// <summary>La fonctionnalité passe par le même service et la même clé que la
    /// retouche d'une bulle : la légende doit le dire, sinon un utilisateur qui coche
    /// l'interrupteur sans avoir activé l'IA presse un raccourci qui ne fait rien
    /// (§9.8).</summary>
    private void RefreshSelectionRewriteUi()
    {
        bool enabled = _settings.Current.SelectionRewrite.Enabled;
        bool aiReady = _settings.Current.Ai.Enabled && _credentials.HasKey;

        SelectionRewriteHint.Text = !enabled
            ? "Décoché, le raccourci n'est pas enregistré du tout : la combinaison reste libre pour vos autres applications."
            : aiReady
                ? "Sélectionnez du texte, pressez le raccourci, dictez la modification."
                : "Activez la retouche IA ci-dessus et enregistrez une clé API : sans elles, ce raccourci ne peut rien faire.";

        SelectionRecorder.IsEnabled = enabled;
        SelectionHotkeyStatus.Text = enabled
            ? $"Actif dans toutes les applications : {_settings.Current.SelectionRewrite.Hotkey.Display}"
            : "Raccourci inactif.";
    }

    private void OnSelectionRewriteChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;

        bool enabled = SelectionRewriteBox.IsChecked == true;
        var hotkey = _settings.Current.SelectionRewrite.Hotkey;

        if (enabled)
        {
            // §6.7 : l'enregistrement est tenté MAINTENANT — découvrir le conflit au
            // premier appui, sans message, serait le pire des retours.
            if (!_hotkeys.TryRegister(HotkeyManager.SelectionRewriteId,
                    hotkey.Modifiers, hotkey.VirtualKey, out var error))
            {
                SelectionRewriteBox.IsChecked = false;   // relance ce handler avec enabled = false
                SelectionHotkeyStatus.Text = error;
                return;
            }
        }
        else
        {
            _hotkeys.Unregister(HotkeyManager.SelectionRewriteId);
        }

        _settings.Current.SelectionRewrite.Enabled = enabled;
        Save();
        RefreshSelectionRewriteUi();
        _log.Info($"Retouche de la sélection {(enabled ? "activée" : "désactivée")} (§7.13).");
    }

    private void OnSelectionHotkeyCaptured(uint modifiers, uint virtualKey, string display)
    {
        var hotkey = _settings.Current.SelectionRewrite.Hotkey;

        // Le raccourci n'est enregistré que si la fonctionnalité est active ; sinon on
        // se contente de retenir la combinaison (§6.7). Le conflit sera vu à l'activation.
        if (_settings.Current.SelectionRewrite.Enabled &&
            !_hotkeys.TryRegister(HotkeyManager.SelectionRewriteId, modifiers, virtualKey, out var error))
        {
            SelectionRecorder.Text = hotkey.Display;
            SelectionHotkeyStatus.Text = error;
            return;
        }

        hotkey.Modifiers = modifiers;
        hotkey.VirtualKey = virtualKey;
        hotkey.Display = display;
        Save();
        RefreshSelectionRewriteUi();
    }

    private void OnSelectionMaxStep(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag } || !int.TryParse(tag, out int step)) return;

        var s = _settings.Current.SelectionRewrite;
        // Pas de 5 000 dans l'interface ; le fichier accepte 200..100 000 (§9.8).
        s.MaxCharacters = Math.Clamp(s.MaxCharacters + step, 5_000, 100_000);
        SelectionMaxText.Text = s.MaxCharacters.ToString("N0");
        Save();
    }

    // ─── Actions MCP (§7.14, §9.9, lot 19) ───────────────────────────────────

    /// <summary>Index du serveur en cours d'édition, ou -1. Les serveurs sont peu
    /// nombreux : un simple index vaut mieux qu'un modèle de vue.</summary>
    private int _selectedServer = -1;

    private McpServerConfig? SelectedServer =>
        _selectedServer >= 0 && _selectedServer < _settings.Current.Actions.Servers.Count
            ? _settings.Current.Actions.Servers[_selectedServer]
            : null;

    private void RefreshActionsUi()
    {
        var actions = _settings.Current.Actions;
        bool bubbles = _settings.Current.Bubble.Enabled;

        // §0 du plan, défaut appliqué : la confirmation d'une action n'a AUCUNE autre
        // surface possible qu'une bulle — une fenêtre WS_EX_NOACTIVATE ne prend jamais
        // le focus clavier (§7.9.3). Sans bulles, pas d'actions.
        //
        // L'interrupteur est GRISÉ tant qu'il ne peut rien produire, plutôt que
        // cliquable-puis-refusé : la première version rebondissait en silence (le
        // message d'explication vivait dans l'éditeur de serveur, replié tant qu'aucun
        // serveur n'existe — donc invisible au moment précis où il servait).
        bool usable = bubbles && actions.Servers.Count > 0;
        ActionsEnabledBox.IsEnabled = usable;
        ActionsEnabledHint.Text = !bubbles
            ? "Les actions nécessitent les bulles de notes : c'est là que se confirme une opération. Réactivez-les dans Apparence."
            : actions.Servers.Count == 0
                ? "Ajoutez d'abord un serveur ci-dessous : sans lui, il n'y a rien à activer."
                : !actions.Enabled
                    ? "Désactivé, aucun bouton « Agir » n'apparaît et aucune requête n'est possible."
                    : !_credentials.HasKey
                        ? "Renseignez une clé API dans Paramètres → IA : les actions passent par le même compte Anthropic."
                        : "Dictez une demande depuis une bulle, confirmez, VoxLocal exécute.";

        RefreshServerSelector();
        RefreshServerEditor();
    }

    private void RefreshServerSelector()
    {
        var servers = _settings.Current.Actions.Servers;
        ServerSelector.Children.Clear();
        ServerTrack.Visibility = servers.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        NoServerHint.Visibility = servers.Count > 0 ? Visibility.Collapsed : Visibility.Visible;

        for (int i = 0; i < servers.Count; i++)
        {
            int index = i;
            var segment = new RadioButton
            {
                Style = (Style)FindResource("Glass.Segment"),
                Content = servers[i].Name,
                GroupName = "McpServers",
                IsChecked = i == _selectedServer,
            };
            segment.Checked += (_, _) =>
            {
                if (_selectedServer == index) return;
                _selectedServer = index;
                RefreshServerEditor();
            };
            ServerSelector.Children.Add(segment);
        }
    }

    private void RefreshServerEditor()
    {
        var server = SelectedServer;
        ServerEditor.Visibility = server is null ? Visibility.Collapsed : Visibility.Visible;
        if (server is null) return;

        ServerNameBox.Text = server.Name;
        ServerUrlBox.Text = server.Url;

        // §10.5 : TryLoad DÉCHIFFRE — « le fichier existe » ne suffit pas à dire qu'un
        // jeton est utilisable sous cette session Windows.
        var token = _mcpTokens.TryLoad(server.Name);
        ServerTokenBox.Text = token is null ? "" : McpCredentialStore.Mask(token);
        ServerTokenBox.IsReadOnly = token is not null;
        ServerTokenButton.Content = token is null ? "Enregistrer" : "Modifier";
        TestServerButton.IsEnabled = token is not null;

        RefreshToolList();
    }

    /// <summary>§9.9 : un outil = un sélecteur segmenté Aucun / Lecture / Écriture.
    /// « Aucun » est le défaut et signifie inappelable — dans les deux appels.</summary>
    private void RefreshToolList()
    {
        ToolList.Children.Clear();
        var server = SelectedServer;
        if (server is null) return;

        var names = new List<string>();
        names.AddRange(server.ReadTools);
        names.AddRange(server.WriteTools.Where(t => !names.Contains(t)));
        foreach (var discovered in _discoveredTools.Where(t => !names.Contains(t.Name)))
            names.Add(discovered.Name);

        if (names.Count == 0)
        {
            ToolList.Children.Add(new TextBlock
            {
                Style = (Style)FindResource("Glass.Caption"),
                Text = "Aucun outil connu — utilisez « Tester la connexion ».",
            });
            return;
        }

        foreach (var name in names)
            ToolList.Children.Add(BuildToolRow(server, name));
    }

    private UIElement BuildToolRow(McpServerConfig server, string toolName)
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        labels.Children.Add(new TextBlock { Text = toolName, TextTrimming = TextTrimming.CharacterEllipsis });
        var description = _discoveredTools.FirstOrDefault(t => t.Name == toolName)?.Description;
        if (!string.IsNullOrWhiteSpace(description))
        {
            labels.Children.Add(new TextBlock
            {
                Style = (Style)FindResource("Glass.Caption"),
                Text = description,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 2, 0, 0),
            });
        }
        Grid.SetColumn(labels, 0);
        row.Children.Add(labels);

        var track = new Glass.SquircleBorder { Style = (Style)FindResource("Glass.SegmentTrack") };
        var segments = new StackPanel { Orientation = Orientation.Horizontal };
        string group = "McpTool_" + toolName;
        foreach (var (label, mode) in new[] { ("Aucun", 0), ("Lecture", 1), ("Écriture", 2) })
        {
            bool selected = mode switch
            {
                1 => server.ReadTools.Contains(toolName),
                2 => server.WriteTools.Contains(toolName),
                _ => !server.ReadTools.Contains(toolName) && !server.WriteTools.Contains(toolName),
            };
            var segment = new RadioButton
            {
                Style = (Style)FindResource("Glass.Segment"),
                Content = label,
                GroupName = group,
                IsChecked = selected,
            };
            // §9.7, correction n° 72 : un contrôle sans nom UIA est invisible pour
            // l'accessibilité — ici le libellé seul (« Lecture ») ne dirait pas de
            // quel outil il s'agit.
            System.Windows.Automation.AutomationProperties.SetName(segment, $"{toolName} : {label}");
            int captured = mode;
            segment.Checked += (_, _) => SetToolMode(server, toolName, captured);
            segments.Children.Add(segment);
        }
        track.Child = segments;
        Grid.SetColumn(track, 1);
        row.Children.Add(track);
        return row;
    }

    private void SetToolMode(McpServerConfig server, string toolName, int mode)
    {
        if (_initializing) return;
        server.ReadTools.Remove(toolName);
        server.WriteTools.Remove(toolName);
        if (mode == 1) server.ReadTools.Add(toolName);
        else if (mode == 2) server.WriteTools.Add(toolName);
        Save();
    }

    /// <summary>Outils rendus par le dernier test de connexion (§7.14.3). Non persistés :
    /// ce qui compte dans settings.json, ce sont les autorisations, pas le catalogue.</summary>
    private IReadOnlyList<McpToolInfo> _discoveredTools = Array.Empty<McpToolInfo>();

    private void OnActionsEnabledChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        bool enabled = ActionsEnabledBox.IsChecked == true;

        // Filet de sécurité : l'interrupteur est grisé dans ce cas (RefreshActionsUi),
        // mais un settings.json bricolé à la main pourrait l'ouvrir.
        if (enabled && _settings.Current.Actions.Servers.Count == 0)
        {
            ActionsEnabledBox.IsChecked = false;   // relance ce handler avec enabled = false
            return;
        }

        // Rien n'a changé : ne pas réécrire settings.json ni journaliser une
        // « désactivation » qui n'a jamais eu lieu (sept lignes pour sept clics refusés,
        // vu au test terrain du 26/07).
        if (_settings.Current.Actions.Enabled == enabled)
        {
            RefreshActionsUi();
            return;
        }

        _settings.Current.Actions.Enabled = enabled;
        Save();
        RefreshActionsUi();
        _log.Info($"Actions MCP {(enabled ? "activées" : "désactivées")} (§7.14).");
    }

    private void OnAddServerClick(object sender, RoutedEventArgs e)
    {
        var servers = _settings.Current.Actions.Servers;
        string name = "serveur";
        for (int i = 2; servers.Any(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)); i++)
            name = $"serveur{i}";

        servers.Add(new McpServerConfig { Name = name, Url = "https://" });
        _selectedServer = servers.Count - 1;
        _discoveredTools = Array.Empty<McpToolInfo>();
        Save();
        RefreshActionsUi();
        ServerNameBox.Focus();
        ServerNameBox.SelectAll();
    }

    private void OnServerFieldChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        var server = SelectedServer;
        if (server is null) return;

        string name = ServerNameBox.Text.Trim();
        string url = ServerUrlBox.Text.Trim();

        // Le nom identifie le serveur dans la requête ET dans le magasin de jetons :
        // deux serveurs homonymes rendraient la requête invalide (§7.14.2).
        if (name.Length == 0 ||
            _settings.Current.Actions.Servers.Any(s => s != server &&
                string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            ServerNameBox.Text = server.Name;
            ActionsStatus.Text = "Ce nom est vide ou déjà utilisé par un autre serveur.";
            return;
        }

        if (!string.Equals(name, server.Name, StringComparison.Ordinal))
        {
            // Le jeton est indexé par le nom : le déplacer, sinon renommer un serveur
            // le rendrait silencieusement inutilisable.
            var token = _mcpTokens.TryLoad(server.Name);
            if (token is not null)
            {
                _mcpTokens.Save(name, token);
                _mcpTokens.Remove(server.Name);
            }
            server.Name = name;
        }

        server.Url = url;
        Save();
        RefreshActionsUi();

        if (url.Length > 0 && !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            ActionsStatus.Text = "L'adresse doit commencer par https:// — les serveurs locaux ne sont pas joignables.";
    }

    private void OnServerTokenClick(object sender, RoutedEventArgs e)
    {
        var server = SelectedServer;
        if (server is null) return;

        // Premier clic sur « Modifier » : vider le champ et rendre la main, comme au §9.8.
        if (ServerTokenBox.IsReadOnly)
        {
            ServerTokenBox.IsReadOnly = false;
            ServerTokenBox.Text = "";
            ServerTokenButton.Content = "Enregistrer";
            ServerTokenBox.Focus();
            return;
        }

        var typed = ServerTokenBox.Text.Trim();
        if (typed.Length == 0)
        {
            ActionsStatus.Text = "Collez d'abord le jeton d'accès du service.";
            return;
        }

        if (!_mcpTokens.Save(server.Name, typed))
        {
            ActionsStatus.Text = "Impossible d'enregistrer le jeton (voir le journal).";
            return;
        }

        _actions.InvalidateClient();
        RefreshServerEditor();
        ActionsStatus.Text = "Jeton enregistré et chiffré. Testez la connexion pour vérifier.";
    }

    private void OnRemoveServerClick(object sender, RoutedEventArgs e)
    {
        var server = SelectedServer;
        if (server is null) return;

        _mcpTokens.Remove(server.Name);
        _settings.Current.Actions.Servers.RemoveAt(_selectedServer);
        _selectedServer = _settings.Current.Actions.Servers.Count > 0 ? 0 : -1;
        _discoveredTools = Array.Empty<McpToolInfo>();

        if (_settings.Current.Actions.Servers.Count == 0 && _settings.Current.Actions.Enabled)
        {
            _settings.Current.Actions.Enabled = false;
            ActionsEnabledBox.IsChecked = false;
        }

        Save();
        RefreshActionsUi();
        ActionsStatus.Text = "Serveur supprimé.";
    }

    /// <summary>§7.14.3 : le test est SANS EFFET DE BORD par construction — il part avec
    /// une allowlist vide, donc aucun outil n'est appelable.</summary>
    private async void OnTestServerClick(object sender, RoutedEventArgs e)
    {
        var server = SelectedServer;
        if (server is null) return;

        TestServerButton.IsEnabled = false;
        ActionsStatus.Text = "Test en cours…";
        try
        {
            using var cts = new CancellationTokenSource(
                TimeSpan.FromSeconds(_settings.Current.Actions.TimeoutSeconds));
            var result = await _actions.TestConnectionAsync(server, cts.Token);

            if (!IsLoaded) return;
            ActionsStatus.Text = result.Message ?? (result.IsOk ? "Connexion établie." : "Test échoué.");
            if (result.IsOk)
            {
                _discoveredTools = result.Tools;
                RefreshToolList();
            }
        }
        finally
        {
            // La fenêtre peut avoir été fermée pendant l'appel : ne pas réactiver un
            // bouton détruit (§9.8).
            if (IsLoaded) TestServerButton.IsEnabled = true;
        }
    }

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
            HotkeyStatus.Text = $"Raccourci actif dans toutes les applications : {display}";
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
        DeviceCombo.ToolTip = idle ? null : "Terminez la dictée en cours pour changer de micro";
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
            AppState.Loading => ("Glass.State.Processing", "Chargement du modèle…"),
            AppState.Listening => ("Glass.State.Listening", "À l'écoute — micro ouvert"),
            AppState.Speaking => ("Glass.State.Speaking", "Dictée en cours"),
            AppState.Processing => ("Glass.State.Processing", "Décodage en cours…"),
            AppState.Injecting => ("Glass.State.Success", "Insertion du texte…"),
            AppState.Error => ("Glass.State.Error", _engine.LoadFailureMessage ?? "Erreur — voir le journal"),
            _ => _engine.IsLoaded
                ? ("Glass.State.Success", "Modèle chargé — tout est traité localement")
                : ("Glass.State.Idle", "Modèle non chargé"),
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
        badge.TextSize = TextSmallButton.IsChecked == true ? "Petite"
            : TextLargeButton.IsChecked == true ? "Grande"
            : "Normal";
        Save();
        _badge.RefreshAppearance();
        RefreshPreview();
    }

    private void OnResetPositionClick(object sender, RoutedEventArgs e) => _badge.ResetPosition();

    // ─── Aperçu du badge (§9.7) ──────────────────────────────────────────────
    // Le seul matériau de la fenêtre, et il ne coûte rien au repos : l'horloge de
    // l'AuraLayer s'arrête d'elle-même dès que l'énergie retombe (§7.11.4). On la
    // coupe donc simplement en quittant l'onglet.

    private void RefreshPreview()
    {
        var badge = _settings.Current.Badge;
        PreviewGlass.MaterialOpacity = Math.Clamp(badge.Opacity, 0.60, 1.00);
        PreviewText.FontSize = badge.TextSize switch
        {
            "Petite" => 12.0,
            "Grande" => 16.0,
            _ => 14.0,
        };

        var palette = GlassTheme.AuraListening;
        PreviewAura.SetPalette(palette.Colors);
        PreviewAura.Speed = palette.Speed;
        PreviewGlass.SetAura(palette.Primary, palette.Secondary,
            IsPreviewVisible ? palette.Energy : 0, palette.Speed);
        PreviewAura.Glow(IsPreviewVisible ? palette.Energy : 0);
    }

    /// <summary>L'aperçu ne vit que pendant que l'onglet Apparence est affiché.</summary>
    private bool IsPreviewVisible =>
        AuraBox.IsChecked == true && Tabs.SelectedIndex == 3 && IsVisible;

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
    /// remplaçait sous les doigts de l'utilisateur.</summary>
    private void OnBubbleMaxStep(object sender, RoutedEventArgs e)
    {
        var bubble = _settings.Current.Bubble;
        bubble.MaxVisible = Math.Clamp(bubble.MaxVisible + StepOf(sender), 1, 12);   // §7.9.6
        BubbleMaxText.Text = bubble.MaxVisible.ToString();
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

    private void OnHistoryMaxStep(object sender, RoutedEventArgs e)
    {
        var history = _settings.Current.History;
        history.MaxEntries = Math.Clamp(history.MaxEntries + StepOf(sender), 25, 1000);
        HistoryMaxText.Text = history.MaxEntries.ToString();
        Save();
    }

    private void OnClearHistoryClick(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show("Effacer tout l'historique des transcriptions ?", "VoxLocal",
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
                    return "Modèle absent — utilisez « Retélécharger le modèle… ».";
                long bytes = info.EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);
                return $"Parakeet TDT 0.6B v3 int8 · sherpa-onnx · {bytes / 1024 / 1024} Mo · " +
                       $"installé le {info.CreationTime:d MMMM yyyy}";
            }
            catch (Exception ex)
            {
                _log.Warn($"Lecture du dossier du modèle impossible : {ex.Message}");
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
        RefreshModelInfo();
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
        GlassEnvironment.Changed -= OnAppearanceChanged;
        base.OnClosed(e);
    }
}
