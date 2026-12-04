// Ressort d'échelle partagé par le badge, la bulle et DragLift (audit §2-O1, lot J1).
//
// Pourquoi ce test existe : trois copies du même corps animaient une ScaleTransform, et
// deux d'entre elles avaient interverti leurs 2ᵉ et 3ᵉ paramètres (`to` / `milliseconds`),
// si bien qu'un appel copié d'un fichier à l'autre compilait en signifiant AUTRE CHOSE.
// La signature unique `GlassScale.Animate(scale, from, to, milliseconds)` supprime le
// piège ; ce test épingle l'ordre des paramètres — c'est le mouvement réduit qui le rend
// observable, la valeur finale y étant posée directement.
using System.Reflection;
using System.Threading;
using System.Windows.Media;
using System.Windows.Threading;
using VoxLocal.UI.Glass;
using Xunit;

namespace VoxLocal.Tests;

/// <summary>Collection « WPF » : ce test construit un visuel sur un thread STA ET mute
/// l'état statique partagé <see cref="GlassEnvironment"/> — sérialisé avec les autres
/// tests d'interface, jamais joué en parallèle.</summary>
[Collection("WPF")]
public class GlassScaleTests
{
    private static void RunOnStaThread(Action action)
    {
        Exception? captured = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { captured = ex; }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "Le thread STA ne s'est pas terminé.");
        if (captured is not null) throw captured;
    }

    /// <summary>Force GlassEnvironment.AllowMotion (setter privé) le temps d'une action,
    /// puis restaure la valeur d'origine — l'état est statique et partagé.</summary>
    private static void WithAllowMotion(bool value, Action action)
    {
        var setter = typeof(GlassEnvironment)
            .GetProperty(nameof(GlassEnvironment.AllowMotion),
                BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!
            .GetSetMethod(nonPublic: true)!;
        bool previous = GlassEnvironment.AllowMotion;
        setter.Invoke(null, new object[] { value });
        try { action(); }
        finally { setter.Invoke(null, new object[] { previous }); }
    }

    /// <summary>O1 — en mouvement réduit, l'échelle finale (`to`, le 3ᵉ paramètre) est posée
    /// directement sur les deux axes. Épingle l'ordre des paramètres : si `to` et
    /// `milliseconds` étaient de nouveau intervertis, l'échelle vaudrait 220, pas 0,97.</summary>
    [Fact]
    public void EnMouvementReduitLEchelleFinaleEstPoseeSurLesDeuxAxes()
    {
        RunOnStaThread(() => WithAllowMotion(false, () =>
        {
            var scale = new ScaleTransform(0.5, 0.5);
            GlassScale.Animate(scale, from: null, to: 0.97, milliseconds: 220);
            Assert.Equal(0.97, scale.ScaleX, 6);
            Assert.Equal(0.97, scale.ScaleY, 6);
        }));
    }

    /// <summary>Témoin : hors mouvement réduit, la même signature ARME un ressort au lieu de
    /// poser la valeur — sans quoi le badge et les bulles ne morphraient plus.</summary>
    [Fact]
    public void HorsMouvementReduitUnRessortEstArme()
    {
        RunOnStaThread(() => WithAllowMotion(true, () =>
        {
            var scale = new ScaleTransform(0.5, 0.5);
            GlassScale.Animate(scale, from: 0.92, to: 1.0, milliseconds: 420);
            Assert.True(scale.HasAnimatedProperties,
                "Hors mouvement réduit, GlassScale.Animate doit démarrer une animation " +
                "(BeginAnimation), pas poser l'échelle directement.");
        }));
    }

    /// <summary>Le retour de fin est honoré même en mouvement réduit (l'échelle est atteinte
    /// aussitôt) : c'est ce que la remise du cache de DragLift attend — sa garde `_held`
    /// restant, elle, chez l'appelant (§7.10.13, point 6).</summary>
    [Fact]
    public void EnMouvementReduitLeRetourDeFinEstAppele()
    {
        RunOnStaThread(() => WithAllowMotion(false, () =>
        {
            var scale = new ScaleTransform(0.5, 0.5);
            bool completed = false;
            GlassScale.Animate(scale, from: null, to: 1.0, milliseconds: 100,
                onCompleted: () => completed = true);
            Assert.True(completed, "Le retour onCompleted doit être appelé même sans ressort.");
        }));
    }
}
