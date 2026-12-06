﻿﻿// UI/BadgeWindow.xaml.cs — badge flottant (§7).
// Impératif absolu : ne jamais voler le focus (§7.2) — WS_EX_NOACTIVATE +
// WS_EX_TOOLWINDOW, Focusable=False partout, ShowActivated=False, et jamais
// d'appel à Activate()/Focus().
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using VoxLocal.Core;
using VoxLocal.Models;
using VoxLocal.Native;
using VoxLocal.Resources;
using VoxLocal.Services;
using VoxLocal.UI.Glass;

namespace VoxLocal.UI;

public partial class BadgeWindow : Window
{
    private readonly Logger _log;
    private readonly SettingsService _settings;
    private readonly StateMachine _state;
    private readonly AudioCapture _capture;
    private readonly TranscriptionSession _session;

    private readonly DispatcherTimer _meterTimer;   // §7.5 : 15 Hz, priorité Background
    private readonly DispatcherTimer _dotsTimer;    // « … » animé en Processing
    private readonly DispatcherTimer _saveTimer;    // §7.3 : position persistée après 500 ms
    private readonly DispatcherTimer _hideTimer;    // §7.6 : 800 ms de maintien après injection
    private readonly DispatcherTimer _flashTimer;   // §7.13.5 : retrait d'un message bref

    /// <summary>§7.16, lot 22 — optionnel, et en DERNIER dans le constructeur : les tests
    /// de fumée construisent le badge en positionnel.</summary>
    private readonly AiPowerController? _power;

    private int _powerWheelRemainder;
    private int _powerWheelTimestamp;

    private int _dotsPhase;
    private bool _positionApplied;
    private AppState _lastState = AppState.Loading;

    /// <summary>§7.10.13 — prise en main : réduction pendant le déplacement, repousse et
    /// rééchantillonnage du fond au relâchement. Partagé avec les bulles (§7.9.4). Pas de
    /// garde `IsAlive` : le badge est masqué, jamais fermé, et `Reseat` teste déjà
    /// `IsVisible`.</summary>
    private readonly DragLift _lift;

    /// <summary>
    /// §18.3, révision du 14/09/2026 (constat A02) : les libellés du badge sont posés ICI
    /// plutôt que par `{loc:T}` dans le XAML. Le badge est construit AVANT le parcours de
    /// premier lancement — c'est lui qui l'affiche à l'écran ④ (§17.4) —, donc avant que
    /// la langue ne soit choisie. Résolus à la construction, ses quatre libellés restaient
    /// français sous une interface passée en anglais ; résolus ici, ils se réappliquent
    /// quand l'écran ① tranche. Ce n'est pas un rechargement à chaud général (§18.3) :
    /// c'est une surface nommée, mise à jour explicitement.
    /// </summary>
    internal void ApplyLabels()
    {
        Title = Loc.T("Badge_Titre");
        AttachButton.Content = Loc.T("Badge_Image_Joindre_Bouton");
        AttachButton.ToolTip = Loc.T("Badge_Image_Joindre_Infobulle");
        RemoveButton.ToolTip = Loc.T("Badge_Image_Retirer_Infobulle");
        StandbyClose.ToolTip = Loc.T("Badge_Continue_Arreter_Infobulle");
        // Les noms accessibles suivent la même règle : un lecteur d'écran les prononce
        // (§18.5, Annexe D 205).
        AutomationProperties.SetName(Thumb, Loc.T("A11y_Badge_Thumbnail"));
        AutomationProperties.SetName(RemoveButton, Loc.T("A11y_Badge_RemoveImage"));
        AutomationProperties.SetName(StandbyClose, Loc.T("Badge_Continue_Arreter_Infobulle"));
    }

    public BadgeWindow(
        Logger log,
        SettingsService settings,
        StateMachine state,
        AudioCapture capture,
        TranscriptionSession session,
        AiPowerController? power = null)
    {
        InitializeComponent();
        ApplyLabels();
        _log = log;
        _settings = settings;
        _state = state;
        _capture = capture;
        _session = session;
        _power = power;
        _lift = new DragLift(this, Plane, PlaneScale, Root, Aura);

        ApplyAppearanceSettings();

        _meterTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(1000.0 / 15.0),
        };
        _meterTimer.Tick += (_, _) =>
        {
            double level = Math.Min(1.0, _capture.RmsLevel * 3.0);
            Meter.Level = level;
            // §7.11.3 : la même mesure alimente l'aura. Le halo respire donc au rythme
            // de la voix RÉELLE — c'est le seul endroit de l'interface où une donnée
            // du pipeline audio pilote directement la lumière.
            Aura.Level = level;
        };

