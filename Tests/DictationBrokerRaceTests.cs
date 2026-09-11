// AST-01 / §5.6.1 — la fin d'une dictée HUMAINE ne doit jamais être capturée par le
// courtier MCP. Le défaut : `DictateAsync` s'abonnait à `SessionEnded` AVANT d'attendre
// son tour sur le dispatcher, donc à tous les SessionEnded ; la dictée humaine qui
// finissait entre-temps remplissait le TCS de la demande MCP, et son texte partait chez
// l'appelant externe. Fuite de confidentialité, muette dans le journal.
//
// Ces tests pilotent DEUX choses pour rendre la course déterministe, sans aucune
// attente calibrée : un vrai Dispatcher WPF sur son propre fil (on choisit quand il
// dépile) et une session factice qui publie son résultat À L'INSTANT où le courtier
// consulte la disponibilité. Aucun micro, aucun modèle sherpa-onnx, aucun réseau.
using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using VoxLocal.Core;
using VoxLocal.Models;
using Xunit;

namespace VoxLocal.Tests;

public class DictationBrokerRaceTests
{
    private static readonly TimeSpan Delai = TimeSpan.FromSeconds(5);

    // ─── Le discriminant de l'AST-01 ─────────────────────────────────────────

    /// <summary>H (dictée humaine) publie son résultat pendant que M (demande MCP)
    /// attend son tour : M ne doit JAMAIS recevoir le texte de H, mais le sien.</summary>
    [Fact]
    public async Task H_finit_pendant_que_M_attend_son_tour_M_ne_recoit_pas_le_texte_de_H()
    {
        using var pilote = new DispatcherPilote();
        var session = new SessionFactice();
        session.Activer(true);                       // H dicte
        var courtier = new DictationBroker(session, pilote.Dispatcher, TestLog.Create());

        // Entrelacement exact du constat : SessionEnded part AVANT que IsActive retombe.
        // Le déclencher sur la consultation de disponibilité place la fin de H au dernier
        // instant possible avant le démarrage de M — la fenêtre du code fautif.
        session.AvantLectureActivite = () =>
        {
            session.PublierPourSessionCourante("texte confidentiel de l humain");
            session.Activer(false);
        };

        var tache = courtier.DictateAsync("question", Delai, CancellationToken.None);

        AttendreQue(() => session.DemarragesDemandes == 1, "M n'a pas démarré sa propre session");
        pilote.Jalon();   // la prise de possession de la session par le courtier est faite
        session.PublierPourSessionCourante("reponse dictee pour l agent");

        var issue = await tache.ConfigureAwait(true);
        Assert.Equal(DictationOutcomeKind.Ok, issue.Kind);
        Assert.Equal("reponse dictee pour l agent", issue.Text);
    }

    /// <summary>H reste active : M est refusé, et surtout il ne s'est jamais abonné —
    /// le code fautif posait son handler avant même de savoir s'il aurait la main.</summary>
    [Fact]
    public async Task H_reste_active_M_rend_Busy_sans_aucun_abonnement()
    {
        using var pilote = new DispatcherPilote();
        var session = new SessionFactice();
        session.Activer(true);
        var courtier = new DictationBroker(session, pilote.Dispatcher, TestLog.Create());

        var issue = await courtier.DictateAsync("question", Delai, CancellationToken.None)
                                  .ConfigureAwait(true);

        Assert.Equal(DictationOutcomeKind.Busy, issue.Kind);
        Assert.Equal(0, session.DemarragesDemandes);
        Assert.Equal(0, session.AbonnesMax);      // jamais abonné, pas seulement « plus abonné »
        Assert.Equal(0, session.Abonnes);
    }

    /// <summary>Jeton annulé pendant que M attend son tour sur le dispatcher : le micro
    /// ne s'ouvre pas du tout. Le code fautif démarrait puis annulait.</summary>
    [Fact]
    public async Task Jeton_annule_avant_le_dispatcher_aucune_ouverture_du_micro()
    {
        using var pilote = new DispatcherPilote();
        var session = new SessionFactice();
        var courtier = new DictationBroker(session, pilote.Dispatcher, TestLog.Create());
        using var cts = new CancellationTokenSource();

        pilote.Bloquer();     // le fil du dispatcher est occupé : l'opération de M attend
        var tache = courtier.DictateAsync("question", Delai, cts.Token);
        cts.Cancel();         // l'agent abandonne son appel d'outil
        pilote.Liberer();

        var issue = await tache.ConfigureAwait(true);
        Assert.Equal(DictationOutcomeKind.Cancelled, issue.Kind);
        Assert.Equal(0, session.DemarragesDemandes);
        Assert.Equal(0, session.Annulations);   // rien à annuler : rien n'a été démarré
        Assert.Equal(0, session.Abonnes);
    }

