// UI/Glass/GlassScale.cs — ressort d'échelle du plan flottant (règle 10.2, §7.10.13).
//
// Le badge (§7.3), les bulles (§7.9.4) et la prise en main (DragLift) mettent tous une
// ScaleTransform à l'échelle avec le MÊME corps. Ils en avaient chacun une copie — et
// deux d'entre elles avaient interverti leurs 2ᵉ et 3ᵉ paramètres (`to`/`milliseconds`),
// si bien que `AnimateScale(null, 220, 0.97)` copié d'un fichier à l'autre compilait en
// signifiant autre chose (audit §2-O1). Une seule signature, ici.
using System;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace VoxLocal.UI.Glass;

/// <summary>Ressort d'échelle partagé par les trois surfaces flottantes (audit §2-O1).</summary>
internal static class GlassScale
{
    /// <summary>
    /// Anime <paramref name="scale"/> (les deux axes ensemble) jusqu'à <paramref name="to"/>.
    /// <paramref name="from"/> nul = depuis la valeur courante ; sinon depuis cette valeur.
    /// En mouvement réduit (règle 11.5), pose directement l'échelle finale sans ressort.
    /// </summary>
    /// <param name="onCompleted">Appelé à la fin du ressort. La garde <c>_held</c> de
    /// <see cref="DragLift"/> (§7.10.13, point 6 : ne pas lâcher le cache tant qu'une reprise
    /// de geste est en cours) RESTE chez l'appelant — ce helper ne connaît pas le geste.</param>
    public static void Animate(ScaleTransform scale, double? from, double to, double milliseconds,
                               Action? onCompleted = null)
    {
        if (!GlassEnvironment.AllowMotion)
        {
            scale.ScaleX = scale.ScaleY = to;
            onCompleted?.Invoke();
            return;
        }

        var animation = from is double start
            ? new DoubleAnimation(start, to, TimeSpan.FromMilliseconds(milliseconds))
            : new DoubleAnimation(to, TimeSpan.FromMilliseconds(milliseconds));
        animation.EasingFunction = SpringEase.Morph(milliseconds / 1000.0);
        if (onCompleted is not null)
            animation.Completed += (_, _) => onCompleted();
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
    }
}