        _dotsTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _dotsTimer.Tick += (_, _) =>
        {
            // §7.11.6 : AUCUN UpdateTextWidth ici. La largeur est figée une fois pour
            // toutes sur l'état à trois points par StartWaiting ; la recalculer à chaque
            // battement redimensionnait la capsule trois fois par seconde.
            DotsRun.Text = " " + new string('.', (_dotsPhase++ % 3) + 1);
        };

        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            _settings.Current.Badge.Left = Left;
            _settings.Current.Badge.Top = Top;
            _settings.Save();
        };

        _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
        _hideTimer.Tick += (_, _) => HideBadge();

        _flashTimer = new DispatcherTimer();
        _flashTimer.Tick += (_, _) => ClearActivity();

        _state.StateChanged += OnStateChanged;
        _session.PartialTextChanged += OnPartialText;
        _session.AccumulatedTextChanged += OnAccumulatedText;
        _session.SessionEnded += OnSessionEnded;

        Loaded += (_, _) => ApplyPositionOnce();
    }

    /// <summary>§7.2 a) : styles étendus — le badge ne peut pas être activé et
    /// n'apparaît pas dans Alt+Tab.</summary>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Win32.MakeNoActivateToolWindow(new WindowInteropHelper(this).Handle);
    }

    /// <summary>Réapplique opacité, taille de texte et visibilité (§9.4) — appelé par la fenêtre de paramètres.</summary>
    public void RefreshAppearance()
    {
        ApplyAppearanceSettings();
        if (!_settings.Current.Badge.Enabled && IsVisible)
            HideBadge();
    }

    /// <summary>§9.4 : « Réinitialiser la position » — retour au défaut (§7.4). Rend le
    /// résultat de l'écriture : le geste part de la fenêtre de paramètres, qui l'annonce
    /// (§9.7, constat C-3).</summary>
    public PersistResult ResetPosition()
    {
        _settings.Current.Badge.Left = null;
        _settings.Current.Badge.Top = null;
        var write = _settings.Save();
        _positionApplied = false;
        if (IsLoaded)
            ApplyPositionOnce();
        return write;
    }

    private void ApplyAppearanceSettings()
    {
        var badge = _settings.Current.Badge;
        // Règle 11.6 : l'opacité du matériau reste un réglage utilisateur explicite
        // (§9.4). Elle pilote toute la pile de couches, pas seulement le fond.
        Root.MaterialOpacity = Math.Clamp(badge.Opacity, 0.60, 1.00);
        BadgeText.FontSize = SettingsBounds.BadgeFontSize(badge.TextSize);
    }

    /// <summary>§7.4 : position sauvegardée si toujours visible sur un écran
    /// (EnumDisplayMonitors, en pixels physiques), sinon défaut : centré,
    /// 120 px au-dessus du bas de l'écran principal.</summary>
    private void ApplyPositionOnce()
    {
        if (_positionApplied) return;
        _positionApplied = true;

        // SizeToContent : Height vaut NaN tant que la fenêtre n'a pas été mesurée.
        double width = ActualWidth > 0 ? ActualWidth : MinWidth;
        double height = ActualHeight > 0 ? ActualHeight : 66;

        var badge = _settings.Current.Badge;
        if (badge.Left is double left && badge.Top is double top)
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            if (MonitorInfo.IsVisible(left * dpi.DpiScaleX, top * dpi.DpiScaleY,
                    width * dpi.DpiScaleX, height * dpi.DpiScaleY))
            {
                Left = left;
                Top = top;
                return;
            }
            _log.Info("Position du badge hors de tout écran — repositionnement par défaut (§7.4).");
        }

        var workArea = SystemParameters.WorkArea;
        Left = workArea.Left + (workArea.Width - width) / 2;
        Top = workArea.Bottom - height - 120;
    }

    // ─── Déplacement (§7.3) ──────────────────────────────────────────────────

    private void OnDragStart(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed) return;
        // Règle 2.6 : le matériau s'illumine de l'intérieur, depuis le point de contact.
        Root.Illuminate(e.GetPosition(Root));

        // §7.10.13 : la capsule se réduit DANS la main, autour du point saisi. Le badge
        // se prend n'importe où, donc l'origine varie réellement d'un geste à l'autre.
        // À poser avant `DragMove()`, qui bloque le temps de la boucle modale de Windows.
        _lift.Grab(e.GetPosition(Plane));
        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            // bouton relâché pendant l'appel
        }
        _saveTimer.Stop();
        _saveTimer.Start();
        // Repousse ET rééchantillonnage du fond, dans cet ordre (§7.10.13, point 4).
        _lift.Release();
    }

    // ─── États visuels (§7.5) ────────────────────────────────────────────────

    private void OnStateChanged(object? sender, AppStateChangedEventArgs e)
        => Dispatcher.BeginInvoke(new Action(() => HandleState(e.To)));

    /// <summary>
    /// §7.11.3 — une dictée d'instruction le DIT, elle ne se contente pas de le colorer :
    /// la règle 7.6 interdit à la couleur de porter seule une information. C'est le seul
    /// moment de la séquence où le libellé ne l'annonçait pas déjà — partout ailleurs, le
    /// bandeau de la bulle ou le libellé d'activité s'en chargent.
    ///
    /// <para>« À l'écoute… » emprunte la clé de l'aperçu des Paramètres (§9.4) : cet aperçu
    /// imite ce libellé-ci, et les deux doivent rester le même texte (Annexe D 205).</para>
    /// </summary>
    private string ListeningLabel => _session.IsContinuous
        ? Loc.T("Badge_Standby")   // §7.19.3 : la veille continue se nomme — et reste calme
        : _session.IsInstruction ? Loc.T("Badge_SayInstruction") : Loc.T("Param_Apparence_Apercu_Ecoute");

    private void HandleState(AppState state)
    {
        // §7.19.3 : la veille continue peut durer des HEURES — aucune horloge (leçon
        // Annexe D 116) : ni liquide, ni curseur, ni impulsion, ni aura. Tout revient
        // dès Speaking.
        bool standby = state == AppState.Listening && _session.IsContinuous;
        // §7.10.9 : l'ondulation entretenue n'existe que pendant l'écoute et la
        // parole ; les branches concernées la réactivent juste après.
        bool live = (state is AppState.Listening or AppState.Speaking) && !standby;
        if (!live) Root.SetLiquid(false);
        SetCaret(live);   // §7.5
        ApplyStandbyLook(standby);   // §7.19.3 : habit de veille posé/retiré à CHAQUE état

        switch (state)
        {
            case AppState.Loading:
            case AppState.Idle:
                StopListeningPulse();
                // §7.11.3 : au repos, aucune énergie — donc aucune horloge à 30 Hz.
                // L'aura suit strictement la règle 12.4 : rien ne s'anime hors action.
                // Exception : l'impulsion de succès lancée en Injecting doit pouvoir
                // finir de se dissiper pendant les ~900 ms de maintien du badge (§7.6).
                if (!(state == AppState.Idle && _lastState == AppState.Injecting)) StopAura();
                _meterTimer.Stop();
                Meter.Visibility = Visibility.Collapsed;
                StopWaiting();
                EndLiveWidth();   // §7.5 : retour à l'ajustement au contenu
                if (state == AppState.Idle &&
                    (_lastState == AppState.Injecting || _lastState == AppState.Processing))
                {
                    // §7.6 : après l'injection, le texte final reste visible ~800 ms
                    _hideTimer.Stop();
                    _hideTimer.Start();
                }
                else
                {
                    HideBadge();
                }
                break;

            case AppState.Listening:
                _hideTimer.Stop();
                SetDot("Glass.State.Listening");
                if (standby)
                {
                    // §7.19.3 : badge CALME en veille — pastille statique, rien ne bat.
                    StopListeningPulse();
                    StopAura();
                }
                else
                {
                    // §7.10.9 : pendant la dictée le badge est VIVANT — son contour ondule
                    // en continu. Coupé partout ailleurs (coût d'un rendu à 30 Hz).
                    Root.SetLiquid(true, 1.3);
                    SetAura(_session.IsInstruction
                        ? GlassTheme.AuraActionListening : GlassTheme.AuraListening);
                    StartListeningPulse();
                }
                _meterTimer.Stop();
                Meter.Visibility = Visibility.Collapsed;
                StopWaiting();
                HeadRun.Text = "";
                AccumRun.Text = "";
                PartialRun.Text = ListeningLabel;
                if (standby)
                {
                    // §7.19.3 (recette) : la capsule de veille s'ajuste EXACTEMENT au
                    // libellé — pas de palier §7.5, rien ne grandira tant qu'on se tait.
                    EndLiveWidth();
                }
                else
                {
                    BeginLiveWidth();
                    UpdateTextWidth(ListeningLabel);
                }
                ShowBadge();
                break;

            case AppState.Speaking:
                _hideTimer.Stop();
                StopListeningPulse();
                SetDot("Glass.State.Speaking");
                Root.SetLiquid(true, 1.8);   // la parole agite un peu plus la surface
                SetAura(_session.IsInstruction
                    ? GlassTheme.AuraActionSpeaking : GlassTheme.AuraSpeaking);
                if (PartialRun.Text == ListeningLabel)
                    PartialRun.Text = "";
                // §7.5 : plus d'ouverture d'un bloc ici — la capsule suit désormais le
                // texte par paliers (UpdateTextWidth), donc elle part étroite et grandit.
                Meter.Visibility = Visibility.Visible;
                _meterTimer.Start();
                ShowBadge();
                break;

            case AppState.Processing:
                StopListeningPulse();
                SetDot("Glass.State.Processing");
                // §7.11.3 : le décodage est le seul moment où la machine « pense ».
                // Cycle complet des teintes, plus vif et plus rapide — c'est là que
                // l'emprunt à Neural Expressive est le plus littéral, et le plus utile :
                // l'attente devient lisible sans barre de progression.
                SetAura(_session.IsInstruction
                    ? GlassTheme.AuraAction : GlassTheme.AuraThinking);
                Aura.Level = 0;
                _meterTimer.Stop();                        // §7.5 : arrêt immédiat du vumètre
                Meter.Visibility = Visibility.Collapsed;
                StartWaiting(HeadRun.Text + AccumRun.Text + PartialRun.Text);
                ShowBadge();
                break;

            case AppState.Injecting:
                SetDot("Glass.State.Success");
                // Le texte part vers l'application cible : une impulsion verte qui se
                // dissipe pendant le maintien de 900 ms (§7.6).
                BurstAura(GlassTheme.AuraSuccess, 900);
                StopWaiting();
                break;

            case AppState.Error:
                StopListeningPulse();
                SetDot("Glass.State.Error");
                SetAura(GlassTheme.AuraError);
                _meterTimer.Stop();
                Meter.Visibility = Visibility.Collapsed;
                StopWaiting();
                EndLiveWidth();   // un message d'erreur a sa propre longueur
                HeadRun.Text = "";
                AccumRun.Text = "";
                // §18.2 : la raison de transition est un diagnostic en français (« aucun
                // micro », un nom de type d'exception), pas un texte d'écran. Chaque cause
                // qui parle à l'utilisateur le dit déjà ailleurs, dans sa langue :
                // notification (micro, modèle, fin de session, dictée d'un agent MCP), écran
                // du parcours, onglet Avancé. Seule l'exception non gérée du Dispatcher n'a
                // rien d'autre, et son
                // nom de type n'expliquait rien : il reste au journal. Le badge s'en tient au
                // libellé du catalogue (Annexe D 205).
                PartialRun.Text = Loc.T("Badge_Error");
                ShowBadge();
                break;
        }
        _lastState = state;

        // §7.14.6 — RESTAURATION. Une action dure 10 à 40 s ; une dictée démarrée
        // pendant ce temps rend le badge à la machine à états, qui le fait disparaître
        // en revenant à Idle. Sans ceci, l'activité en cours disparaîtrait avec elle et
        // l'utilisateur croirait l'action perdue — c'était la limite assumée du §7.13.5.
        if (state == AppState.Idle && _activityLabel is not null)
            RenderActivity();
    }

    /// <summary>
    /// §7.19.3 (révision de recette du 02/09/2026) — l'habit de VEILLE : capsule
    /// AJUSTÉE au libellé (le MinWidth de 204 de la fenêtre est levé — c'était lui,
    /// l'espace perdu à droite), plus PETITE (padding et corps de texte réduits), et
    /// un dégradé STATIQUE pour qu'elle ne soit pas triste : une teinte ambrée d'un
    /// souffle (0x16 d'alpha, très sous le plafond achromatique de 0x2E du §7.11.4)
    /// et une lueur figée posée près de la pastille. Tout est propriété écrite une
    /// fois — AUCUNE horloge (leçon Annexe D 116). Le BeginAnimation(null) libère
    /// GlowProperty d'un éventuel Illuminate (clic) dont le HoldEnd écraserait la
    /// valeur locale. Restauré à l'identique dès qu'on quitte la veille.
    /// </summary>
    private void ApplyStandbyLook(bool standby)
    {
        MinWidth = standby ? 0 : 204;
        Root.Padding = standby ? new Thickness(14, 7, 14, 7) : new Thickness(18, 11, 18, 11);
        BadgeText.FontSize = standby ? 12.5 : 14;
        Root.Tint = standby
            ? Color.FromArgb(0x16, 0xF5, 0xA5, 0x24)   // l'ambre de Glass.State.Listening
            : Colors.Transparent;
        Root.BeginAnimation(GlassSurface.GlowProperty, null);
        Root.Glow = standby ? 0.45 : 0.0;
        Root.GlowOrigin = standby ? new Point(22, 8) : new Point(double.NaN, double.NaN);
        // §7.19.3 (troisième retouche) : la croix de veille — en filigrane, pleine au
        // survol (OnPillMouseEnter/Leave). Réarmée à 0,35 à chaque pose de l'habit.
        StandbyClose.Visibility = standby ? Visibility.Visible : Visibility.Collapsed;
        StandbyClose.Opacity = 0.35;
    }

    /// <summary>§7.19.3 — un clic sur la croix de veille demande le désarmement de la
    /// dictée continue. Le badge ne connaît pas App : il lève, App décide (même chemin
    /// que Ctrl + é).</summary>
    public event Action? StandbyCloseRequested;

    private void OnStandbyCloseClick(object sender, RoutedEventArgs e)
        => StandbyCloseRequested?.Invoke();

    private void OnPillMouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (StandbyClose.Visibility == Visibility.Visible) StandbyClose.Opacity = 1.0;
    }

    private void OnPillMouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (StandbyClose.Visibility == Visibility.Visible) StandbyClose.Opacity = 0.35;
    }

    // ─── Puissance de l'IA à la molette (§7.16.5) ────────────────────────────
    // TROISIÈME canal, sans état, purement visuel. Passer par ShowActivity /
    // FlashActivity aurait trois conséquences, toutes vérifiées dans ce fichier :
    //   • RenderActivity vide HeadRun/AccumRun et écrit dans PartialRun — il EFFACERAIT
    //     le transcript à l'écran pendant une dictée ;
    //   • ShowActivity mémorise `_activityLabel` MÊME sous dictée, et HandleState le
    //     restaure au retour à Idle : un « Puissance 4/5 » survivrait à la dictée et se
    //     rallumerait après elle ;
    //   • ClearActivity masque le badge — régler la puissance le ferait disparaître.
    // D'où : on ne touche ni à `_activityLabel`, ni aux points animés, ni à l'aura.
    //
    // LIMITE ASSUMÉE (§7.16.5) : au repos le badge est `Visibility.Hidden` (HideBadge), et
    // une fenêtre masquée ne reçoit aucune entrée souris. Le geste n'existe donc ici que
    // lorsque le badge est DÉJÀ à l'écran. Le rallumer exigerait un hook souris global,
    // qui intercepterait toute molette du bureau — hors de question. Le badge est une
    // surface de bonus : la bulle et les Paramètres sont les surfaces réelles.

    private void OnRootWheel(object sender, MouseWheelEventArgs e)
    {
        // §7.12.1 : muet ET non consommé quand l'IA n'est pas configurée.
        if (_power is null || !_power.IsAvailable) return;
        // §7.16.4 : Ctrl+Alt, comme sur les bulles et comme dans le hook global. Le badge
        // n'a rien à défiler, mais le geste doit être LE MÊME partout — un modificateur qui
        // ne vaudrait qu'à un endroit ne serait pas un modificateur, ce serait un piège.
        const ModifierKeys required = ModifierKeys.Control | ModifierKeys.Alt;
        if ((Keyboard.Modifiers & required) != required) return;
        e.Handled = true;

        // Pendant une dictée, le badge appartient au transcript : y écrire serait le
        // recouvrir. Le refus se journalise — un geste sans effet est indiscernable
        // d'une panne (§13).
        if (IsDictationLive)
        {
            _log.Info("§7.16 : réglage de puissance refusé — dictée en cours.");
            return;
        }

        var resume = unchecked(e.Timestamp - _powerWheelTimestamp) > 500;
        _powerWheelTimestamp = e.Timestamp;
        var (notches, remainder) = WheelNotch.Accumulate(_powerWheelRemainder, e.Delta, resume);
        _powerWheelRemainder = remainder;
        if (notches == 0) return;

        if (!_power.TryStep(notches, "badge", out var rung)) return;   // butée
        // §7.16.5 : la bulle dédiée. Le badge ne change ni de contenu ni de LARGEUR —
        // c'est ce qui rend le geste gratuit ici (§7.5).
        PowerHudWindow.Display(rung);

        // §7.6 : PROLONGER le maintien, jamais l'ARMER. `_hideTimer` n'est démarré que
        // dans la branche Idle de HandleState ; le lancer ici masquerait le badge dans un
        // état où il doit rester.
        if (_hideTimer.IsEnabled) { _hideTimer.Stop(); _hideTimer.Start(); }
    }

    // ─── Activité hors dictée (§7.13.5, §7.14.6) ─────────────────────────────
    // Canal PARALLÈLE à la machine à états. Pendant un appel réseau (retouche de la
    // sélection, §7.13), l'état est Idle : le badge serait invisible et rien ne dirait
    // que l'application travaille. Les trois échappatoires tentantes sont interdites —
    // passer par Processing (transition refusée depuis Idle, §4.3), passer par Error
    // (retour auto à Idle après 3 s + sons de fin : un appel réseau sonnerait comme
    // une fin de dictée), ou élargir le tableau des transitions.

    private string? _activityLabel;
    private string _activityColorKey = "Glass.State.Processing";

    /// <summary>La dictée gagne toujours le badge (§7.13.5) : tant qu'une session est
    /// en cours, l'activité est mémorisée mais n'affiche rien.</summary>
    private bool IsDictationLive =>
        _state.State is AppState.Listening or AppState.Speaking
                     or AppState.Processing or AppState.Injecting;

    /// <summary>§7.13.5 : affiche un libellé d'activité (« Retouche… ») sans toucher à
    /// la machine à états. Idempotent — rappeler avec un autre libellé le remplace.</summary>
    public void ShowActivity(string label, string colorKey = "Glass.State.Processing")
    {
        _activityLabel = label;
        _activityColorKey = colorKey;
        if (IsDictationLive) return;
        RenderActivity();
    }

    /// <summary>
    /// §7.14.6 : fait suivre le libellé à l'étape en cours (« Préparation… », « En attente
    /// de confirmation », « Exécution… ») SANS repasser par <see cref="ShowActivity"/>.
    /// La distinction compte : <c>ShowActivity</c> rallume un badge éteint, ce qui
    /// ramènerait à l'écran une activité que l'utilisateur vient de voir disparaître ; ici
    /// on ne fait que réétiqueter ce qui est déjà affiché.
    /// </summary>
    public void UpdateActivity(string label)
    {
        if (_activityLabel is null) return;   // aucune activité en cours : rien à suivre
        _activityLabel = label;
        if (IsDictationLive) return;          // la dictée garde le badge (§7.13.5)
        PartialRun.Text = label;
        // §7.11.6 : en mode REPLI, la largeur a été figée sur l'ancien libellé — le
        // nouveau (« Exécution… » après « Préparation… ») n'est pas de la même longueur.
        // Sous battement de halo il n'y a rien à refiger : la capsule suit son contenu.
        if (_dotsTimer.IsEnabled) UpdateTextWidth(label + DotsWidest);
    }

    /// <summary>
    /// §7.13.5 : message bref, montré puis retiré tout seul. Sert aux REFUS d'un
    /// raccourci — « aucun texte sélectionné », « pas dans un terminal ».
    ///
    /// Une notification système ne convient pas à ce cas : elle est reléguée dans un
    /// coin, parfois muette selon les réglages Windows, et l'utilisateur qui vient de
    /// presser une touche regarde son texte, pas sa zone de notification. Vécu au test
    /// terrain du 26/07 : trois appuis sans sélection, trois refus corrects, et
    /// l'impression que le raccourci ne marchait pas.
    /// </summary>
    public void FlashActivity(string label, string colorKey = "Glass.State.Error", int milliseconds = 2200)
    {
        ShowActivity(label, colorKey);
        // Un refus ne « travaille » pas : ni points animés, ni battement du halo.
        // §7.11.6 — ce `StopWaiting` doit venir APRÈS `ShowActivity`, qui vient d'appeler
        // `RenderActivity`, donc `StartWaiting` : c'est un défaire, pas une précaution.
        StopWaiting();
        _flashTimer.Stop();
        _flashTimer.Interval = TimeSpan.FromMilliseconds(milliseconds);
        _flashTimer.Start();
    }

    /// <summary>Fin de l'activité : le badge disparaît, sauf si une dictée l'occupe
    /// (elle le fera disparaître elle-même en revenant à Idle).</summary>
    public void ClearActivity()
    {
        _activityLabel = null;
        _flashTimer.Stop();
        StopWaiting();
        RefreshBrand();   // §7.18.11 : plus d'activité, plus de marque
        if (IsDictationLive) return;
        HideBadge();
    }

    /// <summary>§7.13.5, B7 — sonde de test : le minuteur du message bref doit être
    /// arrêté par <see cref="OnClosed"/>. Interne, jamais consultée par le produit.</summary>
    internal bool IsFlashTimerRunning => _flashTimer.IsEnabled;

    private void RenderActivity()
    {
        if (_activityLabel is null) return;
        _hideTimer.Stop();
        StopListeningPulse();
        _meterTimer.Stop();
        Meter.Visibility = Visibility.Collapsed;
        EndLiveWidth();                       // §7.5 : le libellé a sa propre longueur
        HeadRun.Text = "";
        AccumRun.Text = "";
        PartialRun.Text = _activityLabel;
        SetDot(_activityColorKey);
        // §7.11.3 : même vocabulaire que le décodage — c'est la même chose du point de
        // vue de l'utilisateur, une attente pendant que la machine travaille. Sur la roue
        // des ACTIONS, celle-là : ce canal ne sert QU'aux §7.12, §7.13 et §7.14, jamais à
        // une dictée. La séquence garde donc une seule teinte du début à la fin.
        SetAura(GlassTheme.AuraAction);
        Aura.Level = 0;
        StartWaiting(_activityLabel);
        ShowBadge();
    }

    // ─── Textes (§5.5, §5.6) ─────────────────────────────────────────────────

    private void OnPartialText(string accumulated, string partial)
        => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!_session.IsActive) return;
            SetLiveText(accumulated.Length > 0 ? accumulated + " " : "", partial);
        }));

    private void OnAccumulatedText(string accumulated)
        => Dispatcher.BeginInvoke(new Action(() => SetLiveText(accumulated, "")));

    /// <summary>
    /// §7.5 : légende de dictée, rognée PAR LA TÊTE.
    ///
    /// L'ellipse était jusqu'ici en fin de ligne (`TextTrimming`), ce qui est
    /// exactement l'inverse de ce qu'il faut en direct : on gardait le début d'une
    /// phrase déjà dite et on masquait les mots qui viennent d'être prononcés. La
    /// maquette garde la QUEUE, avec « … » devant — on lit ce qu'on vient de dire.
    ///
    /// La coupe est reportée au premier espace pour ne jamais commencer au milieu
    /// d'un mot, et la césure traverse les deux Runs (texte acquis en foncé, texte
    /// provisoire en gris) : il faut donc rogner d'abord dans l'acquis.
    /// </summary>
    private void SetLiveText(string accumulated, string partial)
    {
        // Budget accordé à la LARGEUR FIXE de la zone de texte (LiveWidth) : 38
        // caractères à 14 px tiennent dans 280 unités avec de la marge. Le tenir un
        // cran en dessous est essentiel — si la légende dépassait, `TextTrimming`
        // couperait la FIN, c'est-à-dire exactement les mots qu'on vient de dire et
        // que le rognage par la tête sert à préserver.
        const int MaxChars = 38;

        int excess = accumulated.Length + partial.Length - MaxChars;
        if (excess <= 0)
        {
            HeadRun.Text = "";
            AccumRun.Text = accumulated;
            PartialRun.Text = partial;
            UpdateTextWidth(accumulated + partial + DotsRun.Text);
            return;
        }

        string accum, part;
        if (excess >= accumulated.Length)
        {
            accum = "";
            part = partial[Math.Min(partial.Length, excess - accumulated.Length)..];
            int space = part.IndexOf(' ');
            if (space >= 0 && space < 12) part = part[(space + 1)..];
        }
        else
        {
            accum = accumulated[excess..];
            int space = accum.IndexOf(' ');
            if (space >= 0 && space < 12) accum = accum[(space + 1)..];
            part = partial;
        }

        HeadRun.Text = "… ";
        AccumRun.Text = accum;
        PartialRun.Text = part;
        UpdateTextWidth("… " + accum + part + DotsRun.Text);
    }

    private void OnSessionEnded(SessionResult result)
        => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (result.Cancelled || result.Text.Length == 0) return;
            // §7.5 : transition provisoire → final (gris → foncé) sur 150 ms
            SetLiveText(result.Text, "");
            DotsRun.Text = "";
            var pop = new DoubleAnimation(0.55, 1.0, TimeSpan.FromMilliseconds(180))
            {
                EasingFunction = SpringEase.Morph(0.18),
            };
            BadgeText.BeginAnimation(OpacityProperty, pop);
        }));

    // ─── Apparition / disparition (§7.6, §7.10.5) ────────────────────────────

    private void ShowBadge()
    {
        if (!_settings.Current.Badge.Enabled) return;
        _hideTimer.Stop();

        bool materializing = !IsVisible || Opacity < 0.05;
        if (!IsVisible) Show();

        // §7.10.8 : échantillonner AVANT de monter l'opacité — la fenêtre est encore
        // entièrement transparente, elle ne contribue donc pas à l'écran et ne se
        // photographie pas elle-même. C'est ce qui évite tout clignotement.
        if (materializing)
        {
            UpdateLayout();
            Root.RefreshBackdrop();
        }

        // Règle 2.7 : l'apparition passe par l'amplitude de RÉFRACTION et l'échelle,
        // pas par un fondu. L'opacité de la fenêtre reste indispensable (une fenêtre
        // à couches n'existe pas à opacité 0) mais elle est expédiée en 110 ms —
        // ce que l'œil lit, c'est le biseau qui se forme et la surface qui s'installe.
        BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(110)));
        if (!materializing) return;

        Root.Materialize();
        Root.Ripple(2.0, 1400);   // §7.10.9 : la surface se pose en ondulant
        GlassScale.Animate(RootScale, 0.94, 1.0, 380);
    }

    // Le rééchantillonnage après déplacement (« le verre se repose à son nouvel
    // emplacement ») vivait ici, mot pour mot identique à celui de la bulle. Il est
    // porté par `DragLift.Release` depuis la v1.8 (§7.10.13), qui l'ordonnance dans la
    // repousse au lieu de le jouer après coup — c'est ce qui supprime le clignotement.

    private void HideBadge()
    {
        _hideTimer.Stop();
        StopAura();   // §7.11 : rien ne tourne à 30 Hz derrière un badge invisible
        var fade = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(220));
        fade.Completed += (_, _) =>
        {
            if (Opacity < 0.05) Visibility = Visibility.Hidden;
        };
        BeginAnimation(OpacityProperty, fade);
        GlassScale.Animate(RootScale, null, 0.97, 220);
    }

    // §7.5 — largeur de la zone de texte pendant une session.
    private const double RestWidth = 96;        // « À l'écoute… »
    private const double MaxTextWidth = 268;    // borne haute, alignée sur le rognage
    private const double WidthStep = 20;        // granularité de la croissance

    private bool _liveWidth;
    private double _widthTarget = -1;

    /// <summary>
    /// La capsule suit le texte, mais PAR PALIERS.
    ///
    /// Deux écueils opposés, tous deux constatés à l'écran :
    /// • laisser `SizeToContent` suivre le texte redimensionne la fenêtre à CHAQUE
    ///   mot — chaque redimensionnement reconstruit la pile optique, refait le flou de
    ///   l'aura et déborde de l'image de fond échantillonnée (saccades + arête
    ///   verticale dans la capsule). Mesuré : 562 ms de CPU sur 6 s ;
    /// • figer la largeur pour toute la session donne une capsule pleine largeur avec
    ///   trois mots dedans dès la première syllabe : la croissance ne se lit plus.
    ///
    /// D'où le compromis : la cible est la largeur RÉELLE du texte, arrondie au palier
    /// supérieur de 20 unités, et l'on n'anime que lorsqu'on change de palier. Une
    /// dictée typique déclenche ainsi une dizaine de transitions au lieu d'une par mot,
    /// et la croissance reste continue à l'œil puisque chaque palier est animé.
    /// </summary>
    private void UpdateTextWidth(string text)
    {
        if (!_liveWidth) return;

        // FormattedText plutôt que Measure() : mesurer un élément de l'arbre hors
        // passe de layout laisse un état de mesure incohérent derrière soi.
        var typeface = new Typeface(BadgeText.FontFamily, BadgeText.FontStyle,
            BadgeText.FontWeight, BadgeText.FontStretch);
        var formatted = new FormattedText(text, System.Globalization.CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight, typeface, BadgeText.FontSize, Brushes.Black,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);

        double needed = formatted.Width + 8;   // caret + respiration
        double target = Math.Clamp(Math.Ceiling(needed / WidthStep) * WidthStep,
            RestWidth, MaxTextWidth);
        if (Math.Abs(target - _widthTarget) < 0.5) return;
        _widthTarget = target;

        if (!GlassEnvironment.AllowMotion)
        {
            TextArea.BeginAnimation(WidthProperty, null);
            TextArea.Width = target;
            return;
        }

        // Détente et non ressort : un ressort sur une taille de fenêtre dépasse la
        // cible et provoque une série de redimensionnements pour rien.
        double from = double.IsNaN(TextArea.Width) ? TextArea.ActualWidth : TextArea.Width;
        TextArea.BeginAnimation(WidthProperty,
            new DoubleAnimation(from, target, TimeSpan.FromMilliseconds(240))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            });
    }

    private void BeginLiveWidth()
    {
        _liveWidth = true;
        _widthTarget = -1;
    }

    /// <summary>Hors session, la capsule reprend l'ajustement au contenu : un message
    /// d'erreur ou le texte final ont leur propre longueur.</summary>
    private void EndLiveWidth()
    {
        _liveWidth = false;
        _widthTarget = -1;
        TextArea.BeginAnimation(WidthProperty, null);
        TextArea.Width = double.NaN;
    }

    // Le ressort d'échelle (règle 10.2) est désormais `GlassScale.Animate` (UI/Glass) —
    // badge, bulle et DragLift partageaient le même corps (audit §2-O1).

    // ─── Aura (§7.11) ────────────────────────────────────────────────────────
    // Les deux couches sont TOUJOURS pilotées ensemble : le halo autour (AuraLayer)
    // et le balayage à travers (GlassSurface). Allumer l'une sans l'autre donne soit
    // un néon collé sur un objet mort, soit une lueur interne sans rayonnement.

    private void SetAura(GlassTheme.AuraPalette palette)
    {
        Aura.SetPalette(palette.Colors);
        Aura.Speed = palette.Speed;
        Aura.SetPulsing(palette.Waiting);   // §7.11.6
        Aura.Glow(palette.Energy);
        Root.SetAura(palette.Primary, palette.Secondary, palette.Energy, palette.Speed);
    }

    private void BurstAura(GlassTheme.AuraPalette palette, double milliseconds = 1400)
    {
        Aura.SetPalette(palette.Colors);
        Aura.Speed = palette.Speed;
        Aura.Level = 0;
        Aura.Burst(palette.Energy, milliseconds);
        Root.BurstAura(palette.Primary, palette.Secondary, palette.Energy, milliseconds, palette.Speed);
    }

    private void StopAura()
    {
        Aura.Level = 0;
        Aura.Glow(0);
        Root.FadeAura();
    }

    // ─── « La machine travaille » (§7.11.6) ──────────────────────────────────

    /// <summary>L'état le plus large des trois — celui sur lequel la largeur est figée.</summary>
    private const string DotsWidest = " ...";

    /// <summary>
    /// §7.11.6 — deux façons de dire « ça travaille », une seule à la fois.
    ///
    /// Le halo BAT quand il le peut. Les trois points ne sont pas supprimés, ils
    /// deviennent le REPLI : l'aura est désactivable (§7.11.5) et se coupe d'elle-même
    /// en contraste élevé, en transparence réduite et sur GPU faible — or une action
    /// peut durer deux minutes (§7.14.6, une opération mesurée à 112 s), et un badge
    /// parfaitement immobile pendant deux minutes se lit « planté ». C'est la règle 7.6 :
    /// jamais la couleur seule.
    ///
    /// En mouvement réduit, ni l'un ni l'autre — un badge qui clignote est exactement ce
    /// que ce réglage demande de supprimer (règle 11.5, « un créneau est pire que rien »),
    /// et le libellé porte déjà son propre « … ».
    /// </summary>
    private void StartWaiting(string baseText)
    {
        _dotsTimer.Stop();
        DotsRun.Text = "";

        // Le halo bat déjà : `SetAura` l'a armé depuis `AuraPalette.Waiting`, qui est
        // vrai pour les deux palettes d'attente. Rien à ajouter ici tant qu'il est
        // visible — et rien du tout si le mouvement est réduit.
        if (GlassEnvironment.AllowAura || !GlassEnvironment.AllowMotion) return;

        // §7.5, poste de coût nº 1 : la largeur est figée sur l'état LE PLUS LARGE, une
        // seule fois. Sans cela la capsule se redimensionne trois fois par seconde —
        // c'est précisément le défaut qui a motivé ce correctif.
        _dotsPhase = 0;
        DotsRun.Text = DotsWidest;
        BeginLiveWidth();
        UpdateTextWidth(baseText + DotsWidest);
        _dotsTimer.Start();
    }

    private void StopWaiting()
    {
        _dotsTimer.Stop();
        DotsRun.Text = "";
        Aura.SetPulsing(false);
    }

    private void StartListeningPulse()
    {
        var pulse = new DoubleAnimation(1.0, 0.35, TimeSpan.FromMilliseconds(500))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
        };
        Dot.BeginAnimation(OpacityProperty, pulse);
        SetEqualizer(true);
    }

    private void StopListeningPulse()
    {
        Dot.BeginAnimation(OpacityProperty, null);
        Dot.Opacity = 1.0;
        SetEqualizer(false);
    }

    /// <summary>§7.5 : égaliseur d'écoute — quatre barres décalées de 160 ms, comme
    /// le `barPulse` de la maquette. Les retards sont ce qui compte : en phase, on
    /// obtient un accordéon ; décalées, une onde.</summary>
    private void SetEqualizer(bool active)
    {
        var bars = new[] { Bar0, Bar1, Bar2, Bar3 };
        double[] delays = { 0, 160, 340, 500 };

        if (!active || !GlassEnvironment.AllowMotion)
        {
            foreach (var bar in bars) bar.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            Equalizer.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            if (active) foreach (var bar in bars) bar.ScaleY = 0.7;
            return;
        }

        Equalizer.Visibility = Visibility.Visible;
        for (int i = 0; i < bars.Length; i++)
        {
            var animation = new DoubleAnimation(0.35, 1.0, TimeSpan.FromMilliseconds(525))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                BeginTime = TimeSpan.FromMilliseconds(delays[i]),
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            };
            bars[i].BeginAnimation(ScaleTransform.ScaleYProperty, animation);
        }
    }

    /// <summary>§7.5 : caret de dictée. Clignotement franc (créneau, pas fondu) —
    /// c'est ce qui le fait lire comme un curseur de saisie et non comme une
    /// décoration qui pulse.</summary>
    private void SetCaret(bool visible)
    {
        if (!visible)
        {
            Caret.BeginAnimation(OpacityProperty, null);
            Caret.Visibility = Visibility.Collapsed;
            return;
        }

        Caret.Visibility = Visibility.Visible;
        if (!GlassEnvironment.AllowMotion)
        {
            Caret.Opacity = 1.0;
            return;
        }

        var blink = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever };
        blink.KeyFrames.Add(new DiscreteDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        blink.KeyFrames.Add(new DiscreteDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(530))));
        blink.KeyFrames.Add(new DiscreteDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1060))));
        Caret.BeginAnimation(OpacityProperty, blink);
    }

    /// <summary>Règle 10.4 : morphing plutôt que remplacement — la pastille
    /// interpole d'une couleur d'état à l'autre au lieu de sauter.</summary>
    /// <summary>Jeton d'état d'un REFUS. Un refus n'a rien envoyé : il ne se signe pas du
    /// nom d'un prestataire (§7.18.11).</summary>
    private const string ErrorToken = "Glass.State.Error";

    /// <summary>
    /// §7.18.11 — la pastille doit-elle porter la marque du prestataire ? Deux moments, les
    /// deux où l'on ATTEND l'IA : on lui dicte une instruction, ou elle travaille. Une
    /// dictée ordinaire, un refus, un repos : jamais.
    /// </summary>
    private bool DueBrand => IsDictationLive
        ? _session.IsInstruction
        : _activityLabel is not null
          && !string.Equals(_activityColorKey, ErrorToken, StringComparison.Ordinal);

    /// <summary>
    /// §7.18.11 — pose la marque à la place du point, ou rend le point. Relue à chaque
    /// changement d'état, et c'est correct ici comme pour l'incrustation de puissance : la
    /// pastille parle du PRÉSENT, elle ne témoigne pas d'un appel passé (contrairement au
    /// bandeau d'une bulle, qui fige la sienne).
    /// </summary>
    private void RefreshBrand()
    {
        var brand = DueBrand ? ProviderBrand.Of(_settings.Current) : null;
        BrandMark.Brand = brand;
        BrandMark.Visibility = brand is null ? Visibility.Collapsed : Visibility.Visible;
        Dot.Visibility = brand is null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetDot(string token)
    {
        // Point de passage UNIQUE de tout changement d'état visible du badge : la marque
        // s'y raccroche plutôt qu'aux six appelants, qui divergeraient au premier ajout.
        RefreshBrand();

        var color = GlassTheme.ColorOf(token);
        if (!GlassEnvironment.AllowMotion)
        {
            DotBrush.Color = color;
            return;
        }
        DotBrush.BeginAnimation(SolidColorBrush.ColorProperty,
            new ColorAnimation(color, TimeSpan.FromMilliseconds(240))
            {
                EasingFunction = SpringEase.Morph(0.24),
            });
    }

    protected override void OnClosed(EventArgs e)
    {
        _meterTimer.Stop();
        _dotsTimer.Stop();
        _saveTimer.Stop();
        _hideTimer.Stop();
        _flashTimer.Stop();   // §7.13.5 : le message bref pouvait survivre à la fermeture (B7)
        _state.StateChanged -= OnStateChanged;
        _session.PartialTextChanged -= OnPartialText;
        _session.AccumulatedTextChanged -= OnAccumulatedText;
        _session.SessionEnded -= OnSessionEnded;
        base.OnClosed(e);
    }

    // ─── Pièce jointe image (§7.13.9, révision du 01/09/2026) ────────────────

    /// <summary>Sérialise la décision « joindre ou non » : elle est écrite depuis le fil
    /// d'interface (le clic sur la croix ou sur « Joindre ») et lue UNE FOIS en fin de
    /// dictée, sous ce même verrou (décision gelée 10 — pas de fenêtre de grâce, donc
    /// aucune course à arbitrer).</summary>
    private readonly object _attachmentGate = new();

    private bool _attachmentAttached;

    /// <summary>L'emplacement montre-t-il des PIXELS ? Faux en
    /// <see cref="AttachmentPreviewMode.Avertissement"/>, où il n'y a rien à joindre ni à
    /// retirer — donc aucune des deux affordances n'a de sens (défaut vu à la passe de
    /// finition du 01/09/2026 : « Joindre » s'affichait sur un avertissement).</summary>
    private bool _attachmentShowsPixels;

    /// <summary>La pièce jointe partira-t-elle avec la question ? Vrai d'office sur une
    /// image fraîche, faux tant que l'état grisé n'a pas reçu son clic, faux dès que la
    /// croix a été cliquée — et faux quand l'emplacement est replié.</summary>
    internal bool IsAttachmentAttached
    {
        get { lock (_attachmentGate) return _attachmentAttached; }
        private set { lock (_attachmentGate) _attachmentAttached = value; }
    }

    /// <summary>
    /// §7.13.9 — montre la pièce jointe sur la pastille, dans l'un des trois états. La
    /// vignette n'est lue que dans les deux premiers ; en
    /// <see cref="AttachmentPreviewMode.Avertissement"/> aucun pixel n'est affiché, même
    /// si l'appelant en fournit (étape 7).
    /// </summary>
    /// <param name="thumbnail">La vignette, déjà décodée EN MÉMOIRE — jamais un chemin :
    /// l'image n'est écrite nulle part (§13).</param>
    /// <param name="mode">L'état à peindre.</param>
    /// <param name="warning">L'avertissement français à afficher, ou <c>null</c>.</param>
    internal void ShowAttachment(BitmapSource? thumbnail, AttachmentPreviewMode mode, string? warning)
    {
        bool pixels = mode != AttachmentPreviewMode.Warning;

        _attachmentShowsPixels = pixels;
        ThumbFrame.Visibility = pixels ? Visibility.Visible : Visibility.Collapsed;
        Thumb.Source = pixels ? thumbnail : null;

        ApplyAttachment(mode == AttachmentPreviewMode.Attached);

        AttachmentWarning.Text = warning ?? string.Empty;
        AttachmentWarning.Visibility = string.IsNullOrEmpty(warning)
            ? Visibility.Collapsed
            : Visibility.Visible;

        AttachmentSlot.Visibility = Visibility.Visible;
    }

    /// <summary>§7.13.9 — replie l'emplacement et oublie la vignette. Idempotent : appelé
    /// en fin de dictée, et de nouveau par le `finally` du parcours (Échap, silence
    /// initial, échec micro). Remet TOUJOURS l'état à « non jointe » : une pastille repliée
    /// ne peut plus rien montrer, donc plus rien promettre.</summary>
    internal void ClearAttachment()
    {
        AttachmentSlot.Visibility = Visibility.Collapsed;
        Thumb.Source = null;
        AttachmentWarning.Text = string.Empty;
        AttachmentWarning.Visibility = Visibility.Collapsed;
        _attachmentShowsPixels = false;
        IsAttachmentAttached = false;
    }

    /// <summary>Bascule les deux affordances et l'opacité de la vignette. Point unique :
    /// l'état initial et le clic sur « Joindre » passent tous les deux par ici, sans quoi
    /// l'un des deux chemins finirait par oublier une des trois retouches.</summary>
    private void ApplyAttachment(bool attached)
    {
        IsAttachmentAttached = attached;
        ThumbFrame.Opacity = attached ? 1.0 : AttachmentPreview.DimmedOpacity;
        // Sans pixels, ni « Joindre » ni croix : il n'y a rien à joindre et rien à retirer.
        AttachButton.Visibility = _attachmentShowsPixels && !attached
            ? Visibility.Visible : Visibility.Collapsed;
        RemoveButton.Visibility = _attachmentShowsPixels && attached
            ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>« Joindre » : le clic que réclame l'état grisé (décision gelée 8).</summary>
    private void OnAttachClick(object sender, RoutedEventArgs e)
    {
        ApplyAttachment(true);
        e.Handled = true;
    }

    /// <summary>La croix : l'image est retirée et l'emplacement se replie — l'affordance
    /// disparaît exactement quand elle cesse d'agir. La dictée, elle, continue : la
    /// question partira seule.</summary>
    private void OnRemoveClick(object sender, RoutedEventArgs e)
    {
        ClearAttachment();
        e.Handled = true;
    }
}