    // ─── Appartenance par identifiant (§5.6.1, contrats 2 et 3) ──────────────

    /// <summary>Contrat 2 — le courtier filtre sur l'IDENTIFIANT de sa session, pas sur le
    /// fait d'être abonné. Une fin de session qui n'est pas la sienne — réarmement de dictée
    /// continue (§7.19), finalisation attardée d'une session précédente — ne remplit jamais
    /// son attente, même s'il est abonné au bon moment.</summary>
    [Fact]
    public async Task Resultat_d_une_autre_session_ne_remplit_pas_l_attente_de_M()
    {
        using var pilote = new DispatcherPilote();
        var session = new SessionFactice();
        var courtier = new DictationBroker(session, pilote.Dispatcher, TestLog.Create());

        var tache = courtier.DictateAsync("question", Delai, CancellationToken.None);
        AttendreQue(() => session.DemarragesDemandes == 1, "M n'a pas démarré sa propre session");
        pilote.Jalon();   // la prise de possession de la session par le courtier est faite

        // Une AUTRE session publie pendant que M dicte : son texte ne lui appartient pas.
        session.Publier(new SessionResult("texte confidentiel de l humain", 3.0, false, null,
            SessionId: session.CurrentSessionId + 100));

        session.PublierPourSessionCourante("reponse dictee pour l agent");

        var issue = await tache.ConfigureAwait(true);
        Assert.Equal(DictationOutcomeKind.Ok, issue.Kind);
        Assert.Equal("reponse dictee pour l agent", issue.Text);
    }

    /// <summary>Contrat 3 — M est abandonnée par l'agent alors que le fil du dispatcher est
    /// occupé : son annulation s'exécute APRÈS que M a fini et qu'une session N a démarré.
    /// Elle vise l'identifiant de M, donc elle ne coupe pas la dictée de N.</summary>
    [Fact]
    public async Task Annulation_tardive_de_M_ne_touche_pas_la_session_suivante()
    {
        using var pilote = new DispatcherPilote();
        var session = new SessionFactice();
        var courtier = new DictationBroker(session, pilote.Dispatcher, TestLog.Create());
        using var cts = new CancellationTokenSource();

        var tache = courtier.DictateAsync("question", Delai, cts.Token);
        AttendreQue(() => session.DemarragesDemandes == 1, "M n'a pas démarré sa propre session");
        pilote.Jalon();   // la prise de possession de la session par le courtier est faite
        long idDeM = session.CurrentSessionId;

        pilote.Bloquer();                   // l'annulation postée ne pourra pas s'exécuter tout de suite
        cts.Cancel();                       // l'agent abandonne son appel d'outil
        session.PublierPourSessionCourante("reponse dictee pour l agent");
        session.DemarrerSessionSuivante();  // N : une dictée humaine prend la main
        long idDeN = session.CurrentSessionId;
        pilote.Liberer();                   // l'annulation de M s'exécute MAINTENANT

        await tache.ConfigureAwait(true);
        AttendreQue(() => session.AnnulationsIgnorees >= 1, "l'annulation tardive n'a jamais été présentée");
        Assert.NotEqual(idDeM, idDeN);
        Assert.Equal(0, session.Annulations);   // N n'a pas été annulée…
        Assert.True(session.IsActive);          // …et elle dicte toujours
    }

    // ─── Gardes du désabonnement et non-régression ───────────────────────────

    /// <summary>Démarrage refusé (pas de micro) : aucun handler résiduel.</summary>
    [Fact]
    public async Task Demarrage_refuse_aucun_abonnement_residuel()
    {
        using var pilote = new DispatcherPilote();
        var session = new SessionFactice { ErreurDeDemarrage = "Aucun micro détecté." };
        var courtier = new DictationBroker(session, pilote.Dispatcher, TestLog.Create());

        var issue = await courtier.DictateAsync("question", Delai, CancellationToken.None)
                                  .ConfigureAwait(true);

        Assert.Equal(DictationOutcomeKind.Failed, issue.Kind);
        Assert.Equal("Aucun micro détecté.", issue.Error);
        Assert.Equal(0, session.Abonnes);
    }

    /// <summary>TryStart qui JETTE : le handler part quand même, sur le fil du dispatcher.
    /// Un abonnement résiduel capterait la dictée suivante, celle de quelqu'un d'autre.</summary>
    [Fact]
    public async Task Exception_au_demarrage_detache_tous_les_handlers()
    {
        using var pilote = new DispatcherPilote();
        var session = new SessionFactice { JeterAuDemarrage = true };
        var courtier = new DictationBroker(session, pilote.Dispatcher, TestLog.Create());

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => courtier.DictateAsync("question", Delai, CancellationToken.None)).ConfigureAwait(true);

