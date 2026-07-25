// UI/BadgeWindow.xaml.cs — badge flottant (§7).
// Impératif absolu : ne jamais voler le focus (§7.2) — WS_EX_NOACTIVATE +
// WS_EX_TOOLWINDOW, Focusable=False partout, ShowActivated=False, et jamais
// d'appel à Activate()/Focus().
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using VoxLocal.Core;
using VoxLocal.Native;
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

    private int _dotsPhase;
    private bool _positionApplied;
    private AppState _lastState = AppState.Loading;

    public BadgeWindow(
        Logger log,
        SettingsService settings,
        StateMachine state,
        AudioCapture capture,
        TranscriptionSession session)
    {
        InitializeComponent();
        _log = log;
        _settings = settings;
        _state = state;
        _capture = capture;
        _session = session;

        ApplyAppearanceSettings();

        _meterTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(1000.0 / 15.0),
        };
        _meterTimer.Tick += (_, _) => Meter.Level = Math.Min(1.0, _capture.RmsLevel * 3.0);

        _dotsTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _dotsTimer.Tick += (_, _) => DotsRun.Text = " " + new string('.', (_dotsPhase++ % 3) + 1);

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
        var hwnd = new WindowInteropHelper(this).Handle;
        long ex = Win32.GetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE).ToInt64();
        Win32.SetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE,
            new IntPtr(ex | Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW));
    }

    /// <summary>Réapplique opacité, taille de texte et visibilité (§9.4) — appelé par la fenêtre de paramètres.</summary>
    public void RefreshAppearance()
    {
        ApplyAppearanceSettings();
        if (!_settings.Current.Badge.Enabled && IsVisible)
            HideBadge();
    }

    /// <summary>§9.4 : « Réinitialiser la position » — retour au défaut (§7.4).</summary>
    public void ResetPosition()
    {
        _settings.Current.Badge.Left = null;
        _settings.Current.Badge.Top = null;
        _settings.Save();
        _positionApplied = false;
        if (IsLoaded)
            ApplyPositionOnce();
    }

    private void ApplyAppearanceSettings()
    {
        var badge = _settings.Current.Badge;
        // Règle 11.6 : l'opacité du matériau reste un réglage utilisateur explicite
        // (§9.4). Elle pilote toute la pile de couches, pas seulement le fond.
        Root.MaterialOpacity = Math.Clamp(badge.Opacity, 0.60, 1.00);
        BadgeText.FontSize = badge.TextSize switch
        {
            "Petite" => 12.0,
            "Grande" => 16.0,
            _ => 14.0,
        };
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
        ReseatBackdrop();
    }

    // ─── États visuels (§7.5) ────────────────────────────────────────────────

    private void OnStateChanged(object? sender, AppStateChangedEventArgs e)
        => Dispatcher.BeginInvoke(new Action(() => HandleState(e.To, e.Reason)));

    private void HandleState(AppState state, string reason)
    {
        // §7.10.9 : l'ondulation entretenue n'existe que pendant l'écoute et la
        // parole ; les branches concernées la réactivent juste après.
        if (state is not (AppState.Listening or AppState.Speaking)) Root.SetLiquid(false);

        switch (state)
        {
            case AppState.Loading:
            case AppState.Idle:
                StopListeningPulse();
                _meterTimer.Stop();
                Meter.Visibility = Visibility.Collapsed;
                _dotsTimer.Stop();
                DotsRun.Text = "";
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
                // §7.10.9 : pendant la dictée le badge est VIVANT — son contour ondule
                // en continu. Coupé partout ailleurs (coût d'un rendu à 30 Hz).
                Root.SetLiquid(true, 1.3);
                StartListeningPulse();
                _meterTimer.Stop();
                Meter.Visibility = Visibility.Collapsed;
                _dotsTimer.Stop();
                DotsRun.Text = "";
                AccumRun.Text = "";
                PartialRun.Text = "À l'écoute…";
                ShowBadge();
                break;

            case AppState.Speaking:
                _hideTimer.Stop();
                StopListeningPulse();
                SetDot("Glass.State.Speaking");
                Root.SetLiquid(true, 1.8);   // la parole agite un peu plus la surface
                if (PartialRun.Text == "À l'écoute…")
                    PartialRun.Text = "";
                Meter.Visibility = Visibility.Visible;
                _meterTimer.Start();
                ShowBadge();
                break;

            case AppState.Processing:
                StopListeningPulse();
                SetDot("Glass.State.Processing");
                _meterTimer.Stop();                        // §7.5 : arrêt immédiat du vumètre
                Meter.Visibility = Visibility.Collapsed;
                _dotsPhase = 0;
                _dotsTimer.Start();
                ShowBadge();
                break;

            case AppState.Injecting:
                SetDot("Glass.State.Success");
                _dotsTimer.Stop();
                DotsRun.Text = "";
                break;

            case AppState.Error:
                StopListeningPulse();
                SetDot("Glass.State.Error");
                _meterTimer.Stop();
                Meter.Visibility = Visibility.Collapsed;
                _dotsTimer.Stop();
                DotsRun.Text = "";
                AccumRun.Text = "";
                PartialRun.Text = reason.Length > 0 ? reason : "Erreur";
                ShowBadge();
                break;
        }
        _lastState = state;
    }

    // ─── Textes (§5.5, §5.6) ─────────────────────────────────────────────────

    private void OnPartialText(string accumulated, string partial)
        => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!_session.IsActive) return;
            AccumRun.Text = accumulated.Length > 0 ? accumulated + " " : "";
            PartialRun.Text = partial;
        }));

    private void OnAccumulatedText(string accumulated)
        => Dispatcher.BeginInvoke(new Action(() =>
        {
            AccumRun.Text = accumulated;
            PartialRun.Text = "";
        }));

    private void OnSessionEnded(SessionResult result)
        => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (result.Cancelled || result.Text.Length == 0) return;
            // §7.5 : transition provisoire → final (gris → blanc) sur 150 ms
            AccumRun.Text = result.Text;
            PartialRun.Text = "";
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
        AnimateScale(0.94, 380);
    }

    /// <summary>Après un déplacement, le décor derrière le badge n'est plus le même.
    /// On efface la fenêtre le temps d'une image, on rééchantillonne, et on la
    /// rematérialise : le verre « se repose » à son nouvel emplacement.</summary>
    private void ReseatBackdrop()
    {
        if (!GlassEnvironment.AllowMaterial || !IsVisible) return;

        BeginAnimation(OpacityProperty, null);
        Opacity = 0;

        var settle = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(60) };
        settle.Tick += (_, _) =>
        {
            settle.Stop();
            Root.RefreshBackdrop();
            BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(140)));
            Root.Materialize(320);
        };
        settle.Start();
    }

    private void HideBadge()
    {
        _hideTimer.Stop();
        var fade = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(220));
        fade.Completed += (_, _) =>
        {
            if (Opacity < 0.05) Visibility = Visibility.Hidden;
        };
        BeginAnimation(OpacityProperty, fade);
        AnimateScale(null, 220, 0.97);
    }

    /// <summary>Ressort d'échelle du plan flottant (règle 10.2).</summary>
    private void AnimateScale(double? from, double milliseconds, double to = 1.0)
    {
        if (!GlassEnvironment.AllowMotion)
        {
            RootScale.ScaleX = RootScale.ScaleY = to;
            return;
        }

        var animation = from is double start
            ? new DoubleAnimation(start, to, TimeSpan.FromMilliseconds(milliseconds))
            : new DoubleAnimation(to, TimeSpan.FromMilliseconds(milliseconds));
        animation.EasingFunction = SpringEase.Morph(milliseconds / 1000.0);
        RootScale.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
        RootScale.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
    }

    private void StartListeningPulse()
    {
        var pulse = new DoubleAnimation(1.0, 0.35, TimeSpan.FromMilliseconds(500))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
        };
        Dot.BeginAnimation(OpacityProperty, pulse);
    }

    private void StopListeningPulse()
    {
        Dot.BeginAnimation(OpacityProperty, null);
        Dot.Opacity = 1.0;
    }

    /// <summary>Règle 10.4 : morphing plutôt que remplacement — la pastille
    /// interpole d'une couleur d'état à l'autre au lieu de sauter.</summary>
    private void SetDot(string token)
    {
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
        _state.StateChanged -= OnStateChanged;
        _session.PartialTextChanged -= OnPartialText;
        _session.AccumulatedTextChanged -= OnAccumulatedText;
        _session.SessionEnded -= OnSessionEnded;
        base.OnClosed(e);
    }
}
