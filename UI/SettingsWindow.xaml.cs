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
    private readonly ActionService _actions;          // §7.14, lot 19
    private readonly AiPowerController _power;        // §7.16, lot 22

    /// <summary>Reste de molette du pas-à-pas de puissance, et horodatage du dernier
    /// événement — un pavé tactile envoie des deltas partiels (§7.16.4).</summary>
    private int _powerWheelResidu;
    private int _powerWheelTimestamp;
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
        ActionService actions,
        AiPowerController power,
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
        _actions = actions;
        _power = power;
        _hotkeyChanged = hotkeyChanged;

        // §7.16.7 : la molette d'une bulle ou du badge peut déplacer le cran pendant que
        // cette fenêtre est ouverte. Sans cet abonnement, le pas-à-pas afficherait une
        // valeur périmée — le défaut exact que l'ancienne liste de modèles avait, sans
        // que rien ne le rattrape.
        _power.LevelChanged += OnPowerLevelChanged;
        // L'écriture est différée : l'accusé se joue sur CE signal, jamais en rappelant
        // Save() derrière — ce serait une seconde écriture pour rien.
        _power.Saved += OnPowerSaved;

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
            RefreshAiPowerUi();   // §7.16 : le cran remplace l'ancienne liste de modèles
            RefreshAiKeyUi();

            // Lot 20 (§7.15) : correction automatique de chaque dictée
            AutoCorrectBox.IsChecked = s.Ai.AutoCorrect;
            AutoCorrectModelCombo.Items.Clear();
            foreach (var (id, label) in AiSettings.AvailableModels)
                AutoCorrectModelCombo.Items.Add(new ComboBoxItem { Content = label, Tag = id });
            AutoCorrectModelCombo.SelectedIndex = Math.Max(0,
                Array.FindIndex(AiSettings.AvailableModels, m => m.Id == s.Ai.AutoCorrectModel));
            AutoCorrectTimeoutText.Text = $"{s.Ai.AutoCorrectTimeoutSeconds} s";
            RefreshAutoCorrectUi();

            // Lot 18 (§7.13, §9.8) : retouche de la sélection au raccourci
            SelectionRewriteBox.IsChecked = s.SelectionRewrite.Enabled;
            SelectionRecorder.Text = s.SelectionRewrite.Hotkey.Display;
            SelectionMaxText.Text = s.SelectionRewrite.MaxCharacters.ToString("N0");
            AskWhenNoSelectionBox.IsChecked = s.SelectionRewrite.AskWhenNoSelection;
            RefreshSelectionRewriteUi();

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
    private void Save()
    {
        _settings.Save();
        AnnounceSaved();
    }

    /// <summary>L'accusé seul, sans écriture. §7.16.7 : le cran de puissance s'écrit par
    /// le contrôleur (il doit pouvoir sauver depuis une bulle ou le badge, où cette
    /// fenêtre n'existe pas) — ici on ne fait que le dire.</summary>
    private void AnnounceSaved()
    {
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

        // §7.12.1 (audit du 29/07/2026, S4) : cocher l'interrupteur ouvre un dialogue de
        // consentement, sur le modèle EXACT du §7.15.4. Sans lui, le réglage au clic était
        // MOINS protégé que la correction automatique — et `ai.consentGiven` restait un
        // champ mort. Le dialogue dit trois choses : ce qui sort (le texte de la bulle ou
        // la sélection + l'instruction dictée), quand (à chaque clic, jamais
        // automatiquement), et que c'est facturé sur la clé de l'utilisateur.
        if (enabled && !_settings.Current.Ai.ConsentGiven)
        {
            bool accepte = MessageBox.Show(
                "Activer la retouche IA ?\n\n" +
                "Une fois la retouche activée, quand vous cliquerez le bouton IA d'une bulle " +
                "(ou lancerez une retouche de la sélection), le texte concerné et " +
                "l'instruction que vous dictez seront envoyés à Anthropic pour être " +
                "retouchés. Rien ne part automatiquement : il faut cliquer, à chaque fois.\n\n" +
                "La transcription elle-même reste entièrement sur cette machine : c'est le " +
                "texte déjà transcrit qui est relu. Les appels sont facturés sur votre clé API.",
                "VoxLocal — retouche IA",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;

            if (!accepte)
            {
                // Annexe D 82 : une bascule refusée n'est PAS un changement d'état —
                // ni sauvegarde, ni ligne de journal. Le drapeau évite que le retour à
                // « décoché » ne rappelle ce gestionnaire.
                _initializing = true;
                AiEnabledBox.IsChecked = false;
                _initializing = false;
                RefreshSelectionRewriteUi();
                RefreshAutoCorrectUi();
                return;
            }
            _settings.Current.Ai.ConsentGiven = true;
        }

        _settings.Current.Ai.Enabled = enabled;
        Save();
        _log.Info($"Retouche IA {(enabled ? "activée" : "désactivée")}.");

        if (enabled && !_credentials.HasKey)
            AiKeyStatus.Text = "Renseignez une clé API pour que le bouton IA apparaisse dans les bulles.";

        RefreshSelectionRewriteUi();   // §7.13 : la légende dépend de l'IA et de la clé
        RefreshAutoCorrectUi();        // §7.15 : idem — même service, même clé
    }

    // ─── §7.16 : puissance de l'IA ──────────────────────────────────────────

    /// <summary>Reflète le cran courant. La PAIRE réelle est nommée dans l'info-bulle et
    /// non le libellé du cran : un settings.json bricolé peut porter une combinaison hors
    /// échelle (opus + effort faible), légitime et servie telle quelle, dont le pas-à-pas
    /// ne montre alors que le cran le plus PROCHE. Mentir sur ce point serait pire que
    /// d'afficher une approximation.</summary>
    private void RefreshAiPowerUi()
    {
        var ai = _settings.Current.Ai;
        var niveau = AiPower.LevelOf(ai.Model, ai.Effort);
        var rung = AiPower.Rung(niveau);
        AiPowerMeter.Level = niveau;
        AiPowerValue.Text = $"{niveau}/{AiPower.MaxLevel}";
        AiPowerLabel.Text = $"{rung.ShortLabel} — {rung.Label}";
        AiPowerMeter.ToolTip = $"Puissance de l'IA : {niveau}/{AiPower.MaxLevel} — "
                             + $"{ai.Model}, effort {AiPower.EffortFor(ai.Model, ai.Effort) ?? "aucun"}. "
                             + "Ctrl + Alt + molette pour changer.";
        PowerWheelBox.IsChecked = ai.PowerWheelGlobal;
    }

    /// <summary>§7.16.4 : le geste global s'installe et se retire à chaud — le hook vit
    /// dans App, mais c'est son PRÉDICAT qui décide, et il relit ce réglage à chaque
    /// événement. Rien à réinstaller, donc.</summary>
    private void OnPowerWheelChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        var actif = PowerWheelBox.IsChecked == true;
        _settings.Current.Ai.PowerWheelGlobal = actif;
        Save();
        _log.Info($"§7.16 : geste global Ctrl+Alt+molette {(actif ? "activé" : "désactivé")}.");
    }

    /// <summary>La molette a bougé ailleurs (bulle, badge). On ne réécrit rien : le
    /// contrôleur a déjà tout fait, on ne fait que suivre. Le garde-fou `_initializing`
    /// n'a pas d'objet ici — mais les handlers de clic, eux, en dépendent.</summary>
    private void OnPowerLevelChanged(AiRung rung) => Dispatcher.BeginInvoke(RefreshAiPowerUi);

    /// <summary>L'écriture différée a eu lieu : accuser réception SANS rappeler Save().</summary>
    private void OnPowerSaved() => Dispatcher.BeginInvoke(new Action(AnnounceSaved));

    private void OnAiPowerStep(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        if (sender is not Button { Tag: string tag } || !int.TryParse(tag, out var delta)) return;
        StepAiPower(delta, "paramètres");
    }

    /// <summary>
    /// La molette sur le rail du pas-à-pas. Posée là et nulle part ailleurs : le
    /// ScrollViewer de l'onglet garde la molette partout autour, donc pas besoin du relais
    /// de butée d'<see cref="OnInnerScroll"/>.
    /// </summary>
    private void OnAiPowerWheel(object sender, MouseWheelEventArgs e)
    {
        if (_initializing) return;
        e.Handled = true;

        // Reprise après une pause : le reste du geste précédent est périmé (§7.16.4).
        var reprise = unchecked(e.Timestamp - _powerWheelTimestamp) > 500;
        _powerWheelTimestamp = e.Timestamp;
        var (crans, residu) = WheelNotch.Accumulate(_powerWheelResidu, e.Delta, reprise);
        _powerWheelResidu = residu;
        if (crans != 0) StepAiPower(crans, "paramètres");
    }

    /// <summary>Point de passage unique du pas-à-pas et de la molette. N'appelle PAS
    /// <c>Save()</c> : le contrôleur écrit après son anti-rebond et rend l'accusé par son
    /// événement <c>Saved</c> — deux écrivains pour un même geste feraient deux écritures
    /// du fichier entier.</summary>
    private void StepAiPower(int crans, string origine)
    {
        if (!_power.TryStep(crans, origine, out _)) return;   // butée : rien à dire
        RefreshAiPowerUi();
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
        RefreshAutoCorrectUi();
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
        RefreshAutoCorrectUi();
        AiKeyStatus.Text = "Clé effacée. La retouche IA est inutilisable tant qu'aucune clé n'est renseignée.";
    }

    // ─── Correction automatique des dictées (§7.15, lot 20) ──────────────────

    /// <summary>Annexe D 81, appliquée telle quelle : un interrupteur qui ne peut RIEN
    /// produire est grisé, et la raison est lisible dans sa propre légende — pas
    /// ailleurs, pas dans une zone repliée. Sans clé ni retouche IA activée, la
    /// correction n'a aucun moyen d'aboutir : la proposer serait un piège.</summary>
    private void RefreshAutoCorrectUi()
    {
        var ai = _settings.Current.Ai;
        bool ready = ai.Enabled && _credentials.HasKey;

        AutoCorrectBox.IsEnabled = ready;
        AutoCorrectModelCombo.IsEnabled = ready && ai.AutoCorrect;

        AutoCorrectHint.Text = !ai.Enabled
            ? "Activez d'abord la retouche IA en haut de cet onglet : c'est le même service, la même clé et la même facture."
            : !_credentials.HasKey
                ? "Renseignez d'abord une clé API : sans elle, aucune correction n'est possible."
                : ai.AutoCorrect
                    ? "Actif : chaque dictée part chez Anthropic avant d'être insérée, y compris dans une bulle de note."
                    : "Décoché, rien ne change : vos dictées restent exactement telles que le moteur local les produit.";
    }

    private void OnAutoCorrectChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;

        bool enabled = AutoCorrectBox.IsChecked == true;

        // §7.15.4 : le consentement du §7.12 couvre un envoi déclenché par un CLIC.
        // Un envoi automatique et systématique est une promesse différente — elle se
        // demande à part, et au moment de l'ACTIVATION, jamais en pleine dictée.
        if (enabled && !_settings.Current.Ai.AutoCorrectConsentGiven)
        {
            bool accepte = MessageBox.Show(
                "Activer la correction automatique ?\n\n" +
                "Tant que ce réglage est activé, CHAQUE dictée sera envoyée à Anthropic " +
                "pour être corrigée, sans autre confirmation et sans que vous ayez rien " +
                "à cliquer.\n\n" +
                "La transcription elle-même reste entièrement sur cette machine : c'est " +
                "le texte déjà transcrit qui est relu. Les appels sont facturés sur votre " +
                "clé API.",
                "VoxLocal — correction automatique",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;

            if (!accepte)
            {
                // Annexe D 82 : une bascule refusée n'est PAS un changement d'état —
                // ni sauvegarde, ni ligne de journal. Le drapeau évite que le retour à
                // « décoché » ne rappelle ce gestionnaire.
                _initializing = true;
                AutoCorrectBox.IsChecked = false;
                _initializing = false;
                RefreshAutoCorrectUi();
                return;
            }
            _settings.Current.Ai.AutoCorrectConsentGiven = true;
        }

        _settings.Current.Ai.AutoCorrect = enabled;
        Save();
        _log.Info($"Correction automatique des dictées {(enabled ? "activée" : "désactivée")}.");
        RefreshAutoCorrectUi();
    }

    private void OnAutoCorrectModelChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_initializing) return;
        if (AutoCorrectModelCombo.SelectedItem is not ComboBoxItem { Tag: string id }) return;

        _settings.Current.Ai.AutoCorrectModel = id;
        Save();
        _log.Info($"Modèle de correction automatique : {id}.");
    }

    private void OnAutoCorrectTimeoutStep(object sender, RoutedEventArgs e)
    {
        var ai = _settings.Current.Ai;
        ai.AutoCorrectTimeoutSeconds = Math.Clamp(ai.AutoCorrectTimeoutSeconds + StepOf(sender), 5, 30);
        AutoCorrectTimeoutText.Text = $"{ai.AutoCorrectTimeoutSeconds} s";
        Save();
        // Le délai du client SDK est le MAX des deux réglages (§7.15.5) : sans
        // invalidation, un client déjà construit garderait l'ancienne borne.
        _ai.InvalidateClient();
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

        // §7.13.7 : le mode question n'existe que par ce raccourci — il suit donc son
        // interrupteur. Grisé plutôt que masqué : une case qui disparaît laisse croire
        // qu'on l'a rêvée.
        AskWhenNoSelectionBox.IsEnabled = enabled;
        AskWhenNoSelectionHint.Text = !enabled
            ? "Décoché, le même raccourci pressé sans rien avoir sélectionné affiche « Aucun texte sélectionné » et s'arrête là."
            : _settings.Current.SelectionRewrite.AskWhenNoSelection
                ? $"Sans sélection, {_settings.Current.SelectionRewrite.Hotkey.Display} ouvre le micro : dictez votre question."
                : "Décoché, le même raccourci pressé sans rien avoir sélectionné affiche « Aucun texte sélectionné » et s'arrête là.";
    }

    /// <summary>§7.13.7 — le seul réglage de cet onglet qui change ce que fait un
    /// raccourci EXISTANT plutôt que d'en ajouter un. D'où la journalisation : une
    /// bascule discrète qui met du réseau derrière un geste doit laisser une trace.</summary>
    private void OnAskWhenNoSelectionChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;

        bool enabled = AskWhenNoSelectionBox.IsChecked == true;
        _settings.Current.SelectionRewrite.AskWhenNoSelection = enabled;
        Save();
        RefreshSelectionRewriteUi();
        _log.Info($"Question sans sélection {(enabled ? "activée" : "désactivée")} (§7.13.7).");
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

    // ─── Actions (§7.14, §9.9, lot 19) ───────────────────────────────────────

    /// <summary>Serveurs vus par Claude Code au dernier rafraîchissement (§7.14.3).
    /// Ce registre n'est PAS le nôtre : il n'est ni persisté, ni modifiable ici.</summary>
    private IReadOnlyList<McpServerStatus> _agentServers = Array.Empty<McpServerStatus>();

    /// <summary>Nom du connecteur en cours d'édition, ou null. Un nom plutôt qu'un index :
    /// la liste vient d'un processus externe et peut changer d'ordre entre deux
    /// rafraîchissements.</summary>
    private string? _selectedServer;

    private bool _busyWithAgent;

    private McpServerStatus? SelectedStatus =>
        _selectedServer is null ? null
            : _agentServers.FirstOrDefault(s => s.Name == _selectedServer);

    /// <summary>Les droits enregistrés pour le connecteur sélectionné, créés à la
    /// demande — un connecteur qu'on n'a jamais touché n'encombre pas settings.json.</summary>
    private McpServerPermissions? SelectedPermissions(bool create = false)
    {
        if (_selectedServer is null) return null;
        var existing = _settings.Current.Actions.Find(_selectedServer);
        if (existing is not null || !create) return existing;
        var added = new McpServerPermissions { Name = _selectedServer };
        _settings.Current.Actions.Servers.Add(added);
        return added;
    }

    private void RefreshActionsUi()
    {
        var actions = _settings.Current.Actions;
        bool bubbles = _settings.Current.Bubble.Enabled;
        bool installed = _actions.Agent.IsInstalled;
        bool anyTool = actions.Servers.Any(s => s.ReadTools.Count > 0 || s.WriteTools.Count > 0);

        AgentStatusText.Text = installed
            ? "Claude Code est détecté sur ce poste. VoxLocal l'utilise avec les connecteurs que vous y avez déjà autorisés — il ne stocke aucun jeton et n'utilise pas la clé API de l'onglet IA."
            : "Claude Code est introuvable sur ce poste. Les actions en dépendent : installez-le, puis cliquez sur « Actualiser ».";

        // §0 du plan, défaut appliqué : la confirmation d'une action n'a AUCUNE autre
        // surface possible qu'une bulle — une fenêtre WS_EX_NOACTIVATE ne prend jamais
        // le focus clavier (§7.9.3). Sans bulles, pas d'actions.
        //
        // L'interrupteur est GRISÉ tant qu'il ne peut rien produire, plutôt que
        // cliquable-puis-refusé (Annexe D 81) : la raison vit dans SA légende, toujours
        // visible, et non dans un panneau qui pourrait être replié.
        bool usable = bubbles && installed && anyTool;
        ActionsEnabledBox.IsEnabled = usable;
        ActionsEnabledHint.Text = !bubbles
            ? "Les actions nécessitent les bulles de notes : c'est là que se confirme une opération. Réactivez-les dans Apparence."
            : !installed
                ? "Claude Code doit être installé sur ce poste : c'est lui qui porte vos connecteurs."
                : !anyTool
                    ? "Autorisez d'abord au moins un outil ci-dessous : sans lui, il n'y a rien à activer."
                    : !actions.Enabled
                        ? "Désactivé, aucun bouton « Agir » n'apparaît et aucune requête n'est possible."
                        : "Dictez une demande depuis une bulle, confirmez, VoxLocal exécute.";

        RefreshServerSelector();
        RefreshServerEditor();
    }

    private void RefreshServerSelector()
    {
        ServerSelector.Children.Clear();
        bool any = _agentServers.Count > 0;
        ServerTrack.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        NoServerHint.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
        NoServerHint.Text = _actions.Agent.IsInstalled
            ? "Aucun connecteur détecté — cliquez sur « Actualiser », ou ajoutez-en un dans Claude Code."
            : "Claude Code n'étant pas détecté, aucun connecteur n'est listé.";

        foreach (var server in _agentServers)
        {
            string name = server.Name;
            var segment = new RadioButton
            {
                Style = (Style)FindResource("Glass.Segment"),
                // §7.14.3 : l'état est rendu TEL QUEL, jamais masqué — un connecteur
                // inutilisable doit se voir. Abrégé ici (« Gmail · à authentifier ») et
                // développé dans la carte : six libellés complets ne tiennent pas, et
                // « claude.ai » répété quatre fois n'apprend rien.
                Content = server.IsUsable ? ShortServerName(name)
                                          : $"{ShortServerName(name)} · {ShortState(server.State)}",
                ToolTip = server.Hint is null ? name : $"{name} — {server.Hint}",
                GroupName = "McpServers",
                IsChecked = name == _selectedServer,
            };
            segment.Checked += (_, _) =>
            {
                if (_selectedServer == name) return;
                _selectedServer = name;
                RefreshServerEditor();
            };
            ServerSelector.Children.Add(segment);
        }
    }

    /// <summary>« claude.ai Linear » → « Linear ». Le préfixe est le même pour tous les
    /// connecteurs de compte : répété quatre fois, il n'apprend rien et fait déborder la
    /// barre. Le nom complet reste en info-bulle et dans la carte.</summary>
    private static string ShortServerName(string name)
        => name.StartsWith("claude.ai ", StringComparison.OrdinalIgnoreCase)
            ? name["claude.ai ".Length..]
            : name;

    private static string ShortState(string state) => state switch
    {
        "Authentification requise" => "à authentifier",
        "En attente d'approbation" => "à approuver",
        "Échec de connexion" => "hors service",
        _ => state.ToLowerInvariant(),
    };

    private void RefreshServerEditor()
    {
        var status = SelectedStatus;
        if (status is null)
        {
            ServerEditor.Visibility = Visibility.Collapsed;
            return;
        }

        ServerEditor.Visibility = Visibility.Visible;
        ServerTitle.Text = status.Name;
        ServerStateText.Text = status.Hint is null
            ? $"État : {status.State}."
            : $"État : {status.State}.\n{status.Hint}";

        var permissions = SelectedPermissions();
        int known = permissions?.KnownTools.Count ?? 0;

        // Un connecteur inutilisable n'a pas de bouton grisé : il a une CONSIGNE. Un
        // bouton mort au milieu d'une carte se lit comme une panne de l'application
        // (Annexe D 81), alors que la manœuvre est ailleurs, dans Claude Code.
        DiscoverToolsButton.Visibility = status.IsUsable ? Visibility.Visible : Visibility.Collapsed;
        DiscoverToolsButton.IsEnabled = status.IsUsable && !_busyWithAgent;
        DiscoverToolsButton.Content = known > 0 ? "Redécouvrir les outils" : "Découvrir les outils";
        ClearToolsButton.IsEnabled = known > 0 && !_busyWithAgent;
        ClearToolsButton.Visibility = known > 0 ? Visibility.Visible : Visibility.Collapsed;

        RefreshToolList();
    }

    private void RefreshToolList()
    {
        ToolList.Children.Clear();
        var permissions = SelectedPermissions();
        var status = SelectedStatus;

        if (permissions is null || permissions.KnownTools.Count == 0)
        {
            ToolList.Children.Add(new TextBlock
            {
                Style = (Style)FindResource("Glass.Caption"),
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 620,
                HorizontalAlignment = HorizontalAlignment.Left,
                Text = status?.IsUsable == true
                    ? "Aucun outil connu pour ce connecteur. « Découvrir les outils » interroge Claude Code une fois pour établir la liste."
                    : "Ce connecteur n'est pas utilisable en l'état : ses outils ne peuvent pas être découverts.",
            });
            return;
        }

        foreach (var tool in permissions.KnownTools)
            ToolList.Children.Add(BuildToolRow(permissions, tool));
    }

    private UIElement BuildToolRow(McpServerPermissions server, McpKnownTool tool)
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        labels.Children.Add(new TextBlock
        {
            Text = ActionService.ShortName(tool.Name),
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        if (tool.Description.Length > 0)
        {
            labels.Children.Add(new TextBlock
            {
                Style = (Style)FindResource("Glass.Caption"),
                Text = tool.Description,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 2, 0, 0),
            });
        }
        Grid.SetColumn(labels, 0);
        row.Children.Add(labels);

        var track = new Glass.SquircleBorder { Style = (Style)FindResource("Glass.SegmentTrack") };
        var segments = new StackPanel { Orientation = Orientation.Horizontal };
        string group = "McpTool_" + tool.Name;
        foreach (var (label, mode) in new[] { ("Aucun", 0), ("Lecture", 1), ("Écriture", 2) })
        {
            bool selected = mode switch
            {
                1 => server.ReadTools.Contains(tool.Name),
                2 => server.WriteTools.Contains(tool.Name),
                _ => !server.ReadTools.Contains(tool.Name) && !server.WriteTools.Contains(tool.Name),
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
            System.Windows.Automation.AutomationProperties.SetName(
                segment, $"{ActionService.ShortName(tool.Name)} : {label}");
            int captured = mode;
            segment.Checked += (_, _) => SetToolMode(server, tool.Name, captured);
            segments.Children.Add(segment);
        }
        track.Child = segments;
        Grid.SetColumn(track, 1);
        row.Children.Add(track);
        return row;
    }

    private void SetToolMode(McpServerPermissions server, string toolName, int mode)
    {
        if (_initializing) return;

        bool wasRead = server.ReadTools.Contains(toolName);
        bool wasWrite = server.WriteTools.Contains(toolName);
        int current = wasWrite ? 2 : wasRead ? 1 : 0;
        // Annexe D 82 : un changement d'état qui n'en est pas un ne sauvegarde pas.
        if (current == mode) return;

        server.ReadTools.Remove(toolName);
        server.WriteTools.Remove(toolName);
        if (mode == 1) server.ReadTools.Add(toolName);
        else if (mode == 2) server.WriteTools.Add(toolName);

        // Autoriser un outil peut rendre la fonctionnalité activable (ou la retirer) :
        // la légende de l'interrupteur doit suivre.
        Save();
        RefreshActionsUi();
    }

    private void OnActionsEnabledChanged(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        bool enabled = ActionsEnabledBox.IsChecked == true;
        if (_settings.Current.Actions.Enabled == enabled) return;

        _settings.Current.Actions.Enabled = enabled;
        _log.Info(enabled ? "Actions activées." : "Actions désactivées.");
        Save();
        RefreshActionsUi();
    }

    /// <summary>§7.14.3 — restitue `claude mcp list`. Aucun modèle n'est appelé : c'est
    /// une sous-commande locale, et elle est donc gratuite.</summary>
    private async void OnRefreshServersClick(object sender, RoutedEventArgs e)
        => await RefreshServersAsync(announce: true);

    private async Task RefreshServersAsync(bool announce)
    {
        if (_busyWithAgent) return;
        _actions.Agent.Rescan();

        if (!_actions.Agent.IsInstalled)
        {
            _agentServers = Array.Empty<McpServerStatus>();
            _selectedServer = null;
            if (announce) ActionsStatus.Text = "Claude Code est introuvable sur ce poste.";
            RefreshActionsUi();
            return;
        }

        _busyWithAgent = true;
        RefreshServerEditor();
        RefreshServersButton.IsEnabled = false;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            // Les connecteurs UTILISABLES d'abord (tri stable : l'ordre de Claude Code
            // est conservé à l'intérieur de chaque groupe). Sans cela, la sélection par
            // défaut et le regard tombent sur un serveur à authentifier, et l'onglet
            // paraît mort alors que trois connecteurs marchent — constaté au test.
            _agentServers = (await _actions.Agent.ListServersAsync(cts.Token))
                .OrderByDescending(s => s.IsUsable)
                .ToList();
        }
        catch (Exception ex)
        {
            _log.Error("Actions : échec de la liste des connecteurs", ex);
            _agentServers = Array.Empty<McpServerStatus>();
        }
        finally
        {
            _busyWithAgent = false;
            RefreshServersButton.IsEnabled = true;
        }

        // Un connecteur retiré dans Claude Code ne doit pas rester sélectionné.
        if (_selectedServer is not null && _agentServers.All(s => s.Name != _selectedServer))
            _selectedServer = null;
        _selectedServer ??= _agentServers.FirstOrDefault(s => s.IsUsable)?.Name
                            ?? _agentServers.FirstOrDefault()?.Name;

        if (announce)
        {
            int usable = _agentServers.Count(s => s.IsUsable);
            ActionsStatus.Text = _agentServers.Count == 0
                ? "Aucun connecteur n'est configuré dans Claude Code."
                : $"{_agentServers.Count} connecteur(s) vu(s), {usable} utilisable(s).";
        }
        RefreshActionsUi();
    }

    /// <summary>
    /// §7.14.3 — les outils d'un connecteur ne sont énumérables ni par `claude mcp list`
    /// ni par l'événement `init` : ils sont chargés à la demande. Cet appel les fait
    /// énumérer par le modèle, avec pour seul outil autorisé le chargeur de schémas —
    /// donc sans effet de bord possible.
    /// </summary>
    private async void OnDiscoverToolsClick(object sender, RoutedEventArgs e)
    {
        var status = SelectedStatus;
        if (status is null || _busyWithAgent) return;

        _busyWithAgent = true;
        DiscoverToolsButton.IsEnabled = false;
        ClearToolsButton.IsEnabled = false;
        ActionsStatus.Text = $"Découverte des outils de « {status.Name} »…";
        try
        {
            using var cts = new CancellationTokenSource(
                TimeSpan.FromSeconds(_settings.Current.Actions.TimeoutSeconds + 20));
            var (result, tools, message) = await _actions.DiscoverToolsAsync(status.Name, cts.Token);

            if (result != AgentStatus.Ok)
            {
                ActionsStatus.Text = message ?? "Découverte impossible.";
                return;
            }

            var permissions = SelectedPermissions(create: true)!;
            // Les droits déjà accordés survivent à une redécouverte ; ceux qui portent
            // sur un outil disparu sont retirés, sinon ils autoriseraient un nom que le
            // service n'expose plus.
            var names = tools.Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
            permissions.KnownTools = tools;
            permissions.ReadTools.RemoveAll(t => !names.Contains(t));
            permissions.WriteTools.RemoveAll(t => !names.Contains(t));

            ActionsStatus.Text = tools.Count == 0
                ? $"Aucun outil visible pour « {status.Name} »."
                : $"{tools.Count} outil(s) trouvé(s). Choisissez ceux que vous autorisez.";
            Save();
        }
        catch (Exception ex)
        {
            _log.Error("Actions : échec de la découverte des outils", ex);
            ActionsStatus.Text = "Découverte impossible — voir le journal.";
        }
        finally
        {
            _busyWithAgent = false;
            RefreshActionsUi();
        }
    }

    private void OnClearToolsClick(object sender, RoutedEventArgs e)
    {
        var permissions = SelectedPermissions();
        if (permissions is null) return;

        _settings.Current.Actions.Servers.Remove(permissions);
        // Retirer le dernier outil autorisé peut rendre la fonctionnalité inopérante :
        // Sanitize ne le fait pas à notre place tant que la fenêtre est ouverte.
        if (!_settings.Current.Actions.Servers.Any(s => s.ReadTools.Count > 0 || s.WriteTools.Count > 0))
            _settings.Current.Actions.Enabled = false;
        ActionsStatus.Text = $"Outils et droits retirés pour « {permissions.Name} ».";
        Save();
        ActionsEnabledBox.IsChecked = _settings.Current.Actions.Enabled;
        RefreshActionsUi();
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
            // §13 (audit 29/07, S3) : libellé fixe à l'écran, détail au journal (filtré S2).
            MicTestStatus.Text = "Échec du test micro.";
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
            // §13 (audit 29/07, S3) : libellé fixe à l'écran, détail au journal (filtré S2).
            DownloadStatus.Text = "Échec du téléchargement.";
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
        _power.LevelChanged -= OnPowerLevelChanged;   // §7.16 : le contrôleur survit à la fenêtre
        _power.Saved -= OnPowerSaved;
        GlassEnvironment.Changed -= OnAppearanceChanged;
        base.OnClosed(e);
    }
}
