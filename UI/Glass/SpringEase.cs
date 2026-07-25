// UI/Glass/SpringEase.cs — oscillateur amorti (§7.10.5).
// Règle 10.1 : « Spring, jamais linéaire ni ease-in-out. Un cubic-ease sur du verre
// fait site web, pas OS. » WPF n'a pas de ressort natif (règle 13.3) — le voici.
//
// Réglages de référence (règle 10.2) :
//   • morphs / apparitions : Response 0,35 s — Damping 0,8
//   • retour d'appui       : Response 0,15 s — Damping 0,55
using System.Windows;
using System.Windows.Media.Animation;

namespace VoxLocal.UI.Glass;

public sealed class SpringEase : EasingFunctionBase
{
    public static readonly DependencyProperty ResponseProperty = DependencyProperty.Register(
        nameof(Response), typeof(double), typeof(SpringEase), new PropertyMetadata(0.35));

    public static readonly DependencyProperty DampingProperty = DependencyProperty.Register(
        nameof(Damping), typeof(double), typeof(SpringEase), new PropertyMetadata(0.80));

    public static readonly DependencyProperty DurationSecondsProperty = DependencyProperty.Register(
        nameof(DurationSeconds), typeof(double), typeof(SpringEase), new PropertyMetadata(0.5));

    public SpringEase()
    {
        // EasingFunctionBase applique EasingMode par-dessus EaseInCore ; le mode
        // EaseOut inverserait la courbe. La nôtre EST déjà la réponse complète.
        EasingMode = EasingMode.EaseIn;
    }

    /// <summary>Période propre du ressort, en secondes.</summary>
    public double Response
    {
        get => (double)GetValue(ResponseProperty);
        set => SetValue(ResponseProperty, value);
    }

    /// <summary>Coefficient d'amortissement ζ : &lt; 1 rebondit, ≥ 1 se pose sans dépassement.</summary>
    public double Damping
    {
        get => (double)GetValue(DampingProperty);
        set => SetValue(DampingProperty, value);
    }

    /// <summary>Durée réelle de l'animation qui porte ce ressort — sert à convertir
    /// le temps normalisé (0..1) fourni par WPF en secondes physiques.</summary>
    public double DurationSeconds
    {
        get => (double)GetValue(DurationSecondsProperty);
        set => SetValue(DurationSecondsProperty, value);
    }

    protected override double EaseInCore(double normalizedTime)
    {
        double t = normalizedTime * Math.Max(0.05, DurationSeconds);
        double zeta = Math.Clamp(Damping, 0.05, 2.0);
        double w0 = 2 * Math.PI / Math.Max(0.05, Response);

        if (zeta < 1.0)
        {
            double wd = w0 * Math.Sqrt(1 - zeta * zeta);
            return 1 - Math.Exp(-zeta * w0 * t) * (Math.Cos(wd * t) + zeta * w0 / wd * Math.Sin(wd * t));
        }

        // Amortissement critique : pas de dépassement (utile en « mouvement réduit »).
        return 1 - Math.Exp(-w0 * t) * (1 + w0 * t);
    }

    protected override Freezable CreateInstanceCore() => new SpringEase();

    /// <summary>Ressort de morphing (règle 10.2) prêt à figer pour une durée donnée.</summary>
    internal static SpringEase Morph(double durationSeconds) => Create(0.35, 0.80, durationSeconds);

    /// <summary>Ressort de retour d'appui (règle 10.2).</summary>
    internal static SpringEase Press(double durationSeconds) => Create(0.15, 0.55, durationSeconds);

    private static SpringEase Create(double response, double damping, double durationSeconds)
    {
        var ease = new SpringEase
        {
            Response = response,
            // Règle 11.5 : « mouvement réduit » → propriétés élastiques désactivées.
            Damping = GlassEnvironment.AllowMotion ? damping : 1.0,
            DurationSeconds = durationSeconds,
        };
        ease.Freeze();
        return ease;
    }
}
