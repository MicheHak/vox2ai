// Test du repos des bulles (§7.11.3, P1, Annexe D 143 — lot A, tâche A3).
//
// Pourquoi ce test existe : une bulle de note est PERSISTANTE, et « seule la plus récente
// respire ». Les précédentes doivent garder leur halo mais FIGÉ — figé voulant dire *sans
// horloge*. Le défaut P1 (Annexe D 116) était que « figé à 0,16 » ne valait que pour
// l'intensité : les deux horloges de rendu (le verre à 24 Hz, l'aura à 20 Hz avec ses
// deux BlurEffect) continuaient de tourner indéfiniment sur chaque bulle au repos —
// jusqu'à dix horloges pour cinq bulles. Le correctif branche la suspension sur le repos.
//
// C'est invisible à la compilation : il faut construire une vraie bulle, la poser au
// repos, laisser passer le délai de gel (~600 ms, la transition d'énergie dure 520 ms) et
// observer les deux horloges via InternalsVisibleTo.
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using VoxLocal.Core;
using VoxLocal.Services;
using VoxLocal.UI;
using VoxLocal.UI.Glass;
using Xunit;

namespace VoxLocal.Tests;

/// <summary>Collection « WPF » : construit un visuel sur un thread STA et mute l'état
/// statique partagé <see cref="GlassEnvironment"/> — sérialisé avec les autres tests
/// d'interface, jamais joué en parallèle.</summary>
[Collection("WPF")]
public class NoteBubbleRestTests
{
    private static void RunOnStaThread(Action action)
    {
        Exception? captured = null;
        var thread = new Thread(() =>
        {
            try
            {
                if (Application.Current is null)
                {
                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    app.Resources.MergedDictionaries.Add(new ResourceDictionary
                    {
                        Source = new Uri("pack://application:,,,/VoxLocal;component/UI/Glass/Theme.xaml"),
                    });
                }
                action();
            }
            catch (Exception ex) { captured = ex; }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "Le thread STA ne s'est pas terminé.");
        if (captured is not null) throw captured;
    }

    /// <summary>Force matériau/aura/mouvement actifs le temps du test — sans eux, aucune
    /// horloge ne démarre et l'observation n'aurait aucun sens (setters privés, état
    /// statique partagé : on restaure les valeurs d'origine).</summary>
    private static void WithGlass(Action action)
    {
        bool motion = SetGlassFlag(nameof(GlassEnvironment.AllowMotion), true);
        bool aura = SetGlassFlag(nameof(GlassEnvironment.AllowAura), true);
        try { action(); }
        finally
        {
            SetGlassFlag(nameof(GlassEnvironment.AllowMotion), motion);
            SetGlassFlag(nameof(GlassEnvironment.AllowAura), aura);
        }
    }

    private static bool SetGlassFlag(string name, bool value)
    {
        var prop = typeof(GlassEnvironment).GetProperty(name,
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!;
        bool previous = (bool)prop.GetValue(null)!;
        prop.GetSetMethod(nonPublic: true)!.Invoke(null, new object[] { value });
        return previous;
    }

    private static NoteBubbleWindow NewBubble(string text)
    {
        var log = TestLog.Create();
        var settings = new SettingsService(log);
        settings.Load();
        return new NoteBubbleWindow(log, settings, new TextInjector(log), null, null, null, text);
    }

    /// <summary>Vide la file du Dispatcher au moins une fois (priorité Background).</summary>
    private static void Pump()
        => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);

    /// <summary>Fait tourner une boucle de messages IMBRIQUÉE pendant une durée réelle :
    /// c'est le seul moyen de laisser un DispatcherTimer (le gel armé à 600 ms) s'écouler
    /// ET une DoubleAnimation d'énergie progresser dans un test.</summary>
    private static void PumpFor(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(milliseconds),
        };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    private static void SimulateHover(NoteBubbleWindow bubble)
    {
        // Le survol réel : OnSurfaceEnter n'utilise ni sender ni e, on peut l'invoquer
        // directement — c'est le chemin exact qui doit précéder le réveil à 0,78.
        var onEnter = typeof(NoteBubbleWindow).GetMethod("OnSurfaceEnter",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        onEnter.Invoke(bubble, new object?[] { bubble, null });
    }

    /// <summary>
    /// §7.11.3 (P1) — une bulle NON-récente au repos gèle ses deux horloges après la
    /// transition, et les reprend au survol. C'est exactement ce que la divergence D116
    /// laissait tourner à vide.
    /// </summary>
    [Fact]
    public void UneBulleNonRecenteGeleSesHorlogesAuReposEtLesReprendAuSurvol()
    {
        RunOnStaThread(() => WithGlass(() =>
        {
            var bubble = NewBubble("Texte au repos.");
            bubble.Show();
            bubble.UpdateLayout();

            var root = (GlassSurface)bubble.FindName("Root");
            var aura = (AuraLayer)bubble.FindName("Aura");

            // 1) La plus récente respire : ses deux horloges tournent.
            bubble.IsNewest = true;
            bubble.SetLiving(true);
            PumpFor(300);   // laisse l'animation d'énergie de l'aura franchir 0,005
            Assert.True(root.IsPulseRunning, "La plus récente doit faire tourner l'horloge du verre.");
            Assert.True(aura.IsClockRunning, "La plus récente doit faire tourner l'horloge de l'aura.");

            // 2) Devenue non-récente : le gel s'ARME, mais ne prend qu'APRÈS la transition.
            bubble.IsNewest = false;
            bubble.SetLiving(false);
            Assert.True(root.IsPulseRunning,
                "Pendant la transition de repos (~520 ms), l'horloge du verre tourne encore.");

            // 3) Après le délai (~600 ms) : les DEUX horloges sont gelées.
            PumpFor(900);
            Assert.False(root.IsPulseRunning,
                "Au repos, une bulle non-récente doit geler l'horloge du verre (§7.11.3, P1).");
            Assert.False(aura.IsClockRunning,
                "Au repos, une bulle non-récente doit geler l'horloge de l'aura (§7.11.3, P1).");

            // 4) Le survol dégèle : les deux horloges repartent.
            SimulateHover(bubble);
            Pump();
            Assert.True(root.IsPulseRunning, "Le survol doit redémarrer l'horloge du verre.");
            Assert.True(aura.IsClockRunning, "Le survol doit redémarrer l'horloge de l'aura.");

            bubble.Close();
        }));
    }

    /// <summary>
    /// §7.11.3 — témoin : la bulle la PLUS RÉCENTE n'est jamais gelée, même passé le délai.
    /// « Seule la plus récente respire » est un choix d'interface, pas un oubli. Sans la
    /// garde, un gel armé par erreur l'éteindrait après 600 ms.
    /// </summary>
    [Fact]
    public void LaBullePlusRecenteNEstJamaisGelee()
    {
        RunOnStaThread(() => WithGlass(() =>
        {
            var bubble = NewBubble("Texte récent.");
            bubble.Show();
            bubble.UpdateLayout();

            var root = (GlassSurface)bubble.FindName("Root");
            var aura = (AuraLayer)bubble.FindName("Aura");

            bubble.IsNewest = true;
            bubble.SetLiving(true);
            PumpFor(900);   // bien au-delà du délai de gel

            Assert.True(root.IsPulseRunning,
                "La bulle la plus récente ne doit jamais geler l'horloge du verre (§7.11.3).");
            Assert.True(aura.IsClockRunning,
                "La bulle la plus récente ne doit jamais geler l'horloge de l'aura (§7.11.3).");

            bubble.Close();
        }));
    }

    /// <summary>Lit une minuterie privée de la bulle (champs déclarés dans les partiels
    /// `xaml.cs` et `Reveal.cs` : même type, même réflexion).</summary>
    private static DispatcherTimer? Minuterie(NoteBubbleWindow bubble, string champ)
        => (DispatcherTimer?)typeof(NoteBubbleWindow)
            .GetField(champ, BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(bubble);

    private static void Appeler(NoteBubbleWindow bubble, string methode, params object?[] args)
        => typeof(NoteBubbleWindow)
            .GetMethod(methode, BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(bubble, args);

    /// <summary>Une minuterie nulle ou arrêtée : les deux valent « pas armée ».</summary>
    private static bool EstArmee(NoteBubbleWindow bubble, string champ)
        => Minuterie(bubble, champ)?.IsEnabled == true;

    /// <summary>
    /// PLAN-25 §3.7 — après <c>Close()</c>, aucune des trois minuteries de la bulle n'est
    /// armée. Elles s'auto-arrêtaient bien, mais seulement à leur prochain tick (≤ 1,1 s) :
    /// une fenêtre fermée restait donc jusqu'à une seconde dans la file du Dispatcher.
    /// Le test arme les trois — compteur d'attente (§7.14.6), gel du repos (§7.11.3) et
    /// retombée de la rangée d'actions (§7.9.7) — puis ferme sans laisser tourner le
    /// Dispatcher : sans l'arrêt explicite dans <c>OnClosed</c>, elles sont encore armées.
    /// </summary>
    [Fact]
    public void LaFermetureArreteLesTroisMinuteriesDeLaBulle()
    {
        RunOnStaThread(() => WithGlass(() =>
        {
            var bubble = NewBubble("Texte à fermer.");
            bubble.Show();
            bubble.UpdateLayout();

            // 1) Armer les trois, par les chemins réels.
            //    • la rangée d'actions naît REPLIÉE (§7.9.7) : seule une bulle qui l'a
            //      d'abord montrée peut armer sa retombée — une occupation la montre,
            //      la fin de l'occupation arme les 260 ms ;
            //    • `SetWorkingStage` pose le compteur de secondes (§7.14.6) ;
            //    • `ArmMotionRest` demande le gel, réservé aux bulles non-récentes.
            Appeler(bubble, "SetBusy", true);
            Appeler(bubble, "SetWorkingStage", "Préparation", "Fg.Muted", "Préparation");
            Appeler(bubble, "SetBusy", false);
            bubble.IsNewest = false;
            Appeler(bubble, "ArmMotionRest");

            Assert.True(EstArmee(bubble, "_stageClock"), "Le compteur d'attente doit être armé.");
            Assert.True(EstArmee(bubble, "_restTimer"), "Le gel du repos doit être armé.");
            Assert.True(EstArmee(bubble, "_actionsTimer"), "La retombée des actions doit être armée.");

            // 2) Fermer, sans pomper le Dispatcher : aucune minuterie n'a pu tiquer
            //    d'elle-même (260 ms, 600 ms et 1 s d'intervalle).
            bubble.Close();

            Assert.False(EstArmee(bubble, "_stageClock"),
                "OnClosed doit arrêter le compteur d'attente (PLAN-25 §3.7).");
            Assert.False(EstArmee(bubble, "_restTimer"),
                "OnClosed doit arrêter le gel du repos (PLAN-25 §3.7).");
            Assert.False(EstArmee(bubble, "_actionsTimer"),
                "OnClosed doit arrêter la retombée des actions (PLAN-25 §3.7).");
        }));
    }
}
