// UI/Controls/MicWaveform.cs — l'onde de l'écran ② du parcours (§17.4 ②, maquette
// `Micro.dc.html`).
//
// Pourquoi un contrôle de plus, alors que `LevelMeter` existe ? Parce qu'ils ne disent pas
// la même chose. `LevelMeter` est une CAPSULE horizontale de 10 px : elle rend une valeur,
// et c'est ce qu'il faut dans une ligne de réglages (§5.1.7). L'écran ② du parcours, lui,
// demande à quelqu'un de parler pour la première fois dans un micro qu'il ne sait pas
// encore branché : la maquette y met une onde de 440 × 96, parce que la seule chose qui
// convainc à ce moment-là est de VOIR sa voix bouger. La relecture du 14/09/2026 a
// constaté l'écart (A05) : un rail de 420 × 10 à la place de l'onde.
//
// Deux règles, et elles sont le contraire d'un décor :
//
//   1. AUCUNE HORLOGE. Les barres ne respirent pas toutes seules : leur hauteur vient du
//      RMS réel (§7.5), et d'un profil FIGÉ par barre qui donne sa forme à l'onde. Une
//      animation autonome montrerait quelque chose bouger devant un micro muet — c'est
//      exactement le mensonge d'écran que le §17.5 refuse, et la leçon de l'Annexe D 116
//      (« badge calme ») le dit déjà pour une autre horloge.
//   2. AUCUNE ALLOCATION AU RENDU (§7.5). Les brosses viennent des jetons figés de
//      `GlassTheme` ; la géométrie est calculée par une fonction PURE, testée sans fenêtre.

using System.Windows;
using System.Windows.Media;
using VoxLocal.UI.Glass;

namespace VoxLocal.UI.Controls;

/// <summary>
/// L'onde multibarre de l'écran ② (§17.4, ②). Jamais focusable (§7.2), jamais animée
/// d'elle-même : c'est la voix qui la fait bouger.
/// </summary>
public sealed class MicWaveform : FrameworkElement
{
    /// <summary>Le nombre de barres, celui de la maquette `Micro.dc.html`.</summary>
    public const int BarCount = 29;

    /// <summary>La largeur d'une barre et l'espace entre deux, en pixels.</summary>
    private const double BarWidth = 5;
    private const double Gap = 10;

    /// <summary>La CRÊTE de l'onde au repos : elle ne disparaît pas dans le silence, elle
    /// s'abaisse. Une onde absente se lirait « c'est cassé » ; une onde haute devant un
    /// micro muet mentirait.</summary>
    public const double RestShare = 0.10;

    /// <summary>Le plancher visuel d'une barre : aucune ne s'efface tout à fait, sans quoi
    /// l'onde se réduirait à une poignée de points au centre.</summary>
    public const double VisualFloor = 0.03;

    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(
        nameof(Level), typeof(double), typeof(MicWaveform),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public MicWaveform()
    {
        Focusable = false;
    }

    /// <summary>Niveau normalisé 0..1 — le RMS déjà calculé sur le thread audio (§7.5),
    /// à la même échelle que le vumètre des paramètres (§5.1.7).</summary>
    public double Level
    {
        get => (double)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    /// <summary>
    /// La part de hauteur d'une barre, de 0 à 1. Fonction PURE, testée sans fenêtre.
    ///
    /// <para>Le profil est une cloche : les barres du centre montent plus haut que celles
    /// des bords, comme dans la maquette. Il est FIXE — la fonction ne prend aucun temps en
    /// paramètre, et c'est le <paramref name="niveau"/> qui fait bouger l'onde, lui seul.
    /// Un micro muet donne donc une onde BASSE mais reconnaissable, et une voix la
    /// soulève ; rien ne bouge de soi-même.</para>
    /// </summary>
    /// <param name="index">Le rang de la barre, de 0 à <paramref name="total"/> − 1.</param>
    /// <param name="total">Le nombre de barres.</param>
    /// <param name="niveau">Le RMS normalisé 0..1 ; hors bornes, il est ramené dedans.</param>
    public static double BarShare(int index, int total, double level)
    {
        if (total <= 1) return RestShare;

        // Une mesure aberrante (NaN) vaut zéro plutôt que de faire jeter : un vumètre ne
        // doit pas pouvoir interrompre le parcours — même doctrine que `MicCheck.Verdict`.
        var bound = double.IsNaN(level) ? 0.0 : Math.Clamp(level, 0.0, 1.0);

        // La cloche : 1 au centre, ~0,25 aux extrémités. `Math.Cos` sur un demi-tour donne
        // la courbe sans table ni allocation.
        var position = (index / (double)(total - 1) * 2.0) - 1.0;      // −1 … +1
        var bell = 0.25 + (0.75 * Math.Cos(position * Math.PI / 2.0));

        // L'amplitude va de la crête au repos à la pleine hauteur ; la cloche la répartit.
        var amplitude = RestShare + (bound * (1.0 - RestShare));
        return Math.Clamp(amplitude * bell, VisualFloor, 1.0);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = (BarCount * BarWidth) + ((BarCount - 1) * Gap);
        var height = double.IsInfinity(availableSize.Height) ? 96 : availableSize.Height;
        return new Size(width, height);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        var brush = Level >= 0.85 ? GlassTheme.Brush("Glass.State.Speaking") : GlassTheme.EnergyFill;
        var step = (BarWidth + Gap);
        var start = (w - ((BarCount * BarWidth) + ((BarCount - 1) * Gap))) / 2.0;
        var radius = BarWidth / 2.0;

        for (var i = 0; i < BarCount; i++)
        {
            var height = Math.Max(BarWidth, h * BarShare(i, BarCount, Level));
            var x = start + (i * step);
            var y = (h - height) / 2.0;
            drawingContext.DrawRoundedRectangle(
                brush, null, new Rect(x, y, BarWidth, height), radius, radius);
        }
    }
}
