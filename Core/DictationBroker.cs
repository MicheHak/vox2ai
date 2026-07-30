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

    private readonly TranscriptionSession _session;
    private readonly Dispatcher _dispatcher;   // thread UI (capture WASAPI + machine à états)
    private readonly Logger _log;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public DictationBroker(TranscriptionSession session, Dispatcher dispatcher, Logger log)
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

            void OnEnded(SessionResult r) => tcs.TrySetResult(r);
            _session.SessionEnded += OnEnded;
            try
            {
                bool started = false;
                bool humanBusy = false;
                string? error = null;

                // TryStart touche la capture WASAPI et la machine à états : toujours
                // sur le thread UI, comme HotkeyManager. Le test IsActive et TryStart
                // sont dans la même opération dispatcher → pas de course avec l'humain
                // qui prendrait la main entre les deux.
                await _dispatcher.InvokeAsync(() =>
                {
                    if (_session.IsActive) { humanBusy = true; return; }
                    // lot 16 (§3) : les sessions MCP parlent à un agent → mode Prompt
                    // (vocabulaire exact + fuzzy technique + retrait des hésitations).
                    started = _session.TryStart(IntPtr.Zero, clipboardFallbackIfNoTarget: false,
                        out error, initialSilenceTimeoutMs: initialSilenceMs ?? McpInitialSilenceMs,
                        forceAutoStop: true, mode: VoxLocal.Models.TranscriptionMode.Prompt,
                        addToHistory: addToHistory);
                });

                if (humanBusy)
                {
                    _log.Info("Demande MCP refusée : l'utilisateur dicte déjà (busy).");
                    return DictationOutcome.Busy;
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
                using var reg = ct.Register(() =>
                    _dispatcher.BeginInvoke(new Action(() => _session.Cancel())));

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
                    await _dispatcher.InvokeAsync(() => _session.Cancel());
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
                _session.SessionEnded -= OnEnded;
            }
        }
        finally
        {
            gate.Release();
        }
    }
}
