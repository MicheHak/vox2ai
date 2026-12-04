// §5.5.1 (P3) — compaction LOH bornée en fin de session. CompactLohOnce arme
// GCLargeObjectHeapCompactionMode.CompactOnce puis force un GC bloquant gen2 : la
// compaction du LOG fragmenté (allocations par tick de la boucle des partiels) a lieu,
// et le runtime remet le mode à Default de lui-même. On observe ce retour à Default ET
// l'incrément du compteur de collectes gen2 — deux preuves qu'un GC compactant a bien
// tourné. Aucun micro, aucun modèle, aucun réseau.
using System;
using System.Runtime;
using VoxLocal.Core;
using Xunit;

namespace VoxLocal.Tests;

public class LohCompactionTests
{
    [Fact]
    public void CompactLohOnce_ForceUnGcCompactant_EtLeModeRevientADefault()
    {
        // Armer CompactOnce SANS déclencher de GC : c'est ce qui rend le test discriminant.
        // Une CompactLohOnce vide laisserait le mode à CompactOnce (rien ne le consommerait)
        // et ne collecterait rien — les deux assertions rougiraient.
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        Assert.Equal(GCLargeObjectHeapCompactionMode.CompactOnce,
                     GCSettings.LargeObjectHeapCompactionMode);   // état de départ bien armé

        int gen2Before = GC.CollectionCount(2);

        TranscriptionSession.CompactLohOnce();

        // Un GC bloquant gen2 a réellement tourné...
        Assert.True(GC.CollectionCount(2) > gen2Before);
        // ...et le runtime a remis le mode à Default après avoir honoré CompactOnce.
        Assert.Equal(GCLargeObjectHeapCompactionMode.Default,
                     GCSettings.LargeObjectHeapCompactionMode);
    }
}
