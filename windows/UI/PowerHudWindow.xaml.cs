// UI/PowerHudWindow.xaml.cs — la bulle dédiée à la puissance de l'IA (§7.16.5)
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using VoxLocal.Native;
using VoxLocal.Services;
using VoxLocal.UI.Glass;

namespace VoxLocal.UI;

/// <summary>
/// Incrustation éphémère qui dit le cran de puissance pendant qu'on le règle, et
/// disparaît. Demande utilisateur du 28/07 : la jauge n'a pas sa place dans une bulle de
/// note — celle-ci porte un texte à lire, et un indicateur permanent y ajoute du mobilier
/// pour une valeur qui ne change qu'au moment du geste.
///
/// UNE SEULE INSTANCE, partagée, créée à la demande. Trois raisons : la fenêtre est
/// strictement transitoire (rien à mémoriser d'un geste à l'autre) ; en créer une par
/// geste paierait un HWND, un échantillon GDI du fond et une pile optique à chaque
/// encoche ; et deux instances concurrentes se superposeraient sur un geste rapide.
/// </summary>
public partial class PowerHudWindow : Window
{
    /// <summary>Assez pour lire le libellé, assez court pour ne pas gêner. Réarmé à
    /// chaque cran, donc un geste continu n'affiche l'incrustation qu'une fois.</summary>
    private const int HoldMs = 1600;

    /// <summary>Décalage sous le curseur : la bulle ne doit pas se poser SOUS la pointe,
    /// où elle masquerait ce que l'on est en train de survoler.</summary>
    private const double CursorOffsetY = 26;

    private static PowerHudWindow? _instance;
    private static AiPowerController? _controller;
    private static SettingsService? _settings;

    /// <summary>Branche le contrôleur, une fois, depuis la racine de composition. Sans lui
    /// la bulle sait s'afficher mais pas RÉGLER — et c'est ce dont elle a besoin depuis
    /// qu'elle est survolable : une surface qui prend la molette doit savoir quoi en faire,
    /// sinon elle l'avale.
    ///
    /// <para>§7.18.11 : les réglages viennent en second pour la MARQUE du prestataire, et
    /// non par le contrôleur — <c>Services/</c> ne dépend jamais de <c>UI/</c>, et
    /// <see cref="ProviderBrand"/> vit dans <c>UI/</c>. Le paramètre est optionnel : sans
    /// lui l'incrustation s'affiche sans marque, ce qui reste juste.</para></summary>
    public static void Attach(AiPowerController controller, SettingsService? settings = null)
    {
        _controller = controller;
        _settings = settings;
    }

    /// <summary>L'instance partagée, ou <c>null</c> si le geste n'a jamais eu lieu. Exposée
    /// parce qu'elle n'est PAS trouvable autrement : <c>Application.Windows</c> ne recense
    /// que les fenêtres créées sur le fil de l'<c>Application</c>, ce qui rend la recherche
    /// muette dès qu'un test — ou un futur appelant — vit sur un autre fil.</summary>
    public static PowerHudWindow? Current => _instance;

    private readonly DispatcherTimer _hideTimer;
    private bool _shown;

    /// <summary>Le pointeur est sur la bulle : elle reste, quoi qu'il advienne des
    /// modificateurs. Demande utilisateur du 28/07 — on lâche Ctrl+Alt pour lire ce qu'on
    /// vient de choisir, et jusqu'ici la bulle s'effaçait pendant qu'on la lisait.</summary>
    private bool _hovered;

    /// <summary>Reste de molette et horodatage, pour le geste fait DIRECTEMENT sur la
    /// bulle (repli quand le hook global est coupé — §7.16.4).</summary>
    private int _wheelRemainder;
    private int _wheelTimestamp;

