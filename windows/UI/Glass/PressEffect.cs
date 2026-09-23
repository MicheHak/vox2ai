// UI/Glass/PressEffect.cs — retour d'appui (§7.10.5).
// Règle 10.3 : « Press : scale 1 → 0,97 + montée du highlight interne, 100-150 ms. »
// Règle 2.6 : au clic, le matériau s'illumine DE L'INTÉRIEUR, depuis le point de contact.
//
// Pourquoi une classe et pas un Storyboard dans le style : WPF fige les Freezable
// déclarés dans un ControlTemplate ; animer un ScaleTransform ainsi déclaré lève
// « Cannot animate on an immutable object instance ». La transformation est donc créée
// ici, sur l'élément lui-même, à la première pression.
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace VoxLocal.UI.Glass;

public static class PressEffect
{
    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
        "Enabled", typeof(bool), typeof(PressEffect), new PropertyMetadata(false, OnEnabledChanged));

    public static void SetEnabled(DependencyObject element, bool value) => element.SetValue(EnabledProperty, value);

    public static bool GetEnabled(DependencyObject element) => (bool)element.GetValue(EnabledProperty);

    private static void OnEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element) return;

        element.PreviewMouseLeftButtonDown -= OnDown;
        element.PreviewMouseLeftButtonUp -= OnUp;
        element.MouseLeave -= OnLeave;

        if (!(bool)e.NewValue) return;

        element.PreviewMouseLeftButtonDown += OnDown;
        element.PreviewMouseLeftButtonUp += OnUp;
        element.MouseLeave += OnLeave;
    }

    private static void OnDown(object sender, MouseButtonEventArgs e)
    {
        var element = (FrameworkElement)sender;
        Animate(element, 0.97, 130, SpringEase.Press(0.13));

        // La lueur se propage dans l'élément de verre qui porte le contrôle (règle 2.6).
        if (FindSurface(element) is { } surface)
            surface.Illuminate(e.GetPosition(surface));
    }

    private static void OnUp(object sender, MouseButtonEventArgs e)
        => Animate((FrameworkElement)sender, 1.0, 260, SpringEase.Morph(0.26));

    private static void OnLeave(object sender, MouseEventArgs e)
        => Animate((FrameworkElement)sender, 1.0, 260, SpringEase.Morph(0.26));

    private static void Animate(FrameworkElement element, double target, double milliseconds, IEasingFunction ease)
    {
        var scale = EnsureScale(element);
        if (!GlassEnvironment.AllowMotion)
        {
            scale.ScaleX = scale.ScaleY = target;
            return;
        }

        var animation = new DoubleAnimation(target, TimeSpan.FromMilliseconds(milliseconds)) { EasingFunction = ease };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
    }

    private static ScaleTransform EnsureScale(FrameworkElement element)
    {
        if (element.RenderTransform is ScaleTransform existing && !existing.IsFrozen) return existing;

        var scale = new ScaleTransform(1, 1);
        element.RenderTransformOrigin = new Point(0.5, 0.5);
        element.RenderTransform = scale;
        return scale;
    }

    private static GlassSurface? FindSurface(DependencyObject element)
    {
        for (var node = element; node is not null; node = VisualTreeHelper.GetParent(node))
            if (node is GlassSurface surface)
                return surface;
        return null;
    }
}
