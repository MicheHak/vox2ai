// §5.6.1, contrat 5 (audit Astra, AST-05) — isolation d'état entre deux sessions de
// dictée. Les deux courses de la fiche AST-05 se jouent sur des workers NATIFS qui
// reviennent après la fin de leur session : impossibles à provoquer avec sherpa-onnx,
// dont on ne pilote pas la latence. D'où `ISpeechDecoder` : le décodeur du test est
// bloqué par un TaskCompletionSource, libéré au moment exact où la session suivante a
// déjà démarré. Aucun micro, aucun modèle ONNX, aucun réseau.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using VoxLocal.Core;
using Xunit;

namespace VoxLocal.Tests;

public class SessionIsolationTests
{
    /// <summary>Décodeur PILOTÉ : il entre dans le décodage, prévient, puis attend d'être
    /// libéré. C'est le worker « attardé » de l'AST-05, sans aucune bibliothèque native.</summary>
    private sealed class DecodeurPilote : ISpeechDecoder
    {
        private readonly TaskCompletionSource<string> _final = new();
        private readonly TaskCompletionSource<string> _partiel = new();
        private readonly TaskCompletionSource<bool> _entre = new();

        /// <summary>Le worker est DANS le décodage : la course peut être jouée.</summary>
        public bool AttendEntree() => _entre.Task.Wait(TimeSpan.FromSeconds(10));

        public string DecodeFinal(float[] samples)
        {
            _entre.TrySetResult(true);
            return _final.Task.GetAwaiter().GetResult();
        }

        public string? DecodePartial(float[] samples)
        {
            _entre.TrySetResult(true);
            return _partiel.Task.GetAwaiter().GetResult();
        }

        public void LibereFinal(string texte) => _final.TrySetResult(texte);
        public void LiberePartiel(string texte) => _partiel.TrySetResult(texte);
    }

    /// <summary>Décodeur immédiat : rend les textes prévus, dans l'ordre des appels.</summary>
    private sealed class DecodeurImmediat : ISpeechDecoder
    {
        private readonly Queue<string> _textes;
        public DecodeurImmediat(params string[] textes) => _textes = new Queue<string>(textes);
        public string DecodeFinal(float[] samples) => _textes.Count > 0 ? _textes.Dequeue() : "";
        public string? DecodePartial(float[] samples) => _textes.Count > 0 ? _textes.Dequeue() : null;
    }

    private static float[] Audio() => new float[SpeechEngine.SampleRate];

    // ─── Scénario 1 de l'AST-05 : l'aperçu attardé de H ──────────────────────

    [Fact]
    public async Task ApercuAttardeDeH_NEstPasPublieEtNArrivePasDansN()
    {
        var ctxH = new SessionContext(1, Audio());
        var decodeur = new DecodeurPilote();
        var publications = new List<string>();

        // Un tick de la boucle des aperçus de H entre dans le décodage et s'y attarde.
        var worker = Task.Run(() => TranscriptionSession.DecodePartialInto(
            ctxH, decodeur, new float[8_000],
            (accumule, apercu) => { lock (publications) publications.Add($"{accumule}|{apercu}"); }));
        Assert.True(decodeur.AttendEntree());

        // H finit (EndSession : arrêt demandé, boucle des aperçus coupée)…
        Assert.True(ctxH.TryRequestStop());
        ctxH.PartialLoopStop = true;
        // … puis N démarre : TryStart RETIRE H et crée un contexte neuf. Avant l'audit
        // Astra, c'est exactement ici que les drapeaux étaient réarmés sous les pieds de H.
        ctxH.Retire();
        var ctxN = new SessionContext(2, Audio());
        ctxN.AppendSegment("phrase de N");

        // Le worker natif de H revient enfin, longtemps après.
        decodeur.LiberePartiel("apercu de H");
        Assert.Same(worker, await Task.WhenAny(worker, Task.Delay(TimeSpan.FromSeconds(10)))
                                      .ConfigureAwait(true));

        Assert.Empty(publications);                       // aucun aperçu de H à l'écran
        Assert.Equal("phrase de N", ctxN.Accumulated);    // et rien de H dans N
        Assert.Equal(0, ctxH.SegmentCount);
    }

    [Fact]
    public void ApercuDUneSessionVivante_EstPublieAvecLeTexteAccumuleDeSaSession()
    {
        // Non-régression : tant que la session est vivante, l'aperçu passe — et le texte
        // accumulé qui l'accompagne est celui de SA session (§5.5.1).
        var ctxH = new SessionContext(1, Audio());
        ctxH.AppendSegment("premier segment");
        var ctxN = new SessionContext(2, Audio());
        ctxN.AppendSegment("phrase de N");
        var publications = new List<string>();

        TranscriptionSession.DecodePartialInto(ctxH, new DecodeurImmediat("la suite"),
            new float[8_000], (accumule, apercu) => publications.Add($"{accumule}|{apercu}"));

        Assert.Equal("premier segment|la suite", Assert.Single(publications));
    }

    [Fact]
    public void ApercuVide_NeDeclencheAucunePublication()
    {
        var ctx = new SessionContext(1, Audio());
        var publications = new List<string>();

        TranscriptionSession.DecodePartialInto(ctx, new DecodeurImmediat(),
            new float[8_000], (a, p) => publications.Add(p));

        Assert.Empty(publications);
    }

    // ─── Scénario 2 de l'AST-05 : le segment final attardé de H ──────────────

