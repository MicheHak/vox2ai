// Core/DictationBroker.cs — dictée déclenchée par un tiers (lot 14, serveur MCP).
// Transforme l'API événementielle de TranscriptionSession en une API async, et
// sérialise les demandes : une seule session MCP à la fois, la dictée MANUELLE
// de l'utilisateur reste prioritaire (si l'humain dicte déjà → « busy »).
using System.Windows.Threading;
using VoxLocal.Services;

namespace VoxLocal.Core;

/// <summary>Issue d'une demande de dictée MCP, mappée ensuite vers le résultat d'outil.</summary>
public enum DictationOutcomeKind { Ok, Busy, Cancelled, TimedOut, Failed }

public sealed record DictationOutcome(DictationOutcomeKind Kind, string? Text = null, string? Error = null)
{
    public static DictationOutcome Ok(string text) => new(DictationOutcomeKind.Ok, Text: text);
    public static DictationOutcome Failed(string? error) => new(DictationOutcomeKind.Failed, Error: error);
    public static readonly DictationOutcome Busy = new(DictationOutcomeKind.Busy);
    public static readonly DictationOutcome Cancelled = new(DictationOutcomeKind.Cancelled);
    public static readonly DictationOutcome TimedOut = new(DictationOutcomeKind.TimedOut);
}

/// <summary>
/// Ce que le courtier (§7.14) a besoin de savoir d'une session de dictée — et rien de
/// plus. <see cref="TranscriptionSession"/> l'implémente ; la coupure existe parce que
/// cette classe est scellée et charge sherpa-onnx, alors que l'entrelacement de
/// l'AST-01 (§5.6.1) ne se démontre qu'avec une session pilotée et un dispatcher
/// contrôlé. Aucune capacité neuve : les quatre membres sont ceux qu'appelait déjà
/// <see cref="DictationBroker.DictateAsync"/>.
/// </summary>
public interface IDictationSession
{
    /// <summary>Une dictée est en cours — MCP ou humaine, le courtier ne distingue pas.</summary>
    bool IsActive { get; }

    /// <summary>§5.6.1, contrat 1 — identifiant immuable de la session en cours, réservé
    /// par <see cref="TryStart"/> avant tout callback du démarrage. Lu dans la MÊME
    /// opération dispatcher que le démarrage : c'est l'identifiant de la session que le
    /// courtier vient d'ouvrir, et le seul dont il accepte les événements.</summary>
    long CurrentSessionId { get; }

    /// <summary>Publié AVANT que <see cref="IsActive"/> retombe à faux (§5.6.1) : s'y
    /// abonner hors de l'opération dispatcher, c'est s'abonner à la dictée d'autrui.</summary>
    event Action<SessionResult>? SessionEnded;

    // CA1716 : `error` heurte un mot réservé de VB. Le membre reflète à l'identique
    // TranscriptionSession.TryStart — le renommer désaccorderait l'implémentation et
    // les appels nommés des deux côtés, pour un langage que ce dépôt n'expose à personne.
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1716:Identifiers should not match keywords",
        Justification = "Miroir exact de TranscriptionSession.TryStart ; aucun consommateur VB.")]
    bool TryStart(IntPtr targetWindow, bool clipboardFallbackIfNoTarget, out string? error,
                  int? initialSilenceTimeoutMs = null, bool forceAutoStop = false,
                  VoxLocal.Models.TranscriptionMode? mode = null, Task<bool>? targetHasTextInput = null,
                  bool addToHistory = true, bool continuous = false);

    void Cancel(string? notice = "Dictée annulée");

    /// <summary>§5.6.1, contrat 3 — annulation CIBLÉE : sans effet si la session en cours
    /// n'est plus celle-là. Tout ce que le courtier poste en différé passe par ici.</summary>
    void CancelSession(long sessionId, string? notice = "Dictée annulée");
}

/// <summary>
/// Passerelle async au-dessus de <see cref="TranscriptionSession"/> pour les
/// dictées déclenchées par un agent (lot 14). Une session MCP :
/// silence initial porté à 45 s (le temps de lire la question, piège n°2) et
/// arrêt sur silence forcé (piège n°3). Jamais d'injection ni de presse-papiers :
/// le transcript est renvoyé à l'appelant.
/// </summary>
// CA1001 (audit 29/07, H1 / lot L2) : singleton PARTAGÉ — créé par App, référencé
// sans possession par McpPipeServer, NoteBubbleManager et NoteBubbleWindow. Le rendre
// IDisposable propagerait CA1001 à chacun de ces porteurs (aucun ne possède l'instance).
// _gate (SemaphoreSlim) vit le temps du processus. Faux positif de partage, justifié.
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable",
    Justification = "Singleton partagé (App le crée, plusieurs types le référencent) : IDisposable cascaderait CA1001 sur ses porteurs. _gate vit le temps du processus.")]
