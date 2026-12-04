// UI/Controls/BrandBadge.cs — la marque du prestataire, peinte (§7.18.11)
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace VoxLocal.UI.Controls;

/// <summary>
/// Le petit repère qui dit QUI répond. Calqué sur <see cref="PowerMeter"/> : un
/// <see cref="FrameworkElement"/> qui se dessine lui-même, jamais focusable (§7.2 a),
/// jamais cliquable — une marque est un repère, pas un contrôle.
///
/// <para>UN CONTRÔLE DESSINÉ PLUTÔT QU'UN ARBRE VISUEL FABRIQUÉ, et ce n'est pas un
/// raffinement : la première version rendait un <c>StackPanel</c> posé en <c>Content</c>
/// d'un <c>ComboBoxItem</c>. Un élément visuel n'a QU'UN parent — à l'ouverture de la
/// liste, WPF le présente à la fois dans la liste et dans la zone fermée, et il saute de
/// l'un à l'autre. Un contrôle, lui, est instancié une fois par usage par le
/// <c>DataTemplate</c>, et la peinture reste écrite à un seul endroit (§7.18.11).</para>
///
/// <para>Rien n'est alloué pendant le rendu : le tracé mis à l'échelle et le texte de la
/// pastille sont préparés quand la marque, l'encre ou la taille changent — c'est-à-dire
/// presque jamais.</para>
/// </summary>
public sealed class BrandBadge : FrameworkElement
{
    /// <summary>La marque à peindre. <c>null</c> ⇒ rien du tout, et c'est un état
    /// légitime : une surface qui ne sait pas encore qui répondra ne doit pas inventer.
    /// </summary>
    public static readonly DependencyProperty BrandProperty = DependencyProperty.Register(
        nameof(Brand), typeof(ProviderBrand), typeof(BrandBadge),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnRebuild));

    /// <summary>L'encre de la surface. Elle peint la fleur d'OpenAI et la pastille de
    /// repli ; l'astérisque garde SA couleur, qui fait partie de la marque (§7.18.11).
    /// </summary>
    public static readonly DependencyProperty InkProperty = DependencyProperty.Register(
        nameof(Ink), typeof(Brush), typeof(BrandBadge),
        new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.AffectsRender, OnRebuild));

    /// <summary>Le côté du carré, en unités WPF. Une propriété plutôt que
    /// <c>Width</c>/<c>Height</c> : le badge doit rester carré, et deux dimensions
    /// indépendantes laisseraient un tracé s'étirer.</summary>
    public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(
        nameof(Size), typeof(double), typeof(BrandBadge),
        new FrameworkPropertyMetadata(BannerSize,
            FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender,
            OnRebuild));

    /// <summary>Taille dans un bandeau de bulle et dans une liste déroulante : la hauteur
    /// d'x du texte qui l'accompagne, pas davantage.</summary>
    public const double BannerSize = 13;

    /// <summary>Taille dans l'incrustation de puissance (§7.16.5), où le badge voisine une
    /// jauge et des libellés plus grands.</summary>
    public const double HudSize = 16;

    /// <summary>Opacité de la pastille de repli. Assez pour se détacher du verre, assez
    /// peu pour ne pas concurrencer les vraies marques, qui sont pleines.</summary>
    private const double PillOpacity = 0.16;

    public BrandBadge()
    {
        Focusable = false;
        IsHitTestVisible = false;
    }

    public ProviderBrand? Brand
    {
        get => (ProviderBrand?)GetValue(BrandProperty);
        set => SetValue(BrandProperty, value);
    }

    public Brush Ink
    {
        get => (Brush)GetValue(InkProperty);
        set => SetValue(InkProperty, value);
    }

    public double Size
    {
        get => (double)GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    private Geometry? _trace;
    private FormattedText? _letter;
    private Brush _brush = Brushes.Black;

    private static void OnRebuild(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((BrandBadge)d).Rebuild();

    protected override Size MeasureOverride(Size availableSize) => new(Size, Size);

    /// <summary>
    /// Prépare ce que <see cref="OnRender"/> se contentera de poser. Le tracé est
    /// <b>cloné</b> avant d'être transformé : les <see cref="Geometry"/> de
    /// <c>BrandGeometry</c> sont gelées et partagées par toutes les surfaces — leur poser
    /// un <c>Transform</c> lèverait, et le dégeler les rendrait solidaires d'un fil.
    /// </summary>
    private void Rebuild()
    {
        var brand = Brand;
        _brush = brand?.OwnBrush ?? Ink ?? Brushes.Black;
        _trace = null;
        _letter = null;
        if (brand is null || Size <= 0) return;

        if (brand.Glyph is Geometry source)
        {
            var b = source.Bounds;
            var side = Math.Max(b.Width, b.Height);
            if (side <= 0) return;
            var k = Size / side;
            var tg = new TransformGroup();
            // Centré : les deux tracés n'ont pas le même rapport largeur/hauteur, et
            // sans recentrage la fleur d'OpenAI se décalerait d'un pixel vers la gauche
            // du carré — visible dès qu'un badge en surmonte un autre dans une liste.
            tg.Children.Add(new TranslateTransform(-b.X, -b.Y));
            tg.Children.Add(new ScaleTransform(k, k));
            tg.Children.Add(new TranslateTransform(
                (Size - b.Width * k) / 2, (Size - b.Height * k) / 2));
            tg.Freeze();
            var clone = source.Clone();
            clone.Transform = tg;
            clone.Freeze();
            _trace = clone;
            return;
        }

        // Repli neutre : l'initiale du préréglage. CurrentCulture, comme partout où le
        // dépôt formate ce qui s'affiche (Annexe D 152).
        _letter = new FormattedText(brand.Initial, CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold,
                FontStretches.Normal),
            Size * 0.62, _brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (_trace is not null)
        {
            drawingContext.DrawGeometry(_brush, null, _trace);
            return;
        }

        if (_letter is null) return;

        var r = Size / 2;
        drawingContext.PushOpacity(PillOpacity);
        drawingContext.DrawEllipse(_brush, null, new Point(r, r), r, r);
        drawingContext.Pop();
        drawingContext.DrawText(_letter, new Point(r - _letter.Width / 2, r - _letter.Height / 2));
    }

    /// <summary>Le DPI change quand la fenêtre passe d'un écran à l'autre : le texte de la
    /// pastille est mesuré en pixels de l'écran, il doit être refait.</summary>
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Rebuild();
    }
}