    [Fact]
    public async Task SegmentFinalAttardeDeH_TombeDansHEtJamaisDansN()
    {
        var log = TestLog.Create();
        var ctxH = new SessionContext(1, Audio());
        var decodeur = new DecodeurPilote();
        var annonces = new List<string>();

        // Un segment clos de H part dans la file FIFO de H (QueueSegmentDecode).
        ctxH.DecodeChain = ctxH.DecodeChain.ContinueWith(
            _ => TranscriptionSession.DecodeSegmentInto(ctxH, decodeur, new float[8_000],
                     t => { lock (annonces) annonces.Add(t); }, log),
            TaskScheduler.Default);
        var chaineDeH = ctxH.DecodeChain;
        Assert.True(decodeur.AttendEntree());

        // Finalisation de H : l'attente EXPIRE (ici 200 ms, 30 s en production). Le worker
        // natif, lui, continue — un délai d'attente n'est pas une annulation (§C1).
        Assert.NotSame(chaineDeH, await Task.WhenAny(chaineDeH, Task.Delay(200)).ConfigureAwait(true));
        Assert.True(ctxH.TryRequestStop());
        ctxH.Retire();
        var ctxN = new SessionContext(2, Audio());

        decodeur.LibereFinal("texte attarde de H");
        Assert.Same(chaineDeH, await Task.WhenAny(chaineDeH, Task.Delay(TimeSpan.FromSeconds(10)))
                                         .ConfigureAwait(true));

        Assert.Equal("texte attarde de H", ctxH.Accumulated);   // il tombe chez LUI…
        Assert.Equal("", ctxN.Accumulated);                     // … jamais chez N
        Assert.Equal(0, ctxN.SegmentCount);
        Assert.Empty(annonces);                                 // et il ne parle plus à l'écran
    }

    [Fact]
    public void SegmentsDUneSessionVivante_SAccumulentEtSontAnnonces()
    {
        // Non-régression du chemin nominal : FIFO, concaténation par espace (§5.6),
        // annonce à chaque segment tant que la session n'est pas remplacée.
        var log = TestLog.Create();
        var ctx = new SessionContext(1, Audio());
        var decodeur = new DecodeurImmediat("bonjour", "le monde");
        var annonces = new List<string>();

        TranscriptionSession.DecodeSegmentInto(ctx, decodeur, new float[8_000], annonces.Add, log);
        TranscriptionSession.DecodeSegmentInto(ctx, decodeur, new float[8_000], annonces.Add, log);

        Assert.Equal("bonjour le monde", ctx.Accumulated);
        Assert.Equal(2, ctx.SegmentCount);
        Assert.Collection(annonces,
            a => Assert.Equal("bonjour", a),
            a => Assert.Equal("bonjour le monde", a));
    }

    [Fact]
    public void SegmentVide_NAjouteRienEtNAnnonceRien()
    {
        var log = TestLog.Create();
        var ctx = new SessionContext(1, Audio());
        var annonces = new List<string>();

        TranscriptionSession.DecodeSegmentInto(ctx, new DecodeurImmediat(""), new float[8_000],
            annonces.Add, log);

        Assert.Equal(0, ctx.SegmentCount);
        Assert.Empty(annonces);
    }

    // ─── Le contexte lui-même ────────────────────────────────────────────────

    [Fact]
    public void UneSeuleFinDeSessionParContexte()
    {
        var ctx = new SessionContext(1, Audio());
        Assert.False(ctx.StopRequested);
        Assert.True(ctx.TryRequestStop());    // EndSession passe…
        Assert.False(ctx.TryRequestStop());   // … le second appelant renonce (§4.4)
        Assert.True(ctx.StopRequested);
    }

    [Fact]
    public void DeuxSessionsNePartagentNiTamponNiSegmentsNiChaine()
    {
        var ctxH = new SessionContext(1, Audio());
        var ctxN = new SessionContext(2, Audio());
        ctxH.Audio[0] = 0.5f;
        ctxH.SessionSamples = 4_000;
        ctxH.AppendSegment("texte de H");

        Assert.NotSame(ctxH.Audio, ctxN.Audio);
        Assert.Equal(0f, ctxN.Audio[0]);
        Assert.Equal(0, ctxN.SessionSamples);
        Assert.Equal("", ctxN.Accumulated);
        Assert.NotEqual(ctxH.Id, ctxN.Id);

        // La file FIFO aussi est propre à chaque session : un décodage de H qui s'attarde
        // ne retient pas celle de N (§5.6.1, contrats 5 et 6).
        var blocage = new TaskCompletionSource<bool>();
        ctxH.DecodeChain = ctxH.DecodeChain.ContinueWith(
            _ => blocage.Task.GetAwaiter().GetResult(), TaskScheduler.Default);
        Assert.False(ctxH.DecodeChain.IsCompleted);
        Assert.True(ctxN.DecodeChain.IsCompleted);
        blocage.SetResult(true);
    }

    // ─── Recyclage du tampon : la fonction pure qui décide ───────────────────

    [Theory]
    [InlineData(true, true, true)]     // fil joint ET file drainée : personne ne le copie
    [InlineData(true, false, false)]   // un décodage final est encore en vol
    [InlineData(false, true, false)]   // le fil des aperçus n'a pas pu être joint
    [InlineData(false, false, false)]
    public void LeTamponNEstRecycleQueSiPlusAucunWorkerNePeutLeCopier(
        bool filJoint, bool fileDrainee, bool attendu)
    {
        Assert.Equal(attendu, TranscriptionSession.CanRecycleAudio(filJoint, fileDrainee));
    }
}