    private PowerHudWindow()
    {
        InitializeComponent();
        _hideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(HoldMs) };
        _hideTimer.Tick += (_, _) => Dismiss();
        ApplyMaterialOpacity();
    }

    /// <summary>§9.4 / §7.10.4 (correction C-1) — même opacité de matériau que le badge et
    /// les bulles, même clamp bas à 0,60. Sans réglages (affichage hors racine de
    /// composition, test de fumée), le défaut de la propriété reste.</summary>
    private void ApplyMaterialOpacity()
    {
        if (_settings is not null)
            Root.MaterialOpacity = Math.Clamp(_settings.Current.Badge.Opacity, 0.60, 1.00);
    }

    /// <summary>Repousse l'opacité à chaud sur l'instance partagée, si elle existe (§9.4).</summary>
    public static void RefreshAppearance() => _instance?.ApplyMaterialOpacity();

    /// <summary>
    /// Affiche (ou rafraîchit) l'incrustation pour <paramref name="rung"/>, près du
    /// curseur. À appeler depuis le fil d'interface uniquement.
    /// </summary>
    public static void Display(AiRung rung)
    {
        _instance ??= new PowerHudWindow();
        _instance.Render(rung);
    }

    /// <summary>Ferme l'instance partagée s'il y en a une (arrêt de l'application).</summary>
    public static void CloseShared()
    {
        _instance?._hideTimer.Stop();
        _instance?.Close();
        _instance = null;
    }

    /// <summary>§7.2 a) : jamais activable, jamais dans Alt+Tab. Une incrustation qui
    /// prendrait le focus casserait « Insérer » aussi sûrement qu'une bulle (§7.9.3) —
    /// et le geste vient d'une molette, donc l'utilisateur n'a rien cliqué.</summary>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Win32.MakeNoActivateToolWindow(new WindowInteropHelper(this).Handle);
    }

    private void Render(AiRung rung)
    {
        // §7.18.11 : qui répondra si l'on envoie maintenant. Relue à chaque affichage, et
        // c'est le SEUL des quatre points où c'est correct — l'incrustation vit 1,6 s et
        // parle du réglage COURANT, là où un bandeau de bulle témoigne d'un appel passé et
        // doit donc figer sa marque. Le badge ne se repeint que si la marque a changé
        // (`AffectsRender` sur une valeur égale ne redessine pas).
        if (_settings is not null) BrandMark.Brand = ProviderBrand.Of(_settings.Current);

        Meter.Level = rung.Level;
        ValueText.Text = $"{rung.Level}/{AiPower.MaxLevel}";
        LabelText.Text = $"· {rung.ShortLabel} — {rung.Label}";

        if (!_shown)
        {
            _shown = true;
            // Montrée à opacité 0 : invisible à l'écran ET à la copie GDI du fond, donc
            // l'échantillon du §7.10.8 voit le décor et non elle-même. C'est la séquence
            // exacte de `NoteBubbleWindow.FadeIn`.
            Show();
            UpdateLayout();
            PlaceNearCursor();
            Root.RefreshBackdrop();
            BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(120)));
            Root.Materialize(320);
        }
        else
        {
            // Déjà visible : on ne la déplace PAS. Une incrustation qui suivrait le
            // curseur pendant un geste continu papillonnerait, et la mesure du fond
            // serait périmée à chaque encoche.
            UpdateLayout();
        }

        Rearm();
    }

    /// <summary>Relance le compte à rebours — sauf si le pointeur est dessus, auquel cas
    /// la bulle reste tant qu'on ne l'a pas quittée.</summary>
    private void Rearm()
    {
        _hideTimer.Stop();
        if (!_hovered) _hideTimer.Start();
    }

    // ─── Survol : la bulle se laisse lire (§7.16.5) ──────────────────────────

    private void OnPointerEnter(object sender, MouseEventArgs e)
    {
        _hovered = true;
        _hideTimer.Stop();
        // Elle avait pu commencer à s'effacer : la ramener franchement plutôt que de la
        // laisser à une opacité intermédiaire, qui se lirait comme un défaut d'affichage.
        BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(90)));
    }

    private void OnPointerLeave(object sender, MouseEventArgs e)
    {
        _hovered = false;
        Rearm();
    }

    /// <summary>
    /// §7.16.4 — la molette DIRECTEMENT sur la bulle. Deux raisons de la traiter ici plutôt
    /// que de rendre la fenêtre inerte : une surface survolable et posée au-dessus de tout
    /// AVALERAIT le geste des fenêtres qu'elle recouvre (le repli du §7.16.4 passe par
    /// `PreviewMouseWheel` de la bulle de note, qui ne verrait plus rien) ; et régler la
    /// puissance en pointant l'indicateur de puissance est le geste le plus évident qui
    /// soit. Quand le hook global est actif il a déjà consommé l'événement et ce chemin
    /// n'est jamais atteint.
    /// </summary>
    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        if (_controller is null || !_controller.IsAvailable) return;
        const ModifierKeys required = ModifierKeys.Control | ModifierKeys.Alt;
        if ((Keyboard.Modifiers & required) != required) return;
        e.Handled = true;

        var resume = unchecked(e.Timestamp - _wheelTimestamp) > 500;
        _wheelTimestamp = e.Timestamp;
        var (notches, remainder) = WheelNotch.Accumulate(_wheelRemainder, e.Delta, resume);
        _wheelRemainder = remainder;
        if (notches == 0) return;

        if (!_controller.TryStep(notches, "bulle de puissance", out var rung)) return;
        Render(rung);
    }

    /// <summary>Sous le curseur, borné à la zone de travail. <c>GetCursorPos</c> rend des
    /// pixels PHYSIQUES ; `Left`/`Top` sont en unités WPF — sans la conversion, la bulle
    /// atterrit à côté sur un écran à 125 % ou 150 %.
    ///
    /// Elle se place SOUS le curseur et jamais dessous : née survolée, elle ne partirait
    /// plus tant que la souris n'a pas bougé. Près du bas de l'écran le bornage la
    /// remonterait sur le curseur — elle bascule alors AU-DESSUS, ce qui préserve
    /// l'invariant plutôt que de le laisser dépendre de l'endroit du geste.</summary>
    private void PlaceNearCursor()
    {
        var area = SystemParameters.WorkArea;
        double x = area.Left + (area.Width - ActualWidth) / 2;
        double y = area.Bottom - ActualHeight - 24;

        if (Win32.GetCursorPos(out var p)
            && PresentationSource.FromVisual(this)?.CompositionTarget is CompositionTarget ct)
        {
            var dip = ct.TransformFromDevice.Transform(new Point(p.X, p.Y));
            x = dip.X - ActualWidth / 2;
            y = dip.Y + CursorOffsetY;
            // Pas la place en dessous : on repasse au-dessus du curseur plutôt que de
            // laisser le bornage la ramener SUR lui.
            if (y + ActualHeight > area.Bottom) y = dip.Y - CursorOffsetY - ActualHeight;
        }

        Left = Math.Clamp(x, area.Left, Math.Max(area.Left, area.Right - ActualWidth));
        Top = Math.Clamp(y, area.Top, Math.Max(area.Top, area.Bottom - ActualHeight));
    }

    private void Dismiss()
    {
        _hideTimer.Stop();
        if (!_shown || _hovered) return;
        var fade = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(220));
        fade.Completed += (_, _) =>
        {
            // Une seconde encoche a pu relancer l'affichage pendant le fondu : ne pas
            // masquer ce qui vient d'être redemandé.
            if (Opacity >= 0.05) return;
            Hide();
            _shown = false;
            // `MouseLeave` ne se déclenche pas sur un `Hide()` : sans cette remise à zéro,
            // une bulle masquée pendant qu'elle était survolée resterait « survolée » et
            // ne se retirerait plus jamais toute seule.
            _hovered = false;
        };
        BeginAnimation(OpacityProperty, fade);
    }
}
