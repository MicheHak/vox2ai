// UI/NoteBubbleWindow.xaml.cs — bulle de note flottante (§7.9).
// Impératif absolu, identique au badge (§7.2) : ne jamais voler le focus.
// Ici la contrainte rend aussi service : cliquer une bulle ne change pas la
// fenêtre de premier plan, donc « Insérer » retrouve la cible sans rien mémoriser.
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

public partial class NoteBubbleWindow : Window
{
    /// <summary>Au-delà, le texte affiché est tronqué ; l'intégralité reste en
    /// info-bulle et dans le presse-papiers / l'injection (§7.9.3).</summary>
    private const int DisplayMaxChars = 150;

    /// <summary>Marge transparente qui entoure la surface de verre (ombre portée +
    /// marge de mise à l'échelle, §7.10.4). Le gestionnaire d'empilement doit la
    /// retirer de ses calculs, sinon les bulles paraissent séparées de 40 unités
    /// au lieu de 16 (§7.9.6). Doit rester égale au Margin de Root dans le XAML.</summary>
    internal const double ShadowInset = 28;

    private readonly Logger _log;
    private readonly SettingsService _settings;
    private readonly TextInjector _injector;
    private readonly string _text;
    private readonly DispatcherTimer _statusTimer;

    private Point _dragOrigin;
    private bool _dragArmed;
    private bool _closing;

