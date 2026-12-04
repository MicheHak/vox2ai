// §5.6.1, contrat 6 et dégradation (audit Astra, AST-05) — cycle de vie des workers d'une
// session de dictée. Un délai d'attente n'est pas une annulation (invariant §C1) : passé
// l'attente de finalisation, le worker natif continue. La décision 2 de la campagne est
// donc de ne mentir à personne — la session RESTE en finalisation, le moteur refuse
// temporairement un nouveau travail, et le texte récupéré se déclare PARTIEL.
// Aucun micro, aucun modèle ONNX, aucun réseau : le décodeur est piloté par TCS.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using VoxLocal.Core;
using Xunit;

namespace VoxLocal.Tests;

public class SessionLifecycleTests
{
    /// <summary>Décodeur attardé : il entre dans le décodage, prévient, puis attend d'être
    /// libéré — le worker natif qui dépasse l'attente de finalisation.</summary>
    private sealed class LaggingDecoder : ISpeechDecoder
    {
        private readonly TaskCompletionSource<string> _final = new();
        private readonly TaskCompletionSource<bool> _entered = new();

        public bool WaitEntered() => _entered.Task.Wait(TimeSpan.FromSeconds(10));
        public string DecodeFinal(float[] samples)
        {
            _entered.TrySetResult(true);
            return _final.Task.GetAwaiter().GetResult();
        }
        public string? DecodePartial(float[] samples) => null;
        public void Released(string text) => _final.TrySetResult(text);
    }

    /// <summary>Décodeur immédiat qui COMPTE les décodages simultanés : c'est lui qui dit si
    /// le nombre de workers est réellement borné (§5.6.1, contrat 6).</summary>
    private sealed class CountingDecoder : ISpeechDecoder
    {
        private int _running;
        public int MaxConcurrent;

        public string DecodeFinal(float[] samples)
        {
            int current = Interlocked.Increment(ref _running);
            InterlockedMax(ref MaxConcurrent, current);
            try { Thread.Sleep(0); return "segment"; }
            finally { Interlocked.Decrement(ref _running); }
        }

        public string? DecodePartial(float[] samples) => null;

        private static void InterlockedMax(ref int target, int value)
        {
            int seen;
            while (value > (seen = Volatile.Read(ref target)))
                if (Interlocked.CompareExchange(ref target, value, seen) == seen) return;
        }
    }

    private static float[] Audio() => new float[SpeechEngine.SampleRate];
    private static float[] Segment() => new float[8_000];

    // ─── Refus d'une nouvelle dictée tant qu'un worker n'est pas revenu ───────

    [Fact]
    public void MoteurOccupeParUnWorkerAttarde_RefuseUneNouvelleDictee()
    {
        // Session en cours : le refus le dit avec ses mots.
        Assert.Equal("Une session est déjà en cours.",
            TranscriptionSession.RefuseNewSession(sessionActive: true, previousWorkersInFlight: false));

        // Session finie MAIS worker natif toujours en vol : c'est le cas de l'AST-05 —
        // avant la correction, la dictée suivante démarrait et se faisait servir par un
        // recognizer encore occupé, dont le worker écrivait dans l'état de la nouvelle.
        Assert.Equal("Le moteur termine la dictée précédente.",
            TranscriptionSession.RefuseNewSession(sessionActive: false, previousWorkersInFlight: true));

        // Rien en vol : aucune raison de refuser.
        Assert.Null(TranscriptionSession.RefuseNewSession(sessionActive: false,
            previousWorkersInFlight: false));
    }

