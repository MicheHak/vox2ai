// §7.19 — dictée continue : rognage de veille (§7.19.5, ApplyStandbyTrim) et décision
// de relance (§7.19.7, ShouldRearmContinuous). Fonctions pures : aucun micro, aucun
// modèle, aucune fenêtre. Les seuils sont passés en paramètres — les tests utilisent
// des valeurs réduites, la géométrie est la même qu'avec les constantes réelles.
using System;
using VoxLocal.Core;
using Xunit;

namespace VoxLocal.Tests;

public class ContinuousDictationTests
{
    // ─── ApplyStandbyTrim (§7.19.5) ──────────────────────────────────────────

    [Fact]
    public void Trim_SousLeSeuil_BaseEtTamponIntacts()
    {
        var audio = new float[200];
        for (int i = 0; i < 40; i++) audio[i] = i;

        long newBase = TranscriptionSession.ApplyStandbyTrim(
            audio, audioBase: 0, sessionSamples: 40, thresholdSamples: 100, keepSamples: 15);

        Assert.Equal(0, newBase);
        for (int i = 0; i < 40; i++) Assert.Equal(i, audio[i]);   // rien n'a bougé
    }

    [Fact]
    public void Trim_AuSeuil_NeGardeQueLaQueueEnTeteDuTampon()
    {
        // Chaque position porte son indice GLOBAL : la queue déplacée doit rester
        // adressable par « indice global − base », comme dans OnSamples.
        var audio = new float[200];
        for (int g = 0; g < 120; g++) audio[g] = g;

        long newBase = TranscriptionSession.ApplyStandbyTrim(
            audio, audioBase: 0, sessionSamples: 120, thresholdSamples: 100, keepSamples: 15);

        Assert.Equal(105, newBase);   // 120 − 15
        for (int j = 0; j < 15; j++)
            Assert.Equal(105 + j, audio[j]);
    }

    [Fact]
    public void Trim_EnFlux_LaFenetreResteBorneeEtLaQueueJuste()
    {
        // Simule une veille : écriture comme OnSamples (position = global − base),
        // rognage après chaque lot. L'audio accumulé ne dépasse jamais le seuil et
        // la queue reste toujours la fin exacte du flux.
        var audio = new float[200];
        long sessionSamples = 0, audioBase = 0;

        for (int batch = 0; batch < 300; batch++)
        {
            for (int k = 0; k < 7; k++)
            {
                long fillPos = sessionSamples + k - audioBase;
                if (fillPos < audio.Length) audio[fillPos] = sessionSamples + k;
            }
            sessionSamples += 7;
            audioBase = TranscriptionSession.ApplyStandbyTrim(
                audio, audioBase, sessionSamples, thresholdSamples: 50, keepSamples: 10);

            Assert.True(sessionSamples - audioBase < 50 + 7);   // fenêtre bornée
        }

        long filled = sessionSamples - audioBase;
        for (long j = 0; j < Math.Min(filled, 10); j++)
            Assert.Equal(audioBase + j, audio[j]);   // la queue est bien la fin du flux
    }

    // ─── ShouldRearmContinuous (§7.19.7) ─────────────────────────────────────

    [Theory]
    [InlineData(true, true, false, true)]     // cas nominal : la veille repart
    [InlineData(false, true, false, false)]   // désarmé (raccourci, suspension)
    [InlineData(true, false, false, false)]   // réglage décoché pendant le mode
    [InlineData(true, true, true, false)]     // session annulée (Échap)
    [InlineData(false, false, true, false)]
    public void Relance_ExigeArmeCocheEtNonAnnulee(
        bool armed, bool enabled, bool cancelled, bool expected)
    {
        Assert.Equal(expected,
            TranscriptionSession.ShouldRearmContinuous(armed, enabled, cancelled));
    }
}
