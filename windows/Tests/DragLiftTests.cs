// Prise en main d'une fenêtre flottante (§7.10.13).
//
// Le geste lui-même — DragMove(), boucle modale de Windows, fenêtre à couches — ne se
// teste pas sans mains. Mais il repose sur une promesse qui, elle, est arithmétique :
// **le pixel sous le curseur reste sous le curseur pendant la réduction**. C'est le seul
// point qui distingue une prise en main d'un sursaut, et il tient entièrement dans le
// choix de l'origine. D'où une fonction pure, `DragLift.OriginFor`, et ce test — même
// raison qu'au lot 19 (`BuildInvocation`) et au lot 20 (`ShouldAutoCorrect`) : ce qui
// décide ne doit pas vivre au milieu d'un geste qu'on ne peut pas rejouer.
using System.Windows;
using System.Windows.Media;
using VoxLocal.UI.Glass;
using Xunit;

namespace VoxLocal.Tests;

public class DragLiftTests
{
    /// <summary>Dimensions réelles du plan d'une bulle : 376 de large + 2 × 28 de marge
    /// d'ombre, hauteur typique après rendu.</summary>
    private static readonly Size Plane = new(432, 264);

    [Theory]
    [InlineData(216, 40)]     // poignée de la bulle, au centre en haut
    [InlineData(40, 40)]      // coin haut-gauche de la poignée
    [InlineData(400, 20)]     // près du bord droit
    [InlineData(216, 132)]    // plein centre
    [InlineData(0, 0)]        // coin exact
    [InlineData(432, 264)]    // coin opposé exact
    public void LePointDePrehensionNeBougePasPendantLaReduction(double x, double y)
    {
        var grab = new Point(x, y);
        var origin = DragLift.OriginFor(grab, Plane);

        // WPF convertit RenderTransformOrigin (normalisée) en centre absolu de la
        // transformation : c'est exactement ce calcul-là qu'on rejoue ici.
        var transform = new ScaleTransform(
            DragLift.GrabScale, DragLift.GrabScale,
            origin.X * Plane.Width, origin.Y * Plane.Height);

        var moved = transform.Transform(grab);
        Assert.Equal(grab.X, moved.X, 6);
        Assert.Equal(grab.Y, moved.Y, 6);
    }

    /// <summary>
    /// Une contraction vers un point INTÉRIEUR envoie le rectangle strictement dans
    /// lui-même : quel que soit le point saisi, rien ne peut sortir de la fenêtre. C'est
    /// ce qui autorise à mettre l'échelle sur le plan — la racine visuelle — sans risquer
    /// de faire rogner l'aura par le bord de la fenêtre (§7.11.4, piège 1).
    /// </summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(432, 264)]
    [InlineData(216, 40)]
    public void RienNeSortDuPlanPendantLaReduction(double x, double y)
    {
        var origin = DragLift.OriginFor(new Point(x, y), Plane);
        var transform = new ScaleTransform(
            DragLift.GrabScale, DragLift.GrabScale,
            origin.X * Plane.Width, origin.Y * Plane.Height);

        var box = transform.TransformBounds(new Rect(0, 0, Plane.Width, Plane.Height));
        Assert.True(box.Left >= -0.001, $"débordement à gauche : {box.Left:0.###}");
        Assert.True(box.Top >= -0.001, $"débordement en haut : {box.Top:0.###}");
        Assert.True(box.Right <= Plane.Width + 0.001, $"débordement à droite : {box.Right:0.###}");
        Assert.True(box.Bottom <= Plane.Height + 0.001, $"débordement en bas : {box.Bottom:0.###}");
    }

    /// <summary>Un point hors du plan (souris déjà partie entre l'appui et la lecture)
    /// ne doit pas produire une origine hors bornes : la contraction s'ancrerait à
    /// l'extérieur et la fenêtre sauterait sous la main.</summary>
    [Theory]
    [InlineData(-50, 500, 0.0, 1.0)]
    [InlineData(9999, -9999, 1.0, 0.0)]
    public void UnPointHorsDuPlanEstRameneDansLesBornes(double x, double y, double ox, double oy)
    {
        var origin = DragLift.OriginFor(new Point(x, y), Plane);
        Assert.Equal(ox, origin.X, 6);
        Assert.Equal(oy, origin.Y, 6);
    }

    /// <summary>Plan non encore mesuré (fenêtre affichée mais pas encore passée par une
    /// passe de layout) : le centre est le seul repli qui ne déforme rien. Une division
    /// par zéro donnerait NaN, et un `RenderTransformOrigin` NaN fait disparaître la
    /// fenêtre entière.</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(432, 0)]
    public void UnPlanNonMesureRetombeSurLeCentre(double w, double h)
    {
        var origin = DragLift.OriginFor(new Point(10, 10), new Size(w, h));
        Assert.Equal(0.5, origin.X, 6);
        Assert.Equal(0.5, origin.Y, 6);
    }

    /// <summary>La réduction doit se voir sans que la fenêtre cesse d'être reconnaissable.
    /// Borne posée dans la spec, pas dans un commentaire : c'est le genre de constante
    /// qu'on « ajuste un peu » jusqu'à ce qu'elle ne veuille plus rien dire.</summary>
    [Fact]
    public void LEchelleDePrehensionResteDansSaFourchette()
    {
        Assert.InRange(DragLift.GrabScale, 0.80, 0.92);
    }
}
