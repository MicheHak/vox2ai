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
        // barre est le signal ; la teinte ne fait qu'alerter sur la saturation.
        string token = level < 0.60 ? "Glass.State.Success"
            : level < 0.85 ? "Glass.State.Listening"
            : "Glass.State.Speaking";

        // Jamais plus court qu'un rond : une capsule tronquée est illisible.
        double filled = Math.Max(h, w * level);
        dc.DrawRoundedRectangle(GlassTheme.Brush(token), null, new Rect(0, 0, filled, h), radius, radius);
    }
}
