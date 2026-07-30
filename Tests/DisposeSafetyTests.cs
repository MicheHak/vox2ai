// §C1 (Annexe D 144) — l'arrêt ne tire pas le décodeur natif sous ses pieds.
//
// Deux mécanismes, deux tests. Le crash réel est une AccessViolationException non
// rattrapable : impossible à provoquer de façon déterministe sans un vrai modèle et une
// vraie course. Ce qu'on ancre, ce sont donc les DEUX invariants de synchronisation qui
// la rendent impossible :
//   1. SpeechEngine.Dispose libère l'instance finale SOUS _finalGate — donc il BLOQUE tant
//      qu'un décodage tient ce verrou (au lieu de disposer le natif en parallèle).
//   2. TranscriptionSession.Dispose n'aboutit qu'une fois FinalizeSession signalé — donc il
//      BLOQUE tant que la fin de session n'a pas rendu la main (au lieu de filer, laissant
//      App disposer le moteur pendant un décodage en vol).
// Sans le correctif, les deux Dispose rendent la main immédiatement : dans les deux tests
// c'est alors `dispose` qui gagne le WhenAny, et l'Assert.NotSame échoue. Aucun réseau,
// aucun micro, aucun modèle chargé.
using System.Reflection;
using VoxLocal.Core;
using Xunit;

namespace VoxLocal.Tests;

public class DisposeSafetyTests
{
    [Fact]
    public async Task SpeechEngineDispose_BloqueTantQueLeVerrouFinalEstTenu()
    {
        var engine = new SpeechEngine(TestLog.Create());
        object gate = typeof(SpeechEngine)
            .GetField("_finalGate", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(engine)!;

        // Un décodage final tient _finalGate — sur SON propre thread, pour que le nôtre
        // reste libre d'attendre en async (un Monitor ne franchit pas un `await`).
        using var tenu = new ManualResetEventSlim(false);
        using var relacher = new ManualResetEventSlim(false);
        var detenteur = Task.Run(() =>
        {
            lock (gate)          // == Monitor.Enter(_finalGate), ce que fait `lock` dans Dispose
            {
                tenu.Set();
                relacher.Wait();
            }
        });
        tenu.Wait();

        var dispose = Task.Run(() => engine.Dispose());
        // Sans le `lock (_finalGate)` dans Dispose, `dispose` se termine tout de suite et gagne.
        Assert.NotSame(dispose, await Task.WhenAny(dispose, Task.Delay(300)));

        relacher.Set();          // le détenteur relâche _finalGate
        Assert.Same(dispose, await Task.WhenAny(dispose, Task.Delay(TimeSpan.FromSeconds(2))));
        await dispose;           // propage toute exception éventuelle
        await detenteur;
    }

    [Fact]
    public async Task SessionDispose_AttendLaFinDeFinalizeSession()
    {
        // Dispose ne touche aucune dépendance tant que la session n'a pas démarré : on peut
        // la construire avec des dépendances nulles et n'exercer que la barrière _finalized.
        var session = new TranscriptionSession(null!, null!, null!, null!, null!, null!, null!, null!);
        var finalized = (ManualResetEventSlim)typeof(TranscriptionSession)
            .GetField("_finalized", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(session)!;

        // Simule une fin de session en cours (EndSession vient de réarmer l'événement).
        finalized.Reset();
        var dispose = Task.Run(() => session.Dispose());

        // Sans l'attente bornée dans Dispose, `dispose` se termine tout de suite et gagne.
        Assert.NotSame(dispose, await Task.WhenAny(dispose, Task.Delay(300)));

        finalized.Set();         // FinalizeSession termine son `finally`
        Assert.Same(dispose, await Task.WhenAny(dispose, Task.Delay(TimeSpan.FromSeconds(2))));
        await dispose;
    }
}
