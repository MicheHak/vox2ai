// UI/Glass/Squircle.cs — géométrie à coins continus (§7.10.3).
// Règle cardinale n° 2 de docs/liquid-glass-regles.md : un CornerRadius circulaire
// trahit immédiatement l'imitation. WPF ne sait dessiner que des coins circulaires
// (Border.CornerRadius) — d'où cette géométrie construite à la main.
//
// Approximation de la superellipse (n = 4) par des Béziers cubiques :
//   • les extrémités du coin sont posées à 1,5 × r du sommet (règle 6.1) ;
//   • les points de contrôle sont ramenés à 0,091 × a du sommet, valeur DÉRIVÉE
//     (et non tâtonnée) pour que le milieu de la Bézier tombe sur le point
//     diagonal de la superellipse : (4a − 3c)/8 = a·2^(−1/4) ⇒ c = 0,909 a.
// Les géométries sont figées et mises en cache par (largeur, hauteur, rayon)
// arrondis au quart d'unité — règle 13.3 (« PathGeometry générée + mise en cache »).
using System.Windows;
using System.Windows.Media;

namespace VoxLocal.UI.Glass;

internal static class Squircle
{
    /// <summary>Longueur du coin le long de chaque bord, en multiples du rayon.</summary>
    private const double Extension = 1.5;

    /// <summary>Fraction de « a » dont le point de contrôle s'écarte de l'extrémité
    /// vers le sommet du coin (il se retrouve donc à 0,091 a du sommet).</summary>
    private const double ControlRatio = 0.909;

    private const int MaxCacheEntries = 192;

    private static readonly Dictionary<(int W, int H, int R), Geometry> Cache = new();

    /// <summary>
    /// Rectangle à coins continus de <paramref name="width"/> × <paramref name="height"/>.
    /// Un rayon supérieur ou égal à la moitié du plus petit côté produit une CAPSULE
    /// (arcs exacts) : c'est une forme distincte de la superellipse (règle 6.1).
    /// </summary>
    internal static Geometry Get(double width, double height, double radius)
    {
        if (width <= 0 || height <= 0) return Geometry.Empty;

        var key = (W: Quantize(width), H: Quantize(height), R: Quantize(radius));
        if (Cache.TryGetValue(key, out var cached)) return cached;

        // Construit à partir des valeurs quantifiées : la géométrie mise en cache
        // correspond EXACTEMENT à sa clé (écart ≤ 0,125 unité, invisible).
        var geometry = Build(key.W / 4.0, key.H / 4.0, key.R / 4.0);
        geometry.Freeze();

        if (Cache.Count >= MaxCacheEntries) Cache.Clear();
        Cache[key] = geometry;
        return geometry;
    }

    /// <summary>
    /// Silhouette ONDULANTE — le « liquide » de Liquid Glass (§7.10.9). Chaque point
    /// est repoussé le long de sa normale d'une somme de deux sinusoïdes de périodes
    /// différentes (3 et 2 lobes) qui dérivent l'une par rapport à l'autre : le motif
    /// ne se répète jamais à l'œil et la forme respire au lieu de pulser.
    /// L'amplitude reste sous 2 % du petit côté — au-delà, ce n'est plus du verre,
    /// c'est une bulle de savon.
    /// Amplitude nulle ⇒ retour à la géométrie figée et mise en cache.
    /// </summary>
    internal static Geometry Outline(double width, double height, double radius,
        double phase, double amplitude)
    {
        if (amplitude < 0.05 || width <= 0 || height <= 0) return Get(width, height, radius);
        return Build(width, height, radius, phase, amplitude);
    }

    private static int Quantize(double value) => (int)Math.Round(Math.Max(0, value) * 4);