        Assert.Equal(0, session.Abonnes);
    }

    /// <summary>Délai dépassé : la session est annulée — ciblée sur elle — et aucun handler
    /// ne survit à l'attente.</summary>
    [Fact]
    public async Task Delai_depasse_annule_la_session_et_detache_tous_les_handlers()
    {
        using var pilote = new DispatcherPilote();
        var session = new SessionFactice();
        var courtier = new DictationBroker(session, pilote.Dispatcher, TestLog.Create());

        var issue = await courtier.DictateAsync("question", TimeSpan.FromMilliseconds(50),
            CancellationToken.None).ConfigureAwait(true);

        Assert.Equal(DictationOutcomeKind.TimedOut, issue.Kind);
        Assert.Equal(1, session.Annulations);
        Assert.Equal(0, session.AnnulationsIgnorees);
        Assert.Equal(0, session.Abonnes);
    }

    /// <summary>§7.12 — l'instruction de retouche passe par le MÊME courtier : elle garde
    /// ses 12 s de silence initial et reste hors historique.</summary>
    [Fact]
    public async Task Instruction_de_retouche_conserve_ses_parametres()
    {
        using var pilote = new DispatcherPilote();
        var session = new SessionFactice();
        var courtier = new DictationBroker(session, pilote.Dispatcher, TestLog.Create());

        var tache = courtier.DictateAsync("instruction", Delai, CancellationToken.None,
            initialSilenceMs: DictationBroker.InstructionInitialSilenceMs, addToHistory: false);

        AttendreQue(() => session.DemarragesDemandes == 1, "l'instruction n'a pas démarré");
        pilote.Jalon();
        session.PublierPourSessionCourante("mets ca au passe");

        var issue = await tache.ConfigureAwait(true);
        Assert.Equal(DictationOutcomeKind.Ok, issue.Kind);
        Assert.Equal(DictationBroker.InstructionInitialSilenceMs, session.DernierSilenceMs);
        Assert.False(session.DernierAddToHistory);
        Assert.Equal(TranscriptionMode.Prompt, session.DernierMode);
        Assert.True(session.DernierForceAutoStop);
    }

    // ─── Outillage ───────────────────────────────────────────────────────────

    private static void AttendreQue(Func<bool> condition, string message)
    {
        var chrono = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(chrono.Elapsed < TimeSpan.FromSeconds(10), message);
            Thread.Sleep(5);
        }
    }

    /// <summary>Un vrai Dispatcher WPF sur son propre fil : le courtier marshale
    /// réellement, et le test choisit quand la file est dépilée.</summary>
    private sealed class DispatcherPilote : IDisposable
    {
        private readonly ManualResetEventSlim _barriere = new(false);
        public Dispatcher Dispatcher { get; }

        public DispatcherPilote()
        {
            var pret = new ManualResetEventSlim(false);
            Dispatcher? dispatcher = null;
            var fil = new Thread(() =>
            {
                dispatcher = Dispatcher.CurrentDispatcher;
                pret.Set();
                Dispatcher.Run();
            })
            { IsBackground = true, Name = "dispatcher-courtier-test" };
            fil.SetApartmentState(ApartmentState.STA);
            fil.Start();
            pret.Wait(TimeSpan.FromSeconds(10));
            Dispatcher = dispatcher!;
        }

        /// <summary>Occupe le fil du dispatcher : tout ce qui est posté ensuite attend.
        /// L'ordre de la file garantit que cette opération passe la première.</summary>
        public void Bloquer() => Dispatcher.InvokeAsync(() => _barriere.Wait(TimeSpan.FromSeconds(10)));

        public void Liberer() => _barriere.Set();

        /// <summary>Jalon d'ordonnancement — pas une attente calibrée : la file du
        /// dispatcher est FIFO, donc quand CETTE opération vide s'exécute, celle du
        /// courtier est terminée, prise de possession de la session comprise (§5.6.1,
        /// contrat 1). Sans ce jalon, le test publierait un résultat à un instant que la
        /// vraie session ne peut pas produire — elle ne finalise jamais avant d'avoir
        /// démarré — et mesurerait une course qui n'existe qu'au banc d'essai.</summary>
        public void Jalon() => Dispatcher.Invoke(() => { }, DispatcherPriority.Normal);

        public void Dispose()
        {
            _barriere.Set();
            Dispatcher.InvokeShutdown();
            _barriere.Dispose();
            // CA1816 : motif des tests voisins (cf. CredentialStoreTests).
            GC.SuppressFinalize(this);
        }
    }

    /// <summary>Session pilotée : elle n'ouvre aucun micro et publie ses résultats à la
    /// demande. <see cref="AvantLectureActivite"/> est le levier de l'entrelacement.</summary>
    private sealed class SessionFactice : IDictationSession
    {
        private readonly object _verrou = new();
        private Action<SessionResult>? _abonnes;
        private volatile bool _active;
        // §5.6.1, contrat 1 : identifiants monotones, jamais réutilisés — comme la vraie
        // session, chaque démarrage en réserve un neuf AVANT de pouvoir publier quoi que ce soit.
        private long _sequence;
        private long _idCourant;

        public string? ErreurDeDemarrage { get; init; }
        /// <summary>TryStart jette au lieu de refuser : la panne la moins bien couverte.</summary>
        public bool JeterAuDemarrage { get; init; }
        public int DemarragesDemandes { get; private set; }
        public int Annulations { get; private set; }
        /// <summary>Annulations différées présentées pour une session qui n'est plus la
        /// courante — elles doivent être ignorées, pas exécutées (§5.6.1, contrat 3).</summary>
        public int AnnulationsIgnorees { get; private set; }
        public int AbonnesMax { get; private set; }
        public int? DernierSilenceMs { get; private set; }
        public bool DernierAddToHistory { get; private set; } = true;
        public bool DernierForceAutoStop { get; private set; }
        public TranscriptionMode? DernierMode { get; private set; }

        /// <summary>Joué UNE fois, au premier accès à <see cref="IsActive"/>.</summary>
        public Action? AvantLectureActivite { get; set; }

        /// <summary>Ouvre (ou ferme) une session qui n'est pas passée par le courtier —
        /// une dictée HUMAINE. Comme la vraie, l'ouverture réserve un identifiant neuf et
        /// la fermeture le CONSERVE : une session finie n'est pas une session sans nom.</summary>
        public void Activer(bool actif)
        {
            if (actif) Interlocked.Exchange(ref _idCourant, Interlocked.Increment(ref _sequence));
            _active = actif;
        }

        /// <summary>La session en cours s'achève et une autre prend la main (dictée
        /// humaine, réarmement de dictée continue §7.19).</summary>
        public void DemarrerSessionSuivante()
        {
            Activer(false);
            Activer(true);
        }

        public long CurrentSessionId => Interlocked.Read(ref _idCourant);

        public void Publier(SessionResult resultat)
        {
            Action<SessionResult>? abonnes;
            lock (_verrou) abonnes = _abonnes;
            abonnes?.Invoke(resultat);
        }

        /// <summary>Publie un résultat AU NOM de la session en cours — le seul cas où un
        /// abonné a le droit de le prendre pour le sien.</summary>
        public void PublierPourSessionCourante(string texte) =>
            Publier(new SessionResult(texte, 1.0, false, null, SessionId: CurrentSessionId));

        public int Abonnes
        {
            get { lock (_verrou) return _abonnes?.GetInvocationList().Length ?? 0; }
        }

        public bool IsActive
        {
            get
            {
                var avant = AvantLectureActivite;
                AvantLectureActivite = null;
                avant?.Invoke();
                return _active;
            }
        }

        public event Action<SessionResult>? SessionEnded
        {
            add
            {
                lock (_verrou)
                {
                    _abonnes += value;
                    int n = _abonnes?.GetInvocationList().Length ?? 0;
                    if (n > AbonnesMax) AbonnesMax = n;
                }
            }
            remove { lock (_verrou) _abonnes -= value; }
        }

        public bool TryStart(IntPtr targetWindow, bool clipboardFallbackIfNoTarget, out string? error,
                             int? initialSilenceTimeoutMs = null, bool forceAutoStop = false,
                             TranscriptionMode? mode = null, Task<bool>? targetHasTextInput = null,
                             bool addToHistory = true, bool continuous = false)
        {
            DemarragesDemandes++;
            DernierSilenceMs = initialSilenceTimeoutMs;
            DernierForceAutoStop = forceAutoStop;
            DernierMode = mode;
            DernierAddToHistory = addToHistory;

            if (JeterAuDemarrage) throw new InvalidOperationException("démarrage impossible (test)");

            error = ErreurDeDemarrage;
            if (ErreurDeDemarrage is not null) return false;
            Activer(true);
            return true;
        }

        /// <summary>Annulation directe (Échap) : comme la vraie session, elle publie un
        /// résultat annulé — sans quoi l'attente du courtier irait au bout de son délai.</summary>
        public void Cancel(string? notice = "Dictée annulée")
        {
            if (!_active) return;
            Annulations++;
            _active = false;
            Publier(new SessionResult("", 0, true, notice, SessionId: CurrentSessionId));
        }

        public void CancelSession(long sessionId, string? notice = "Dictée annulée")
        {
            if (CurrentSessionId != sessionId)
            {
                AnnulationsIgnorees++;
                return;
            }
            Cancel(notice);
        }
    }
}
