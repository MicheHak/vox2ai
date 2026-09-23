// §C1 (Annexe D 144) — l'arrêt ne tire pas le décodeur natif sous ses pieds.
//
// Trois mécanismes, quatre tests. Le crash réel est une AccessViolationException non
// rattrapable : impossible à provoquer de façon déterministe sans un vrai modèle et une
// vraie course. Ce qu'on ancre, ce sont donc les TROIS invariants de synchronisation qui
// la rendent impossible :
//   1. SpeechEngine.Dispose libère l'instance finale SOUS _finalGate — donc il BLOQUE tant
//      qu'un décodage tient ce verrou (au lieu de disposer le natif en parallèle).
//   2. TranscriptionSession.Dispose n'aboutit qu'une fois FinalizeSession signalé — donc il
//      BLOQUE tant que la fin de session n'a pas rendu la main (au lieu de filer, laissant
//      App disposer le moteur pendant un décodage en vol).
//   3. DecodeFinal/DecodePartial lisent la référence au recognizer SOUS ce même verrou
//      (§5.6, Annexe D 159) — donc un décodage BLOQUE au lieu de partir avec une référence
//      que Dispose peut libérer entre la lecture du champ et l'entrée dans le verrou.
// Sans les correctifs, chaque appel rend la main immédiatement : c'est alors lui qui gagne
// le WhenAny, et l'Assert.NotSame échoue. Aucun réseau, aucun micro, aucun modèle chargé.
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

    // §5.6 (Annexe D 159) — mécanisme 3 : la lecture du champ est SOUS le verrou.
    //
    // Preuve observable sans modèle chargé : le champ vaut null, donc AVANT le correctif
    // DecodeFinal levait « Moteur non chargé » sans jamais toucher au verrou — il rendait
    // la main tout de suite, verrou tenu ou non, et gagnait le WhenAny. APRÈS, il doit
    // d'abord entrer dans _finalGate : verrou tenu ailleurs ⇒ il attend. Et le
    // comportement observable ne change pas — une fois le verrou obtenu, même exception.
    [Fact]
    public async Task DecodeFinal_NAtteintLeChampQuUneFoisLeVerrouObtenu()
    {
        var engine = new SpeechEngine(TestLog.Create());
        object gate = typeof(SpeechEngine)
            .GetField("_finalGate", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(engine)!;

        using var tenu = new ManualResetEventSlim(false);
        using var relacher = new ManualResetEventSlim(false);
        var detenteur = Task.Run(() =>
        {
            lock (gate)
            {
                tenu.Set();
                relacher.Wait();
            }
        });
        tenu.Wait();

        var decodage = Task.Run(() => Record.Exception(() => engine.DecodeFinal(new float[512])));
        // Sans la lecture sous verrou, `decodage` lève aussitôt et gagne.
        Assert.NotSame(decodage, await Task.WhenAny(decodage, Task.Delay(300)));

        relacher.Set();
        Assert.Same(decodage, await Task.WhenAny(decodage, Task.Delay(TimeSpan.FromSeconds(2))));
        var ex = Assert.IsType<InvalidOperationException>(await decodage);
        Assert.Contains("Moteur non chargé", ex.Message);
        await detenteur;
    }

    // Idem côté partiel : moteur absent ⇒ null (l'appelant n'affiche pas d'aperçu, §5.5.1),
    // mais ce null ne peut être rendu qu'une fois _partialGate obtenu.
    [Fact]
    public async Task DecodePartial_NAtteintLeChampQuUneFoisLeVerrouObtenu()
    {
        var engine = new SpeechEngine(TestLog.Create());
        object gate = typeof(SpeechEngine)
            .GetField("_partialGate", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(engine)!;

        using var tenu = new ManualResetEventSlim(false);
        using var relacher = new ManualResetEventSlim(false);
        var detenteur = Task.Run(() =>
        {
            lock (gate)
            {
                tenu.Set();
                relacher.Wait();
            }
        });
        tenu.Wait();

        var decodage = Task.Run(() => engine.DecodePartial(new float[512]));
        // Sans la lecture sous verrou, `decodage` rend null aussitôt et gagne.
        Assert.NotSame(decodage, await Task.WhenAny(decodage, Task.Delay(300)));

        relacher.Set();
        Assert.Same(decodage, await Task.WhenAny(decodage, Task.Delay(TimeSpan.FromSeconds(2))));
        Assert.Null(await decodage);
        await detenteur;
    }
}