    private static StreamGeometry Build(double w, double h, double r, double phase = 0, double amplitude = 0)
    {
        double half = Math.Min(w, h) / 2;
        r = Math.Clamp(r, 0, half);

        var geometry = new StreamGeometry();
        using var ctx = geometry.Open();

        if (r >= half - 0.01)
        {
            BuildCapsule(ctx, w, h, half, phase, amplitude);
            return geometry;
        }

        // « a » : longueur occupée par le coin sur chaque bord. Le bornage à w/2 et
        // h/2 évite que deux coins voisins se chevauchent sur un élément étroit.
        double a = Math.Min(Extension * r, Math.Min(w / 2, h / 2));
        double c = (1 - ControlRatio) * a;   // distance point de contrôle ↔ sommet

        var f = new Warp(w, h, phase, amplitude);

        ctx.BeginFigure(f[a, 0], isFilled: true, isClosed: true);

        ctx.LineTo(f[w - a, 0], isStroked: true, isSmoothJoin: false);
        ctx.BezierTo(f[w - c, 0], f[w, c], f[w, a], true, true);

        ctx.LineTo(f[w, h - a], true, false);
        ctx.BezierTo(f[w, h - c], f[w - c, h], f[w - a, h], true, true);

        ctx.LineTo(f[a, h], true, false);
        ctx.BezierTo(f[c, h], f[0, h - c], f[0, h - a], true, true);

        ctx.LineTo(f[0, a], true, false);
        ctx.BezierTo(f[0, c], f[c, 0], f[a, 0], true, true);

        return geometry;
    }

    /// <summary>Capsule : arcs exacts au repos, Béziers équivalentes dès qu'il faut
    /// onduler (ArcTo ne sait pas se déformer).</summary>
    private static void BuildCapsule(StreamGeometryContext ctx, double w, double h, double r,
        double phase, double amplitude)
    {
        if (amplitude < 0.05)
        {
            var size = new Size(r, r);
            ctx.BeginFigure(new Point(r, 0), isFilled: true, isClosed: true);
            ctx.LineTo(new Point(w - r, 0), true, false);
            ctx.ArcTo(new Point(w, r), size, 0, false, SweepDirection.Clockwise, true, true);
            ctx.LineTo(new Point(w, h - r), true, false);
            ctx.ArcTo(new Point(w - r, h), size, 0, false, SweepDirection.Clockwise, true, true);
            ctx.LineTo(new Point(r, h), true, false);
            ctx.ArcTo(new Point(0, h - r), size, 0, false, SweepDirection.Clockwise, true, true);
            ctx.LineTo(new Point(0, r), true, false);
            ctx.ArcTo(new Point(r, 0), size, 0, false, SweepDirection.Clockwise, true, true);
            return;
        }

        const double K = 0.5523;   // approximation d'un quart de cercle par une Bézier
        double k = K * r;
        var f = new Warp(w, h, phase, amplitude);

        ctx.BeginFigure(f[r, 0], isFilled: true, isClosed: true);
        ctx.LineTo(f[w - r, 0], true, false);
        ctx.BezierTo(f[w - r + k, 0], f[w, r - k], f[w, r], true, true);
        ctx.LineTo(f[w, h - r], true, false);
        ctx.BezierTo(f[w, h - r + k], f[w - r + k, h], f[w - r, h], true, true);
        ctx.LineTo(f[r, h], true, false);
        ctx.BezierTo(f[r - k, h], f[0, h - r + k], f[0, h - r], true, true);
        ctx.LineTo(f[0, r], true, false);
        ctx.BezierTo(f[0, r - k], f[r - k, 0], f[r, 0], true, true);
    }

    /// <summary>Déplacement d'un point le long de sa normale, en fonction de son angle
    /// autour du centre. Structure (et non closure) : la construction d'une silhouette
    /// est appelée 30 fois par seconde et par surface.</summary>
    private readonly struct Warp
    {
        private readonly double _cx;
        private readonly double _cy;
        private readonly double _phase;
        private readonly double _amplitude;

        internal Warp(double w, double h, double phase, double amplitude)
        {
            _cx = w / 2;
            _cy = h / 2;
            _phase = phase;
            _amplitude = amplitude;
        }

        internal Point this[double x, double y]
        {
            get
            {
                if (_amplitude < 0.05) return new Point(x, y);

                double dx = x - _cx, dy = y - _cy;
                double length = Math.Sqrt(dx * dx + dy * dy);
                if (length < 0.001) return new Point(x, y);

                double angle = Math.Atan2(dy, dx);
                double push = _amplitude *
                    (0.62 * Math.Sin(3 * angle + _phase) +
                     0.38 * Math.Sin(2 * angle - 0.7 * _phase + 1.1));
                return new Point(x + dx / length * push, y + dy / length * push);
            }
        }
    }
}
