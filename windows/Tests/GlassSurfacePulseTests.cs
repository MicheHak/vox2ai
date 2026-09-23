// Test de l'ordre des gardes de GlassSurface.SetAura (§7.11.5, P2, Annexe D 143).
//
// Pourquoi ce test existe : en « mouvement réduit » l'aura doit rester FIGÉE, et figée
// veut dire *sans horloge* — pas seulement sans rotation. Le défaut P2 était un ordre
// de gardes : SetAura appelait StartPulse() AVANT de tester !AllowMotion, si bien que
// l'impulsion 24 Hz tournait en permanence sur un halo immobile, chez précisément
// l'utilisateur que la règle 11.5 protège. C'est invisible à la compilation et au
// démarrage ; il faut simuler le mouvement réduit pour le voir.
//
// La suspension elle-même (le repos des bulles, P1) est vérifiée à part au lot A3.
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using VoxLocal.UI.Glass;
using Xunit;

namespace VoxLocal.Tests;

/// <summary>Collection « WPF » : ce test construit un visuel sur un thread STA ET mute
/// l'état statique partagé <see cref="GlassEnvironment"/> — il doit être sérialisé avec
/// les autres tests d'interface, jamais joué en parallèle.</summary>
[Collection("WPF")]
public class GlassSurfacePulseTests
{
    private static readonly Color Primary = Color.FromRgb(0x7C, 0x5C, 0xFF);
    private static readonly Color Secondary = Color.FromRgb(0x2E, 0xA6, 0xFF);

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

    /// <summary>
    /// P2 (§7.11.5) — en mouvement réduit, poser une aura d'énergie ne doit PAS démarrer
    /// l'horloge 24 Hz : le halo est figé, donc il n'y a rien à recalculer. C'est
    /// exactement ce que l'ancien ordre des gardes violait.
    /// </summary>
    [Fact]
    public void EnMouvementReduitLAuraNeDemarrePasDHorloge()
    {
        RunOnStaThread(() => WithAllowMotion(false, () =>
        {
            var surface = new GlassSurface();
            surface.SetAura(Primary, Secondary, 0.5);
            Assert.False(surface.IsPulseRunning,
                "En mouvement réduit, SetAura a laissé tourner l'horloge 24 Hz sur un " +
                "halo figé (§7.11.5, P2) — StartPulse() est appelé avant la garde !AllowMotion.");
        }));
    }

    /// <summary>Témoin : hors mouvement réduit, la même aura DOIT animer — sans quoi le
    /// correctif aurait éteint l'ondulation pour tout le monde.</summary>
    [Fact]
    public void HorsMouvementReduitLAuraAnimeToujours()
    {
        RunOnStaThread(() => WithAllowMotion(true, () =>
        {
            var surface = new GlassSurface();
            surface.SetAura(Primary, Secondary, 0.5);
            Assert.True(surface.IsPulseRunning,
                "Hors mouvement réduit, une aura d'énergie doit démarrer l'horloge de rendu.");
        }));
    }
}