public sealed class DictationBroker
{
    // Sessions MCP : 45 s de silence initial avant abandon (§4.4, lot 14 piège n°2).
    private const int McpInitialSilenceMs = 45_000;

    /// <summary>Instruction de retouche IA (§7.12) : 12 s. Les 45 s des sessions MCP
    /// existent pour laisser à l'utilisateur le temps de LIRE la question d'un agent ;
    /// ici il vient de cliquer sur un bouton et sait déjà quoi dire — attendre 45 s en
    /// silence donnerait l'impression que l'application a planté.</summary>
    public const int InstructionInitialSilenceMs = 12_000;

    private readonly IDictationSession _session;
    private readonly Dispatcher _dispatcher;   // thread UI (capture WASAPI + machine à états)
    private readonly Logger _log;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public DictationBroker(IDictationSession session, Dispatcher dispatcher, Logger log)
    {
        _session = session;
        _dispatcher = dispatcher;
        _log = log;
    }

    /// <summary>
    /// Démarre une dictée pour un appelant externe et attend le transcript.
    /// reason : contexte (la question posée) — journalisé en longueur seulement.
    /// timeout : borne haute côté agent ; au-delà la dictée est annulée.
    /// ct : annulation venant de l'agent (il a abandonné l'appel d'outil).
    /// </summary>
    public async Task<DictationOutcome> DictateAsync(string reason, TimeSpan timeout, CancellationToken ct,
                                                     int? initialSilenceMs = null, bool addToHistory = true)
    {
        // Sérialise les demandes MCP : une seule à la fois. 2 s d'attente, sinon busy.
        SemaphoreSlim gate = _gate;
        bool acquired;
        try
        {
            acquired = await gate.WaitAsync(TimeSpan.FromSeconds(2), ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return DictationOutcome.Cancelled;
        }
        if (!acquired)
            return DictationOutcome.Busy;

        try
        {
            // RunContinuationsAsynchronously : SessionEnded est levé depuis
            // Task.Run(FinalizeSession) — on ne veut pas exécuter la suite du
            // broker sur ce thread de finalisation.
            var tcs = new TaskCompletionSource<SessionResult>(
                TaskCreationOptions.RunContinuationsAsynchronously);

            // §5.6.1, contrats 1 à 3 (AST-01) : l'attente appartient à UNE session,
            // désignée par son identifiant. 0 = « je ne possède encore aucune session »,
            // et aucun résultat ne porte 0 : tant que l'identifiant n'est pas connu, rien
            // n'est accepté. Volatile parce que l'affectation a lieu sur le fil du
            // dispatcher et la lecture sur le fil de finalisation.
            long ownedId = 0;

            // Filtrer sur l'identifiant, jamais sur « je suis abonné » : un abonnement sans
            // destinataire est un abonnement à tout le monde (Annexe D 180).
            void OnEnded(SessionResult r)
            {
                if (r.SessionId != 0 && r.SessionId == Volatile.Read(ref ownedId))
                    tcs.TrySetResult(r);
            }

            try
            {
                bool started = false;
                bool humanBusy = false;
                bool cancelledBeforeStart = false;
                string? error = null;

                // TryStart touche la capture WASAPI et la machine à états : toujours
                // sur le thread UI, comme HotkeyManager. Le test IsActive et TryStart
                // sont dans la même opération dispatcher → pas de course avec l'humain
                // qui prendrait la main entre les deux.
                //
                // AST-01 (§5.6.1) : l'ABONNEMENT est dans cette même opération, après le
                // refus « busy » et avant le démarrage. S'abonner plus tôt — avant
                // d'attendre son tour sur le dispatcher — c'est s'abonner à TOUS les
                // SessionEnded, donc à celui de la dictée HUMAINE qui finit entre-temps :
                // SessionEnded part avant que IsActive retombe, le TCS se remplissait du
                // texte de l'humain, et ce texte partait chez l'appelant externe.
                await _dispatcher.InvokeAsync(() =>
                {
                    if (_session.IsActive) { humanBusy = true; return; }
                    // Le jeton a pu tomber pendant l'attente du tour : ne pas ouvrir le
                    // micro pour une demande que l'agent a déjà abandonnée.
                    if (ct.IsCancellationRequested) { cancelledBeforeStart = true; return; }

                    _session.SessionEnded += OnEnded;
                    try
                    {
                        // lot 16 (§3) : les sessions MCP parlent à un agent → mode Prompt
                        // (vocabulaire exact + fuzzy technique + retrait des hésitations).
                        started = _session.TryStart(IntPtr.Zero, clipboardFallbackIfNoTarget: false,
                            out error, initialSilenceTimeoutMs: initialSilenceMs ?? McpInitialSilenceMs,
                            forceAutoStop: true, mode: VoxLocal.Models.TranscriptionMode.Prompt,
                            addToHistory: addToHistory);
                    }
                    finally
                    {
                        // Démarrage refusé ou qui jette : se détacher TOUT DE SUITE, sur
                        // le thread du dispatcher. Attendre le `finally` extérieur
                        // laisserait une fenêtre où une session d'autrui peut finir.
                        if (!started) _session.SessionEnded -= OnEnded;
                        // Sinon : prendre possession de la session qui vient d'être ouverte,
                        // dans la MÊME opération dispatcher. L'identifiant a été réservé en
                        // tête de TryStart (§5.6.1, contrat 1), donc avant l'ouverture du
                        // micro et avant le premier worker. Si une fin de session se glissait
                        // malgré tout entre ces deux instructions, son résultat serait ignoré
                        // et l'attente irait au bout de son délai : on échoue du côté FERMÉ,
                        // jamais en remettant à un tiers un texte qui n'est pas le sien.
                        else Volatile.Write(ref ownedId, _session.CurrentSessionId);
                    }
                });

                if (humanBusy)
                {
                    _log.Info("Demande MCP refusée : l'utilisateur dicte déjà (busy).");
                    return DictationOutcome.Busy;
                }
                if (cancelledBeforeStart)
                {
                    _log.Info("Demande MCP : abandonnée par l'agent avant l'ouverture du micro.");
                    return DictationOutcome.Cancelled;
                }
                if (!started)
                {
                    _log.Warn($"Demande MCP : démarrage impossible — {error}");
                    return DictationOutcome.Failed(error);
                }

                _log.Info($"Session MCP démarrée (question : {reason.Length} caractères, " +
                          $"timeout {timeout.TotalSeconds:F0} s).");

                // L'agent peut abandonner l'appel d'outil → on annule la dictée
                // (Cancel jette le transcript, comme Échap).
                //
                // §5.6.1, contrat 3 : l'annulation VISE l'identifiant possédé. Postée en
                // différé, elle peut s'exécuter après la fin de cette session — assez tard
                // pour couper la dictée suivante, celle d'un humain qui n'a rien demandé.
                long cancelId = Volatile.Read(ref ownedId);
                using var reg = ct.Register(() =>
                    _dispatcher.BeginInvoke(new Action(() => _session.CancelSession(cancelId))));

                // Minuteur lié à ct pour être coupé dès que la session finit (pas de
                // minuteur qui traîne pendant tout le timeout).
                using var delayCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                var timeoutTask = Task.Delay(timeout, delayCts.Token);
                var completed = await Task.WhenAny(tcs.Task, timeoutTask).ConfigureAwait(false);
                delayCts.Cancel();

                if (completed != tcs.Task)
                {
                    // Le minuteur a gagné : soit vrai dépassement de délai, soit ct
                    // a été déclenché (WhenAny peut voir le minuteur annulé avant tcs).
                    // Ciblée elle aussi (§5.6.1, contrat 3) : le fil du dispatcher peut être
                    // occupé, et cette opération s'exécuter après le démarrage d'une autre.
                    await _dispatcher.InvokeAsync(() => _session.CancelSession(cancelId));
                    // Attendre la finalisation effective (IsActive repasse à false)
                    // avant de libérer le gate : sinon l'appel MCP suivant verrait
                    // un faux « busy ».
                    await Task.WhenAny(tcs.Task, Task.Delay(TimeSpan.FromSeconds(3))).ConfigureAwait(false);

                    if (ct.IsCancellationRequested)
                    {
                        _log.Info("Session MCP : annulée par l'agent.");
                        return DictationOutcome.Cancelled;
                    }
                    _log.Info("Session MCP : délai dépassé, aucune réponse.");
                    return DictationOutcome.TimedOut;
                }

                var result = await tcs.Task.ConfigureAwait(false);
                if (result.Cancelled)
                {
                    _log.Info("Session MCP : annulée par l'utilisateur (Échap).");
                    return DictationOutcome.Cancelled;
                }
                _log.Info($"Session MCP : transcript de {result.Text.Length} caractères remis à l'agent.");
                return DictationOutcome.Ok(result.Text);
            }
            finally
            {
                // Toujours se désabonner : sinon chaque appel MCP laisse un handler mort.
                // Sans objet quand on n'a jamais été abonné (busy, jeton annulé, démarrage
                // refusé) — un `-=` sur un abonnement absent ne fait rien.
                _session.SessionEnded -= OnEnded;
            }
        }
        finally
        {
            gate.Release();
        }
    }
}