    [Fact]
    public async Task WorkerAttarde_MaintientLaSessionEnFinalisation_PuisLaLibereASonRetour()
    {
        var ctx = new SessionContext(1, Audio());
        var decoder = new LaggingDecoder();
        var log = TestLog.Create();

        var chain = TranscriptionSession.QueueSegmentInto(ctx, decoder, Segment(), null, log);
        Assert.True(decoder.WaitEntered());

        // L'attente de finalisation a expiré : on cesse d'attendre, le worker continue.
        var winner = await Task.WhenAny(chain, Task.Delay(200)).ConfigureAwait(true);
        Assert.NotSame(chain, winner);
        Assert.True(ctx.HasLiveWorkers);
        Assert.Equal(1, ctx.LiveWorkers);

        // La finalisation s'inscrit pour la libération — elle ne peut PAS avoir lieu tout
        // de suite : la session reste en finalisation, le moteur refuse un nouveau travail.
        SessionContext? released = null;
        ctx.OnWorkersDrained(c => released = c);
        Assert.Null(released);
        Assert.False(ctx.Released);
        Assert.NotNull(TranscriptionSession.RefuseNewSession(false, ctx.HasLiveWorkers));

        // Le worker natif revient enfin : c'est SON retour qui rend le moteur disponible.
        decoder.Released("texte attardé");
        await chain.ConfigureAwait(true);
        Assert.True(SpinWait.SpinUntil(() => released is not null, TimeSpan.FromSeconds(10)));
        Assert.Same(ctx, released);
        Assert.True(ctx.Released);
        Assert.Equal(0, ctx.LiveWorkers);
        Assert.Null(TranscriptionSession.RefuseNewSession(false, ctx.HasLiveWorkers));
    }

    [Fact]
    public void PlusAucunWorker_LaLiberationEstImmediate_CasNominal()
    {
        // Cas nominal : la finalisation s'inscrit alors que tout est déjà revenu. Le rappel
        // doit s'exécuter SUR PLACE — sinon une dictée ordinaire resterait « en cours » et
        // la dictée continue (§7.19) ne se réarmerait jamais.
        var ctx = new SessionContext(7, Audio());
        SessionContext? released = null;
        ctx.OnWorkersDrained(c => released = c);
        Assert.Same(ctx, released);
        Assert.True(ctx.Released);
    }

    // ─── 100 cycles : le nombre de workers revient au niveau initial ──────────

    [Fact]
    public async Task CentCycles_RamenentWorkersEtReferencesAuNiveauInitial()
    {
        var decoder = new CountingDecoder();
        var log = TestLog.Create();
        var contexts = new List<SessionContext>(100);
        int releases = 0;

        for (int i = 0; i < 100; i++)
        {
            var ctx = new SessionContext(i + 1, Audio());
            contexts.Add(ctx);

            // Démarrage rapide : deux segments en file, puis annulation immédiate — la
            // rafale que la fiche AST-05 décrit (« démarrages/annulations rapides »).
            _ = TranscriptionSession.QueueSegmentInto(ctx, decoder, Segment(), null, log);
            var last = TranscriptionSession.QueueSegmentInto(ctx, decoder, Segment(), null, log);
            ctx.MarkCancelled();
            ctx.TryRequestStop();
            ctx.PartialLoopStop = true;

            // Fin de session : la file est attendue, puis la session s'inscrit pour sa
            // libération. Le contexte sortant est retiré par le TryStart suivant.
            await last.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(true);
            ctx.OnWorkersDrained(_ => Interlocked.Increment(ref releases));
            ctx.Retire();
        }

        await Task.Yield();

        // Niveau initial retrouvé : aucun worker vivant, aucune session restée en
        // finalisation, et JAMAIS deux décodages simultanés sur le même moteur (§5.6).
        Assert.Equal(100, releases);
        Assert.All(contexts, c => Assert.Equal(0, c.LiveWorkers));
        Assert.All(contexts, c => Assert.True(c.Released));
        Assert.Equal(1, decoder.MaxConcurrent);
    }

    // ─── Un texte partiel se déclare partiel ─────────────────────────────────

