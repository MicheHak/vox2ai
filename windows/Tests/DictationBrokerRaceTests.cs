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
    private static readonly TimeSpan Delay = TimeSpan.FromSeconds(5);

    // ─── Le discriminant de l'AST-01 ─────────────────────────────────────────

    /// <summary>H (dictée humaine) publie son résultat pendant que M (demande MCP)
    /// attend son tour : M ne doit JAMAIS recevoir le texte de H, mais le sien.</summary>
    [Fact]
    public async Task H_finit_pendant_que_M_attend_son_tour_M_ne_recoit_pas_le_texte_de_H()
    {
        using var driver = new ControlledDispatcher();
        var session = new FakeSession();
        session.Activate(true);                       // H dicte
        var broker = new DictationBroker(session, driver.Dispatcher, TestLog.Create());

        // Entrelacement exact du constat : SessionEnded part AVANT que IsActive retombe.
        // Le déclencher sur la consultation de disponibilité place la fin de H au dernier
        // instant possible avant le démarrage de M — la fenêtre du code fautif.
        session.BeforeActivityRead = () =>
        {
            session.PublishForCurrentSession("texte confidentiel de l humain");
            session.Activate(false);
        };

        var task = broker.DictateAsync("question", Delay, CancellationToken.None);

        WaitUntil(() => session.RequestedStarts == 1, "M n'a pas démarré sa propre session");
        driver.Milestone();   // la prise de possession de la session par le courtier est faite
        session.PublishForCurrentSession("reponse dictee pour l agent");

        var issue = await task.ConfigureAwait(true);
        Assert.Equal(DictationOutcomeKind.Ok, issue.Kind);
        Assert.Equal("reponse dictee pour l agent", issue.Text);
    }

    /// <summary>H reste active : M est refusé, et surtout il ne s'est jamais abonné —
    /// le code fautif posait son handler avant même de savoir s'il aurait la main.</summary>
    [Fact]
    public async Task H_reste_active_M_rend_Busy_sans_aucun_abonnement()
    {
        using var driver = new ControlledDispatcher();
        var session = new FakeSession();
        session.Activate(true);
        var broker = new DictationBroker(session, driver.Dispatcher, TestLog.Create());

        var issue = await broker.DictateAsync("question", Delay, CancellationToken.None)
                                  .ConfigureAwait(true);

        Assert.Equal(DictationOutcomeKind.Busy, issue.Kind);
        Assert.Equal(0, session.RequestedStarts);
        Assert.Equal(0, session.MaxSubscribers);      // jamais abonné, pas seulement « plus abonné »
        Assert.Equal(0, session.Subscribers);
    }

    /// <summary>Jeton annulé pendant que M attend son tour sur le dispatcher : le micro
    /// ne s'ouvre pas du tout. Le code fautif démarrait puis annulait.</summary>
    [Fact]
    public async Task Jeton_annule_avant_le_dispatcher_aucune_ouverture_du_micro()
    {
        using var driver = new ControlledDispatcher();
        var session = new FakeSession();
        var broker = new DictationBroker(session, driver.Dispatcher, TestLog.Create());
        using var cts = new CancellationTokenSource();

        driver.Block();     // le fil du dispatcher est occupé : l'opération de M attend
        var task = broker.DictateAsync("question", Delay, cts.Token);
        cts.Cancel();         // l'agent abandonne son appel d'outil
        driver.Release();

        var issue = await task.ConfigureAwait(true);
        Assert.Equal(DictationOutcomeKind.Cancelled, issue.Kind);
        Assert.Equal(0, session.RequestedStarts);
        Assert.Equal(0, session.Cancellations);   // rien à annuler : rien n'a été démarré
        Assert.Equal(0, session.Subscribers);
    }

    // ─── Appartenance par identifiant (§5.6.1, contrats 2 et 3) ──────────────

    /// <summary>Contrat 2 — le courtier filtre sur l'IDENTIFIANT de sa session, pas sur le
    /// fait d'être abonné. Une fin de session qui n'est pas la sienne — réarmement de dictée
    /// continue (§7.19), finalisation attardée d'une session précédente — ne remplit jamais
    /// son attente, même s'il est abonné au bon moment.</summary>
    [Fact]
    public async Task Resultat_d_une_autre_session_ne_remplit_pas_l_attente_de_M()
    {
        using var driver = new ControlledDispatcher();
        var session = new FakeSession();
        var broker = new DictationBroker(session, driver.Dispatcher, TestLog.Create());

        var task = broker.DictateAsync("question", Delay, CancellationToken.None);
        WaitUntil(() => session.RequestedStarts == 1, "M n'a pas démarré sa propre session");
        driver.Milestone();   // la prise de possession de la session par le courtier est faite

        // Une AUTRE session publie pendant que M dicte : son texte ne lui appartient pas.
        session.Publish(new SessionResult("texte confidentiel de l humain", 3.0, false, null,
            SessionId: session.CurrentSessionId + 100));

        session.PublishForCurrentSession("reponse dictee pour l agent");

        var issue = await task.ConfigureAwait(true);
        Assert.Equal(DictationOutcomeKind.Ok, issue.Kind);
        Assert.Equal("reponse dictee pour l agent", issue.Text);
    }

    /// <summary>Contrat 3 — M est abandonnée par l'agent alors que le fil du dispatcher est
    /// occupé : son annulation s'exécute APRÈS que M a fini et qu'une session N a démarré.
    /// Elle vise l'identifiant de M, donc elle ne coupe pas la dictée de N.</summary>
    [Fact]
    public async Task Annulation_tardive_de_M_ne_touche_pas_la_session_suivante()
    {
        using var driver = new ControlledDispatcher();
        var session = new FakeSession();
        var broker = new DictationBroker(session, driver.Dispatcher, TestLog.Create());
        using var cts = new CancellationTokenSource();

        var task = broker.DictateAsync("question", Delay, cts.Token);
        WaitUntil(() => session.RequestedStarts == 1, "M n'a pas démarré sa propre session");
        driver.Milestone();   // la prise de possession de la session par le courtier est faite
        long idOfM = session.CurrentSessionId;

        driver.Block();                   // l'annulation postée ne pourra pas s'exécuter tout de suite
        cts.Cancel();                       // l'agent abandonne son appel d'outil
        session.PublishForCurrentSession("reponse dictee pour l agent");
        session.StartNextSession();  // N : une dictée humaine prend la main
        long idOfN = session.CurrentSessionId;
        driver.Release();                   // l'annulation de M s'exécute MAINTENANT

        await task.ConfigureAwait(true);
        WaitUntil(() => session.IgnoredCancellations >= 1, "l'annulation tardive n'a jamais été présentée");
        Assert.NotEqual(idOfM, idOfN);
        Assert.Equal(0, session.Cancellations);   // N n'a pas été annulée…
        Assert.True(session.IsActive);          // …et elle dicte toujours
    }

    // ─── Gardes du désabonnement et non-régression ───────────────────────────

    /// <summary>Démarrage refusé (pas de micro) : aucun handler résiduel.</summary>
    [Fact]
    public async Task Demarrage_refuse_aucun_abonnement_residuel()
    {
        using var driver = new ControlledDispatcher();
        var session = new FakeSession { StartError = "Aucun micro détecté." };
        var broker = new DictationBroker(session, driver.Dispatcher, TestLog.Create());

        var issue = await broker.DictateAsync("question", Delay, CancellationToken.None)
                                  .ConfigureAwait(true);

        Assert.Equal(DictationOutcomeKind.Failed, issue.Kind);
        Assert.Equal("Aucun micro détecté.", issue.Error);
        Assert.Equal(0, session.Subscribers);
    }

    /// <summary>Annexe D 205 : le badge ne dit plus que « Erreur ». Une dictée d'agent qui
    /// ne démarre pas doit donc porter sa cause jusqu'à l'humain, pas seulement à l'agent.</summary>
    [Fact]
    public async Task Demarrage_refuse_par_un_agent_la_cause_remonte_a_l_ecran()
    {
        using var driver = new ControlledDispatcher();
        var session = new FakeSession { StartError = "Aucun micro détecté." };
        var broker = new DictationBroker(session, driver.Dispatcher, TestLog.Create());
        using var server = new VoxLocal.Services.McpPipeServer(broker, TestLog.Create());
        string? shown = null;
        server.DictationFailed += cause => shown = cause;

        var response = await server.ProcessRequestAsync("{\"op\":\"dictate\",\"reason\":\"question\"}",
                                                        CancellationToken.None).ConfigureAwait(true);

        Assert.Equal("Aucun micro détecté.", shown);
        Assert.Contains("\"failed\"", response, StringComparison.Ordinal);
    }

    /// <summary>TryStart qui JETTE : le handler part quand même, sur le fil du dispatcher.
    /// Un abonnement résiduel capterait la dictée suivante, celle de quelqu'un d'autre.</summary>
    [Fact]
    public async Task Exception_au_demarrage_detache_tous_les_handlers()
    {
        using var driver = new ControlledDispatcher();
        var session = new FakeSession { ThrowOnStart = true };
        var broker = new DictationBroker(session, driver.Dispatcher, TestLog.Create());

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => broker.DictateAsync("question", Delay, CancellationToken.None)).ConfigureAwait(true);

        Assert.Equal(0, session.Subscribers);
    }

    /// <summary>Délai dépassé : la session est annulée — ciblée sur elle — et aucun handler
    /// ne survit à l'attente.</summary>
    [Fact]
    public async Task Delai_depasse_annule_la_session_et_detache_tous_les_handlers()
    {
        using var driver = new ControlledDispatcher();
        var session = new FakeSession();
        var broker = new DictationBroker(session, driver.Dispatcher, TestLog.Create());

        var issue = await broker.DictateAsync("question", TimeSpan.FromMilliseconds(50),
            CancellationToken.None).ConfigureAwait(true);

        Assert.Equal(DictationOutcomeKind.TimedOut, issue.Kind);
        Assert.Equal(1, session.Cancellations);
        Assert.Equal(0, session.IgnoredCancellations);
        Assert.Equal(0, session.Subscribers);
    }

    /// <summary>§7.12 — l'instruction de retouche passe par le MÊME courtier : elle garde
    /// ses 12 s de silence initial et reste hors historique.</summary>
    [Fact]
    public async Task Instruction_de_retouche_conserve_ses_parametres()
    {
        using var driver = new ControlledDispatcher();
        var session = new FakeSession();
        var broker = new DictationBroker(session, driver.Dispatcher, TestLog.Create());

        var task = broker.DictateAsync("instruction", Delay, CancellationToken.None,
            initialSilenceMs: DictationBroker.InstructionInitialSilenceMs, addToHistory: false);

        WaitUntil(() => session.RequestedStarts == 1, "l'instruction n'a pas démarré");
        driver.Milestone();
        session.PublishForCurrentSession("mets ca au passe");

        var issue = await task.ConfigureAwait(true);
        Assert.Equal(DictationOutcomeKind.Ok, issue.Kind);
        Assert.Equal(DictationBroker.InstructionInitialSilenceMs, session.LastSilenceMs);
        Assert.False(session.LastAddToHistory);
        Assert.Equal(TranscriptionMode.Prompt, session.LastMode);
        Assert.True(session.LastForceAutoStop);
    }

    // ─── Outillage ───────────────────────────────────────────────────────────

    private static void WaitUntil(Func<bool> condition, string message)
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
    private sealed class ControlledDispatcher : IDisposable
    {
        private readonly ManualResetEventSlim _barrier = new(false);
        public Dispatcher Dispatcher { get; }

        public ControlledDispatcher()
        {
            var ready = new ManualResetEventSlim(false);
            Dispatcher? dispatcher = null;
            var thread = new Thread(() =>
            {
                dispatcher = Dispatcher.CurrentDispatcher;
                ready.Set();
                Dispatcher.Run();
            })
            { IsBackground = true, Name = "dispatcher-courtier-test" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            ready.Wait(TimeSpan.FromSeconds(10));
            Dispatcher = dispatcher!;
        }

        /// <summary>Occupe le fil du dispatcher : tout ce qui est posté ensuite attend.
        /// L'ordre de la file garantit que cette opération passe la première.</summary>
        public void Block() => Dispatcher.InvokeAsync(() => _barrier.Wait(TimeSpan.FromSeconds(10)));

        public void Release() => _barrier.Set();

        /// <summary>Jalon d'ordonnancement — pas une attente calibrée : la file du
        /// dispatcher est FIFO, donc quand CETTE opération vide s'exécute, celle du
        /// courtier est terminée, prise de possession de la session comprise (§5.6.1,
        /// contrat 1). Sans ce jalon, le test publierait un résultat à un instant que la
        /// vraie session ne peut pas produire — elle ne finalise jamais avant d'avoir
        /// démarré — et mesurerait une course qui n'existe qu'au banc d'essai.</summary>
        public void Milestone() => Dispatcher.Invoke(() => { }, DispatcherPriority.Normal);

        public void Dispose()
        {
            _barrier.Set();
            Dispatcher.InvokeShutdown();
            _barrier.Dispose();
            // CA1816 : motif des tests voisins (cf. CredentialStoreTests).
            GC.SuppressFinalize(this);
        }
    }

    /// <summary>Session pilotée : elle n'ouvre aucun micro et publie ses résultats à la
    /// demande. <see cref="BeforeActivityRead"/> est le levier de l'entrelacement.</summary>
    private sealed class FakeSession : IDictationSession
    {
        private readonly object _lock = new();
        private Action<SessionResult>? _subscribers;
        private volatile bool _active;
        // §5.6.1, contrat 1 : identifiants monotones, jamais réutilisés — comme la vraie
        // session, chaque démarrage en réserve un neuf AVANT de pouvoir publier quoi que ce soit.
        private long _sequence;
        private long _currentId;

        public string? StartError { get; init; }
        /// <summary>TryStart jette au lieu de refuser : la panne la moins bien couverte.</summary>
        public bool ThrowOnStart { get; init; }
        public int RequestedStarts { get; private set; }
        public int Cancellations { get; private set; }
        /// <summary>Annulations différées présentées pour une session qui n'est plus la
        /// courante — elles doivent être ignorées, pas exécutées (§5.6.1, contrat 3).</summary>
        public int IgnoredCancellations { get; private set; }
        public int MaxSubscribers { get; private set; }
        public int? LastSilenceMs { get; private set; }
        public bool LastAddToHistory { get; private set; } = true;
        public bool LastForceAutoStop { get; private set; }
        public TranscriptionMode? LastMode { get; private set; }

        /// <summary>Joué UNE fois, au premier accès à <see cref="IsActive"/>.</summary>
        public Action? BeforeActivityRead { get; set; }

        /// <summary>Ouvre (ou ferme) une session qui n'est pas passée par le courtier —
        /// une dictée HUMAINE. Comme la vraie, l'ouverture réserve un identifiant neuf et
        /// la fermeture le CONSERVE : une session finie n'est pas une session sans nom.</summary>
        public void Activate(bool active)
        {
            if (active) Interlocked.Exchange(ref _currentId, Interlocked.Increment(ref _sequence));
            _active = active;
        }

        /// <summary>La session en cours s'achève et une autre prend la main (dictée
        /// humaine, réarmement de dictée continue §7.19).</summary>
        public void StartNextSession()
        {
            Activate(false);
            Activate(true);
        }

        public long CurrentSessionId => Interlocked.Read(ref _currentId);

        public void Publish(SessionResult result)
        {
            Action<SessionResult>? subscribers;
            lock (_lock) subscribers = _subscribers;
            subscribers?.Invoke(result);
        }

        /// <summary>Publie un résultat AU NOM de la session en cours — le seul cas où un
        /// abonné a le droit de le prendre pour le sien.</summary>
        public void PublishForCurrentSession(string text) =>
            Publish(new SessionResult(text, 1.0, false, null, SessionId: CurrentSessionId));

        public int Subscribers
        {
            get { lock (_lock) return _subscribers?.GetInvocationList().Length ?? 0; }
        }

        public bool IsActive
        {
            get
            {
                var before = BeforeActivityRead;
                BeforeActivityRead = null;
                before?.Invoke();
                return _active;
            }
        }

        public event Action<SessionResult>? SessionEnded
        {
            add
            {
                lock (_lock)
                {
                    _subscribers += value;
                    int n = _subscribers?.GetInvocationList().Length ?? 0;
                    if (n > MaxSubscribers) MaxSubscribers = n;
                }
            }
            remove { lock (_lock) _subscribers -= value; }
        }

        public bool TryStart(IntPtr targetWindow, bool clipboardFallbackIfNoTarget, out string? error,
                             int? initialSilenceTimeoutMs = null, bool forceAutoStop = false,
                             TranscriptionMode? mode = null, Task<bool>? targetHasTextInput = null,
                             bool addToHistory = true, bool continuous = false)
        {
            RequestedStarts++;
            LastSilenceMs = initialSilenceTimeoutMs;
            LastForceAutoStop = forceAutoStop;
            LastMode = mode;
            LastAddToHistory = addToHistory;

            if (ThrowOnStart) throw new InvalidOperationException("démarrage impossible (test)");

            error = StartError;
            if (StartError is not null) return false;
            Activate(true);
            return true;
        }

        /// <summary>Annulation directe (Échap) : comme la vraie session, elle publie un
        /// résultat annulé — sans quoi l'attente du courtier irait au bout de son délai.</summary>
        public void Cancel(string? notice = "")
        {
            if (!_active) return;
            Cancellations++;
            _active = false;
            Publish(new SessionResult("", 0, true, notice, SessionId: CurrentSessionId));
        }

        public void CancelSession(long sessionId, string? notice = "")
        {
            if (CurrentSessionId != sessionId)
            {
                IgnoredCancellations++;
                return;
            }
            Cancel(notice);
        }
    }
}
