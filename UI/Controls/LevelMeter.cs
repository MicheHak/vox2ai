// UI/Controls/LevelMeter.cs — vumètre horizontal (§5.1.7, §7.5)
using System.Windows;
using System.Windows.Media;
using VoxLocal.UI.Glass;

namespace VoxLocal.UI.Controls;

/// <summary>
/// Barre de niveau horizontale, en capsule (§7.10.3 — aucun rayon circulaire dans
/// l'interface). Aucune allocation au rendu (§7.5) : les brosses viennent des jetons
/// figés de GlassTheme, qui suivent le thème système. Jamais focusable (§7.2).
/// </summary>
public sealed class LevelMeter : FrameworkElement
{
    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(
        nameof(Level), typeof(double), typeof(LevelMeter),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public LevelMeter()
    {
        Focusable = false;
    }

    /// <summary>Niveau normalisé 0..1.</summary>
    public double Level
    {
        get => (double)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        double radius = h / 2;
        dc.DrawRoundedRectangle(GlassTheme.Brush("Glass.Meter.Track"), null, new Rect(0, 0, w, h), radius, radius);

        double level = Math.Clamp(Level, 0.0, 1.0);
        if (level <= 0) return;

        // Règle 7.6 : la couleur ne porte pas l'information seule — la LONGUEUR de la
        // barre est le signal ; la teinte ne fait qu'alerter sur la SATURATION, qui
        // reste le seul cas où l'utilisateur doit agir. En deçà, la barre porte le
        // dégradé violet → bleu de l'aura : le vumètre appartient visiblement à la
        // même famille que le halo, qu'il alimente (§7.11.3).
        Brush fill = level >= 0.85
            ? GlassTheme.Brush("Glass.State.Speaking")
            : MeterFill;

        // Jamais plus court qu'un rond : une capsule tronquée est illisible.
        double filled = Math.Max(h, w * level);
        dc.DrawRoundedRectangle(fill, null, new Rect(0, 0, filled, h), radius, radius);
    }

    /// <summary>Dégradé figé — aucune allocation au rendu (§7.5). Relatif à la boîte
    /// englobante, donc il s'étire avec le remplissage, exactement comme le
    /// `linear-gradient(90deg, …)` de la maquette.</summary>
    private static readonly Brush MeterFill = CreateFill();

    private static Brush CreateFill()
    {
        var brush = new LinearGradientBrush(
            Color.FromRgb(0x7C, 0x5C, 0xFF), Color.FromRgb(0x2E, 0xA6, 0xFF),
            new Point(0, 0.5), new Point(1, 0.5));
        brush.Freeze();
        return brush;
    }
}