    [Fact]
    public void TexteRecupereAvantDrainage_SeDeclarePartielEtLeDit()
    {
        // File non drainée : il manque au moins un segment, dont le worker tourne encore.
        Assert.True(TranscriptionSession.IsPartialRecovery(decodeChainDrained: false, cancelled: false));
        var notice = TranscriptionSession.PartialRecoveryNotice("Dictée trop longue", partial: true);
        Assert.NotNull(notice);
        Assert.Contains("partielle", notice, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith("Dictée trop longue", notice, StringComparison.Ordinal);

        // File drainée : rien à signaler, l'avis d'origine passe intact.
        Assert.False(TranscriptionSession.IsPartialRecovery(decodeChainDrained: true, cancelled: false));
        Assert.Equal("Dictée trop longue",
            TranscriptionSession.PartialRecoveryNotice("Dictée trop longue", partial: false));
        Assert.Null(TranscriptionSession.PartialRecoveryNotice(null, partial: false));

        // Annulée : aucun texte n'est rendu, donc rien n'est « partiel » — c'est annulé.
        Assert.False(TranscriptionSession.IsPartialRecovery(decodeChainDrained: false, cancelled: true));
    }

    [Fact]
    public void ResultatDeSession_PorteLeCaracterePartiel_EtNeLInventePas()
    {
        var ctx = new SessionContext(3, Audio());
        Assert.False(ctx.PartialRecovery);
        ctx.MarkPartialRecovery();
        Assert.True(ctx.PartialRecovery);

        var partial = new SessionResult("texte tronqué", 12.0, false, "Transcription partielle",
            SessionId: ctx.Id, Partial: ctx.PartialRecovery);
        Assert.True(partial.Partial);
        // Défaut : une dictée complète ne se déclare jamais partielle par accident.
        Assert.False(new SessionResult("texte", 1.0, false, null).Partial);
    }

    // ─── Une annulation n'injecte aucun texte ────────────────────────────────

    [Fact]
    public void AnnulationNInjecteAucunTexte()
    {
        Assert.False(TranscriptionSession.ShouldDeliver(cancelled: true, "texte décodé malgré tout"));
        Assert.False(TranscriptionSession.ShouldDeliver(cancelled: false, ""));
        Assert.True(TranscriptionSession.ShouldDeliver(cancelled: false, "texte décodé"));
    }

    [Fact]
    public void AnnulationEstPropreAuContexte_PasAuChampReArmeParLaSessionSuivante()
    {
        // H est annulée (Échap). N démarre : avant l'audit, `TryStart` remettait le drapeau
        // à faux sur l'objet session, et la finalisation de H — encore en cours — livrait
        // le texte d'une dictée que l'utilisateur venait d'abandonner.
        var ctxH = new SessionContext(1, Audio());
        ctxH.MarkCancelled();
        var ctxN = new SessionContext(2, Audio());

        Assert.True(ctxH.Cancelled);
        Assert.False(ctxN.Cancelled);
        Assert.False(TranscriptionSession.ShouldDeliver(ctxH.Cancelled, "texte de H"));
        Assert.True(TranscriptionSession.ShouldDeliver(ctxN.Cancelled, "texte de N"));
    }

    // ─── Fermeture avec un worker en vol ─────────────────────────────────────

    [Fact]
    public async Task FermetureAvecWorkerEnVol_AucunePublicationTardive_EtLeWorkerEstCompte()
    {
        var ctx = new SessionContext(9, Audio());
        var decoder = new LaggingDecoder();
        var log = TestLog.Create();
        var publications = new List<string>();

        var chain = TranscriptionSession.QueueSegmentInto(ctx, decoder, Segment(),
            t => { lock (publications) publications.Add(t); }, log);
        Assert.True(decoder.WaitEntered());

        // Dispose : la session est retirée (plus personne à qui parler), mais le worker
        // natif, lui, n'est ni interrompu ni libéré sous ses pieds — invariant §C1.
        ctx.Retire();
        Assert.Equal(1, ctx.LiveWorkers);

        decoder.Released("texte revenu après la fermeture");
        await chain.ConfigureAwait(true);

        Assert.Empty(publications);              // aucune injection ni annonce tardive
        Assert.Equal(1, ctx.SegmentCount);       // le texte tombe chez SA session, et y reste
        Assert.Equal(0, ctx.LiveWorkers);        // et le worker a bien été décompté
    }
}
