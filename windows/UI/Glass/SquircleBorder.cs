// UI/Glass/SquircleBorder.cs — équivalent de Border à coins CONTINUS (§7.10.3).
// Border.CornerRadius de WPF ne sait faire que des arcs de cercle : interdit par la
// règle cardinale n° 2. Cette classe est le conteneur de base de toute l'interface —
// tout ce qui n'est pas le matériau lui-même (fills translucides, règle 1.2).
using System.Windows;
using System.Windows.Media;

namespace VoxLocal.UI.Glass;

public class SquircleBorder : System.Windows.Controls.Decorator
{
    public static readonly DependencyProperty BackgroundProperty = DependencyProperty.Register(
        nameof(Background), typeof(Brush), typeof(SquircleBorder),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BorderBrushProperty = DependencyProperty.Register(
        nameof(BorderBrush), typeof(Brush), typeof(SquircleBorder),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BorderThicknessProperty = DependencyProperty.Register(
        nameof(BorderThickness), typeof(double), typeof(SquircleBorder),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty CornerRadiusProperty = DependencyProperty.Register(
        nameof(CornerRadius), typeof(double), typeof(SquircleBorder),
        new FrameworkPropertyMetadata(12.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty PaddingProperty = DependencyProperty.Register(
        nameof(Padding), typeof(Thickness), typeof(SquircleBorder),
        new FrameworkPropertyMetadata(default(Thickness), FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>Découpe l'enfant à la forme du conteneur — seulement utile quand il
    /// peint jusqu'aux bords (règle 6.2 : coins pincés sur conteneur imbriqué).</summary>
    public static readonly DependencyProperty ClipContentProperty = DependencyProperty.Register(
        nameof(ClipContent), typeof(bool), typeof(SquircleBorder),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsArrange));

    // Les transformations poussées dans un DrawingContext sont RETENUES : muter une
    // instance partagée après coup rejouerait le rendu avec la mauvaise valeur.
    // D'où un cache d'instances figées, une par décalage.
    private static readonly Dictionary<int, TranslateTransform> Offsets = new();

    private Pen? _borderPen;

    public Brush? Background
    {
        get => (Brush?)GetValue(BackgroundProperty);
        set => SetValue(BackgroundProperty, value);
    }

    public Brush? BorderBrush
    {
        get => (Brush?)GetValue(BorderBrushProperty);
        set => SetValue(BorderBrushProperty, value);
    }

    public double BorderThickness
    {
        get => (double)GetValue(BorderThicknessProperty);
        set => SetValue(BorderThicknessProperty, value);
    }

    /// <summary>Rayon des coins. Une valeur ≥ la moitié du plus petit côté donne une
    /// capsule (règle 6.1) — d'où le « 999 » employé sur les boutons.</summary>
    public double CornerRadius
    {
        get => (double)GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    public Thickness Padding
    {
        get => (Thickness)GetValue(PaddingProperty);
        set => SetValue(PaddingProperty, value);
    }

    public bool ClipContent
    {
        get => (bool)GetValue(ClipContentProperty);
        set => SetValue(ClipContentProperty, value);
    }

    /// <summary>Rayon à appliquer à un enfant pour rester concentrique (règle 6.1) :
    /// rayon_interne = rayon_parent − padding.</summary>
    public static double Concentric(double parentRadius, double padding)
        => Math.Max(2, parentRadius - padding);

    protected Thickness Inset()
    {
        double b = Math.Max(0, BorderThickness);
        var p = Padding;
        return new Thickness(p.Left + b, p.Top + b, p.Right + b, p.Bottom + b);
    }

    protected override Size MeasureOverride(Size constraint)
    {
        var inset = Inset();
        double hPad = inset.Left + inset.Right;
        double vPad = inset.Top + inset.Bottom;

        var child = Child;
        if (child is null) return new Size(hPad, vPad);

        child.Measure(new Size(
            Math.Max(0, constraint.Width - hPad),
            Math.Max(0, constraint.Height - vPad)));
        return new Size(child.DesiredSize.Width + hPad, child.DesiredSize.Height + vPad);
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        var inset = Inset();
        Child?.Arrange(new Rect(
            inset.Left,
            inset.Top,
            Math.Max(0, arrangeSize.Width - inset.Left - inset.Right),
            Math.Max(0, arrangeSize.Height - inset.Top - inset.Bottom)));

        Clip = ClipContent
            ? Squircle.Get(arrangeSize.Width, arrangeSize.Height, CornerRadius)
            : null;
        return arrangeSize;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var size = RenderSize;
        if (size.Width <= 0 || size.Height <= 0) return;

        if (Background is { } fill)
            drawingContext.DrawGeometry(fill, null, Squircle.Get(size.Width, size.Height, CornerRadius));

        double thickness = Math.Max(0, BorderThickness);
        if (thickness > 0 && BorderBrush is { } stroke)
            StrokeInset(drawingContext, size, stroke, thickness / 2, thickness);
    }

    /// <summary>Trace le contour à <paramref name="inset"/> unités du bord, en gardant
    /// la concentricité du rayon. Le trait reste entièrement dans les bornes.</summary>
    protected void StrokeInset(DrawingContext dc, Size size, Brush brush, double inset, double thickness)
        => StrokeInset(dc, size, PenFor(brush, thickness), inset);

    /// <summary>Variante à stylo déjà construit — les couches du matériau en
    /// enchaînent plusieurs par rendu, avec des brosses différentes.</summary>
    protected void StrokeInset(DrawingContext dc, Size size, Pen pen, double inset)
    {
        double w = size.Width - 2 * inset;
        double h = size.Height - 2 * inset;
        if (w <= 0 || h <= 0) return;

        dc.PushTransform(OffsetOf(inset));
        dc.DrawGeometry(null, pen, Squircle.Get(w, h, Math.Max(0, CornerRadius - inset)));
        dc.Pop();
    }

    protected static TranslateTransform OffsetOf(double value)
    {
        int key = (int)Math.Round(value * 8);
        if (Offsets.TryGetValue(key, out var cached)) return cached;

        var transform = new TranslateTransform(key / 8.0, key / 8.0);
        transform.Freeze();
        Offsets[key] = transform;
        return transform;
    }

    private Pen PenFor(Brush brush, double thickness)
    {
        if (_borderPen is not null &&
            ReferenceEquals(_borderPen.Brush, brush) &&
            Math.Abs(_borderPen.Thickness - thickness) < 0.01)
            return _borderPen;

        var pen = new Pen(brush, thickness);
        if (pen.CanFreeze) pen.Freeze();
        _borderPen = pen;
        return pen;
    }
}
