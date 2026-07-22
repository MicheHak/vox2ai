// UI/Controls/LevelMeter.cs — vumètre horizontal (§5.1.7, §7.5)
using System.Windows;
using System.Windows.Media;

namespace VoxLocal.UI.Controls;

/// <summary>
/// Barre de niveau horizontale. Aucune allocation au rendu (§7.5) : brosses
/// statiques figées. Jamais focusable (§7.2).
/// </summary>
public sealed class LevelMeter : FrameworkElement
{
    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(
        nameof(Level), typeof(double), typeof(LevelMeter),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Brush BackgroundBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x1F, 0x29, 0x37)));
    private static readonly Brush LowBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x22, 0xC5, 0x5E)));
    private static readonly Brush MidBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B)));
    private static readonly Brush HighBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44)));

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

        dc.DrawRoundedRectangle(BackgroundBrush, null, new Rect(0, 0, w, h), 3, 3);

        double level = Math.Clamp(Level, 0.0, 1.0);
        if (level <= 0) return;

        var brush = level < 0.60 ? LowBrush : level < 0.85 ? MidBrush : HighBrush;
        dc.DrawRoundedRectangle(brush, null, new Rect(0, 0, w * level, h), 3, 3);
    }

    private static Brush Frozen(Brush brush)
    {
        brush.Freeze();
        return brush;
    }
}
