// §5.5.1 (P4) — la copie du décodage partiel se fait HORS de _vadGate : sous verrou on
// ne fige que les bornes [start ; end) du segment ouvert, l'allocation et la copie (jusqu'à
// ~1,9 Mo à 30 s) restent dehors. CopyPartialChunk porte cette copie, désormais pure et
// donc testable : la tranche rendue, le seuil des 0,5 s, l'indépendance du tampon et les
// bornes défensives. Aucun micro, aucun modèle, aucun réseau.
using VoxLocal.Core;
using Xunit;

namespace VoxLocal.Tests;

public class PartialChunkTests
{
    private const int Half = SpeechEngine.SampleRate / 2;   // 8 000 échantillons = 0,5 s

    [Fact]
    public void UnSegmentDAuMoinsUneDemiSeconde_EstCopieDepuisStartJusquAEndExclu()
    {
        var audio = new float[Half + 100];
        for (int i = 0; i < audio.Length; i++) audio[i] = i;      // témoin de position

        // Segment [10 ; 10 + Half) — pile le seuil, doit passer.
        float[]? chunk = TranscriptionSession.CopyPartialChunk(audio, 10, 10 + Half);

        Assert.NotNull(chunk);
        Assert.Equal(Half, chunk!.Length);
        Assert.Equal(10f, chunk[0]);                  // copie bien depuis `start`, pas depuis 0
        Assert.Equal(10f + Half - 1, chunk[^1]);      // ...jusqu'à `end` exclu
    }

    [Fact]
    public void UnSegmentDeMoinsDUneDemiSeconde_NeCopieRien()
    {
        var audio = new float[Half];
        // 7 999 échantillons < 8 000 : sous le seuil (§5.5.1), rien n'est décodé.
        Assert.Null(TranscriptionSession.CopyPartialChunk(audio, 0, Half - 1));
    }

    [Fact]
    public void LeTamponRendu_EstIndependantDeLaSource()
    {
        var audio = new float[Half + 5];
        for (int i = 0; i < audio.Length; i++) audio[i] = 1f;

        float[]? chunk = TranscriptionSession.CopyPartialChunk(audio, 0, Half);
        Assert.NotNull(chunk);
        chunk![0] = 99f;                              // muter la copie ne touche pas l'audio de session
        Assert.Equal(1f, audio[0]);
    }

    [Fact]
    public void DesBornesInversees_NeLeventPasEtNeCopientRien()
    {
        // end < start (segment ouvert au-delà de _sessionSamples) ⇒ longueur négative ⇒ null,
        // jamais d'exception : la copie tourne sur le fil du décodage partiel.
        var audio = new float[Half + 10];
        Assert.Null(TranscriptionSession.CopyPartialChunk(audio, Half, 10));
    }
}