    public NoteBubbleWindow(Logger log, SettingsService settings, TextInjector injector,
        string text, double audioSeconds = 0)
    {
        InitializeComponent();
        _log = log;
        _settings = settings;
        _injector = injector;
        _text = text;

        NoteText.Text = text.Length > DisplayMaxChars ? text[..DisplayMaxChars] + "…" : text;
        NoteText.ToolTip = text.Length > DisplayMaxChars ? text : null;

        // §7.9.7 : durée de la dictée d'origine. Chiffres tabulaires impossibles sur
        // un TextBlock WPF sans police à variantes — le format à une décimale suffit
        // à garder une largeur stable.
        DurationText.Text = audioSeconds > 0 ? $"{audioSeconds:0.0} s" : "";

        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2200) };
        _statusTimer.Tick += (_, _) =>
        {
            _statusTimer.Stop();
            HideToast();
        };
    }

    /// <summary>§7.9.6 : une bulle déplacée à la main sort de l'empilement
    /// automatique — le reflux ne doit jamais reprendre une position choisie
    /// par l'utilisateur.</summary>
    public bool IsDetached { get; private set; }

    /// <summary>§7.2 a) : le style étendu doit être posé avant tout affichage.</summary>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        long ex = Win32.GetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE).ToInt64();
        Win32.SetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE,
            new IntPtr(ex | Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW));
    }

    /// <summary>Matérialisation, une fois la position calculée par le gestionnaire.
    /// Règle 2.7 : c'est l'amplitude de réfraction et l'échelle qui portent
    /// l'apparition — l'opacité n'est là que parce qu'une fenêtre à couches ne peut
    /// pas exister à opacité nulle. Elle monte donc vite (130 ms).</summary>
    public void FadeIn()
    {
        // §7.10.8 : la bulle est déjà affichée mais à opacité 0 — donc invisible à
        // l'écran ET à la copie GDI. C'est le moment d'échantillonner le fond.
        Root.RefreshBackdrop();
        BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(130)));
        Root.Materialize(420);
        // §7.10.9 : la bulle arrive comme une goutte — le contour ondule puis se
        // stabilise. Ensuite, elle ne s'anime plus qu'au survol (coût maîtrisé).
        Root.Ripple(2.6, 1700);
        // §7.11 : et elle arrive avec son énergie — front franc, puis elle se pose sur
        // son intensité de croisière. Dans la maquette la carte respire en permanence
        // (`auraBreathe 7s infinite`) ; c'est ce qui la fait exister à l'écran.
        SetAura(GlassTheme.AuraNote.Energy, 260);
        Aura.Level = 0;
        AnimateScale(0.92, 1.0, 420);
    }

    // ─── Aura (§7.11) ────────────────────────────────────────────────────────

    /// <summary>§7.11.3 : intensité de croisière d'une bulle au repos. Volontairement
    /// sous l'énergie d'arrivée — la carte respire, elle ne réclame pas l'attention.</summary>
    private const double RestingAura = 0.44;

    /// <summary>
    /// §7.11.3 : contrairement au badge, une bulle est PERSISTANTE — son aura tourne
    /// donc indéfiniment. Le coût (~4 % d'un cœur par couche animée) impose une règle :
    /// seule la bulle la PLUS RÉCENTE respire. Les précédentes gardent le matériau et
    /// le halo, mais figés à faible intensité, et se réveillent au survol.
    /// C'est aussi juste visuellement : c'est celle qui vient d'arriver qu'on regarde.
    /// </summary>
    public void SetLiving(bool living)
    {
        if (_closing) return;
        SetAura(living ? RestingAura : 0.16, 520);
    }

    private void SetAura(double energy, double milliseconds)
    {
        var p = GlassTheme.AuraNote;
        Aura.SetPalette(p.Colors);
        Aura.Speed = p.Speed;
        Aura.Glow(energy, milliseconds);
        Root.SetAura(p.Primary, p.Secondary, energy, p.Speed, milliseconds);
    }

    /// <summary>Le survol réveille l'énergie : la bulle indique qu'elle répond,
    /// même quand elle n'est plus la plus récente.</summary>
    private void OnSurfaceEnter(object sender, MouseEventArgs e) => SetAura(0.78, 320);

    private void OnSurfaceLeave(object sender, MouseEventArgs e)
        => SetAura(IsNewest ? RestingAura : 0.16, 620);

    /// <summary>Positionné par le gestionnaire : la dernière bulle créée respire.</summary>
    public bool IsNewest { get; set; } = true;

    /// <summary>Fermeture. Idempotente : plusieurs gestes peuvent la déclencher.</summary>
    public void Dismiss()
    {
        if (_closing) return;
        _closing = true;
        Aura.Glow(0, 190);
        Root.FadeAura(190);
        var fade = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(190));
        fade.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, fade);
        AnimateScale(null, 0.94, 190);
    }

    private void AnimateScale(double? from, double to, double milliseconds)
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

    // ─── Déplacement de la bulle (§7.9.4, poignée) ───────────────────────────

    private void OnGripMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed) return;
        Root.Illuminate(e.GetPosition(Root));   // règle 2.6
        IsDetached = true;
        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            // bouton relâché pendant l'appel
        }
        ReseatBackdrop();
    }

    /// <summary>Le décor a changé sous la bulle : on l'efface une image, on
    /// rééchantillonne, on la rematérialise (§7.10.8).</summary>
    private void ReseatBackdrop()
    {
        if (_closing || !GlassEnvironment.AllowMaterial || !IsVisible) return;

        BeginAnimation(OpacityProperty, null);
        Opacity = 0;

        var settle = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(60) };
        settle.Tick += (_, _) =>
        {
            settle.Stop();
            if (_closing) return;
            Root.RefreshBackdrop();
            BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(140)));
            Root.Materialize(320);
        };
        settle.Start();
    }

    // ─── Glisser-déposer du texte (§7.9.4) ───────────────────────────────────

    private void OnTextMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed) return;
        _dragOrigin = e.GetPosition(this);
        _dragArmed = true;
    }

    private void OnTextMouseUp(object sender, MouseButtonEventArgs e) => _dragArmed = false;

    private void OnTextMouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragArmed) return;
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            _dragArmed = false;
            return;
        }

        // Seuil système : un simple clic ne doit pas démarrer un glisser (§7.9.4).
        var p = e.GetPosition(this);
        if (Math.Abs(p.X - _dragOrigin.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(p.Y - _dragOrigin.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;
        _dragArmed = false;

        // UnicodeText ET Text : les applications anciennes ne demandent que Text.
        var data = new DataObject();
        data.SetData(DataFormats.UnicodeText, _text);
        data.SetData(DataFormats.Text, _text);

        DragDropEffects effect;
        try
        {
            effect = DragDrop.DoDragDrop(NoteText, data, DragDropEffects.Copy);
        }
        catch (Exception ex)
        {
            _log.Warn($"Glisser-déposer impossible : {ex.Message}");
            return;
        }

        if (effect == DragDropEffects.Copy)
        {
            _log.Info($"Bulle déposée par glisser-déposer ({_text.Length} caractères).");
            if (_settings.Current.Bubble.CloseAfterUse) Dismiss();
        }
        else
        {
            // §7.9.4 : le dépôt de texte n'est pas universel — la bulle reste,
            // « Insérer » est le chemin qui fonctionne partout.
            ShowStatus("Dépôt refusé par l'application — essayez « Insérer ».");
        }
    }

    // ─── Boutons (§7.9.5) ────────────────────────────────────────────────────

    private void OnInsertClick(object sender, RoutedEventArgs e)
    {
        // La bulle n'a jamais pris le focus : la fenêtre de premier plan est
        // toujours celle de l'utilisateur, curseur intact dans son champ (§7.9.3).
        var target = Win32.GetForegroundWindow();
        if (Win32.IsShellWindow(target))
        {
            _injector.CopyToClipboard(_text);
            ShowStatus("Aucune fenêtre cible — texte copié.");
            return;
        }

        // Inject() bloque l'appelant ~200-400 ms (thread STA + séquence §8.2).
        // Acceptable ici : c'est un clic explicite, pas un chemin automatique.
        var report = _injector.Inject(_text, target, _settings.Current.Behavior.PreserveClipboard);
        if (report.Outcome == InjectionOutcome.Injected)
        {
            if (_settings.Current.Bubble.CloseAfterUse) Dismiss();
            else ShowStatus("Texte inséré.");
            return;
        }
        ShowStatus(report.UserNotice ?? "Insertion impossible — texte copié.");
    }

    private void OnCopyClick(object sender, RoutedEventArgs e)
    {
        // Copier n'est pas consommer : la bulle reste ouverte (§7.9.5).
        ShowStatus(_injector.CopyToClipboard(_text)
            ? "Texte copié dans le presse-papiers."
            : "Presse-papiers inaccessible.");
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Dismiss();

    /// <summary>§7.9.7 : retour d'action en pastille superposée. Elle ne prend pas de
    /// place dans le flux, donc la bulle ne change pas de hauteur et la pile ne
    /// reflue pas à chaque clic.</summary>
    private void ShowStatus(string message)
    {
        ToastText.Text = message;
        Toast.Visibility = Visibility.Visible;
        Toast.BeginAnimation(OpacityProperty,
            new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(180)));
        _statusTimer.Stop();
        _statusTimer.Start();
    }

    private void HideToast()
    {
        var fade = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(220));
        fade.Completed += (_, _) =>
        {
            if (Toast.Opacity < 0.05) Toast.Visibility = Visibility.Collapsed;
        };
        Toast.BeginAnimation(OpacityProperty, fade);
    }

    protected override void OnClosed(EventArgs e)
    {
        _statusTimer.Stop();
        base.OnClosed(e);
    }
}
