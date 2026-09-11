// Core/TextInjector.cs — injection presse-papiers + Ctrl+V (§8).
// Séquence §8.2 : mémoriser → placer → 40 ms → Ctrl+V → 120 ms → restaurer.
// §8.7 (audit Astra, AST-07) : le thread STA interne RESTE — le presse-papiers l'exige
// (§8.3) —, mais l'appelant ne fait plus `thread.Join()`. Le fil UI héberge les hooks bas
// niveau (molette §7.16, double-Ctrl §7.17, Échap §7.8) et Windows retire SILENCIEUSEMENT
// un hook qui dépasse son délai : il confie donc le travail et retourne à sa boucle de
// messages.
using System.Windows;
using VoxLocal.Native;
using VoxLocal.Services;

namespace VoxLocal.Core;

public enum InjectionOutcome
{
    Injected,               // texte collé dans la cible
    TargetLost,             // fenêtre cible disparue ou plus au premier plan (§8.6)
    ClipboardUnavailable,   // presse-papiers verrouillé malgré les réessais (§8.3)
    Canceled,               // §8.7 contrat 6 : abandonné AVANT l'effet, jamais de collage tardif
}

/// <summary>
/// §8.7 contrat 5 — les deux politiques de réactivation, PORTÉES PAR L'APPEL et jamais
/// déduites d'un état global. Les fondre est l'erreur que l'audit désigne comme tentante :
/// la dictée ordinaire ramène sa cible au premier plan (§8.6) ; la retouche de sélection ne
/// le fait JAMAIS (§7.13.6) — elle collerait par-dessus ce qui est maintenant sélectionné,
/// ailleurs — et dégrade en bulle.
/// </summary>
public enum ForegroundPolicy
{
    /// <summary>Dictée ordinaire (§8.6) : réactiver la cible si elle a perdu le premier plan.</summary>
    Reactivate,

    /// <summary>Retouche de sélection (§7.13.6) : la cible doit être au premier plan, sinon dégrader.</summary>
    RequireForeground,
}

public sealed record InjectionReport(InjectionOutcome Outcome, string? UserNotice);

/// <summary>Contenu du presse-papiers relevé avant l'injection (§8.2, §8.4).</summary>
public readonly record struct ClipboardSnapshot(bool HadText, bool HadNonText, string PreviousText);

/// <summary>
/// Frontière plateforme de l'injection (§8.7) : tout ce que la séquence fait AU SYSTÈME.
/// C'est le seul point non testable du chemin ; la logique de décision — revalidation de la
/// cible, sérialisation, annulation — est exercée par un double. Implémentation de
/// production : <see cref="Win32InjectionPlatform"/>.
/// </summary>
public interface IInjectionPlatform
{
    bool IsWindow(IntPtr hwnd);
    IntPtr GetForegroundWindow();

    /// <summary>Ruse du §8.6 : entrée synthétique, SW_RESTORE si minimisée, SetForegroundWindow, 150 ms.</summary>
    void Reactivate(IntPtr hwnd);

    /// <summary>Relève le presse-papiers ; <c>null</c> s'il est resté inaccessible (§8.3).</summary>
    ClipboardSnapshot? ReadClipboard();

    /// <summary>Pose le texte transcrit — exclu de l'historique Win+V (§8.4 v1.3).</summary>
    bool SetTranscribedText(string text);

    /// <summary>Restaure le texte de l'utilisateur, EN CLAIR : il était déjà dans son Win+V (§8.4).</summary>
    bool RestoreUserText(string text);

    /// <summary>Temporisations §8.2 (propagation 40 ms, traitement du collage 120 ms).</summary>
    void Pause(int ms);

    /// <summary>§8.5 : attendre le relâchement des modificateurs, puis Ctrl↓ V↓ V↑ Ctrl↑.</summary>
    void SendPaste();
}

/// <summary>Implémentation de production de <see cref="IInjectionPlatform"/> (§8.2 à §8.5).</summary>
public sealed class Win32InjectionPlatform : IInjectionPlatform
{
    public bool IsWindow(IntPtr hwnd) => Win32.IsWindow(hwnd);

    public IntPtr GetForegroundWindow() => Win32.GetForegroundWindow();

    public void Reactivate(IntPtr hwnd)
    {
        // Une entrée synthétique de notre processus lève la restriction de
        // SetForegroundWindow (le dernier événement d'entrée vient de nous).
        var altUp = new[] { Win32.KeyUp((ushort)Win32.VK_MENU) };
        _ = Win32.SendInput(1, altUp, System.Runtime.InteropServices.Marshal.SizeOf<Win32.INPUT>());
        if (Win32.IsIconic(hwnd))
            Win32.ShowWindow(hwnd, Win32.SW_RESTORE);
        Win32.SetForegroundWindow(hwnd);
        Thread.Sleep(150);
    }

    public ClipboardSnapshot? ReadClipboard()
    {
        bool hadText = false;
        bool hadNonText = false;
        string previousText = "";
        bool inspected = TryClipboard(() =>
        {
            var data = Clipboard.GetDataObject();
            if (data is null) return;
            if (data.GetDataPresent(DataFormats.UnicodeText) || data.GetDataPresent(DataFormats.Text))
            {
                hadText = true;
                previousText = Clipboard.GetText();
            }
            else if (data.GetFormats(false).Length > 0)
            {
                hadNonText = true;
            }
        });
        return inspected ? new ClipboardSnapshot(hadText, hadNonText, previousText) : null;
    }

    public bool SetTranscribedText(string text) => TryClipboard(() => ClipboardPrivacy.SetText(text));

    public bool RestoreUserText(string text) => TryClipboard(() => Clipboard.SetText(text));

    public void Pause(int ms) => Thread.Sleep(ms);

    public void SendPaste()
    {
        WaitForModifierRelease();
        SendCtrlV();
    }

    /// <summary>Boucle de réessai du presse-papiers (§8.3) : 5 tentatives, 20 ms.</summary>
    private static bool TryClipboard(Action action, int attempts = 5, int delayMs = 20)
    {
        for (int i = 0; i < attempts; i++)
        {
            try
            {
                action();
                return true;
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                Thread.Sleep(delayMs);
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                Thread.Sleep(delayMs);
            }
        }
        return false;
    }

    /// <summary>§8.5 : attendre jusqu'à 200 ms que Shift, Alt et Win soient relâchés
    /// (Ctrl est exclu : la séquence l'enfonce elle-même).</summary>
    private static void WaitForModifierRelease()
    {
        for (int elapsed = 0; elapsed < 200; elapsed += 10)
        {
            if (!Win32.IsKeyDown(Win32.VK_SHIFT) &&
                !Win32.IsKeyDown(Win32.VK_MENU) &&
                !Win32.IsKeyDown(Win32.VK_LWIN) &&
                !Win32.IsKeyDown(Win32.VK_RWIN))
                return;
            Thread.Sleep(10);
        }
    }

    /// <summary>Ordre strict : Ctrl↓, V↓, V↑, Ctrl↑ (§8.5).</summary>
    private static void SendCtrlV()
    {
        var inputs = new[]
        {
            Win32.KeyDown((ushort)Win32.VK_CONTROL),
            Win32.KeyDown((ushort)Win32.VK_V),
            Win32.KeyUp((ushort)Win32.VK_V),
            Win32.KeyUp((ushort)Win32.VK_CONTROL),
        };
        _ = Win32.SendInput((uint)inputs.Length, inputs, System.Runtime.InteropServices.Marshal.SizeOf<Win32.INPUT>());
    }
}

// CA1001 (même cas que DictationBroker, audit 29/07 H1) : singleton PARTAGÉ — créé par App,
// référencé sans possession par TranscriptionSession, NoteBubbleWindow et FavoritesWindow.
// Le rendre IDisposable propagerait CA1001 à chacun de ces porteurs. _gate (SemaphoreSlim)
// vit le temps du processus. Faux positif de partage, justifié.
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable",
    Justification = "Singleton partagé (App le crée, plusieurs types le référencent) : IDisposable cascaderait CA1001 sur ses porteurs. _gate vit le temps du processus.")]
public sealed class TextInjector
{
    private readonly Logger _log;
    private readonly IInjectionPlatform _platform;

    /// <summary>§8.7 contrat 3 : UNE transaction presse-papiers à la fois, dans l'ordre
    /// d'arrivée. Rendre l'injection asynchrone SANS cette sérialisation serait pire que
    /// de la laisser synchrone : deux remises simultanées entrelaceraient leurs
    /// mémorisation / écriture / Ctrl+V / restauration, et l'une restaurerait le contenu de
    /// l'autre. Le verrou est d'instance : App crée un injecteur unique et le passe à tous
    /// ses porteurs (racine de composition, App.xaml.cs).</summary>
    private readonly SemaphoreSlim _gate = new(1, 1);

    public TextInjector(Logger log, IInjectionPlatform? platform = null)
    {
        _log = log;
        _platform = platform ?? new Win32InjectionPlatform();
    }

    /// <summary>
    /// §8.7 contrat 1 — injecte le texte dans la fenêtre cible sans jamais bloquer
    /// l'appelant. Le travail s'exécute sur un thread STA dédié (exigence du
    /// presse-papiers) ; le fil UI attend une <see cref="Task"/> et continue de traiter
    /// ses messages, donc ses hooks bas niveau.
    /// </summary>
    /// <param name="policy">§8.7 contrat 5 : politique de réactivation, explicite.</param>
    public Task<InjectionReport> InjectAsync(string text, IntPtr targetWindow, bool preserveClipboard,
        ForegroundPolicy policy, CancellationToken ct = default)
        => RunExclusiveAsync(
            () => InjectCore(text, targetWindow, preserveClipboard, policy, ct),
            new InjectionReport(InjectionOutcome.ClipboardUnavailable,
                "Presse-papiers inaccessible — texte conservé dans l'historique"),
            new InjectionReport(InjectionOutcome.Canceled, null),
            report => _log.Info($"Injection : {report.Outcome}"),
            ct);

    /// <summary>Copie simple vers le presse-papiers (repli sans fenêtre cible). Passe par la
    /// MÊME sérialisation que l'injection : c'est une transaction presse-papiers de plus
    /// (§8.7 contrat 3).</summary>
    public Task<bool> CopyToClipboardAsync(string text, CancellationToken ct = default)
        => RunExclusiveAsync(
            () => !ct.IsCancellationRequested && _platform.SetTranscribedText(text),
            false, false, null, ct);

    // ─── Ponts synchrones transitoires ([D1b] les retire) ────────────────────
    // Les appelants pas encore convertis (TranscriptionSession, FavoritesWindow,
    // NoteBubbleWindow) passent encore par ici. `GetAwaiter().GetResult()` ne réintroduit
    // pas d'interblocage — toute la chaîne est en `ConfigureAwait(false)` —, mais il
    // bloque bien son appelant : c'est exactement ce que le §8.7 contrat 2 exige de
    // supprimer, et ces trois sites restent donc à convertir.

    /// <summary>Transitoire (§8.7 contrat 2) : à remplacer par <see cref="InjectAsync"/>.</summary>
    public InjectionReport Inject(string text, IntPtr targetWindow, bool preserveClipboard)
        => InjectAsync(text, targetWindow, preserveClipboard, ForegroundPolicy.Reactivate)
            .GetAwaiter().GetResult();

    /// <summary>Transitoire (§8.7 contrat 2) : à remplacer par <see cref="CopyToClipboardAsync"/>.</summary>
    public bool CopyToClipboard(string text)
        => CopyToClipboardAsync(text).GetAwaiter().GetResult();

    /// <summary>
    /// Sérialise (§8.7 contrat 3) puis exécute <paramref name="work"/> sur un thread STA
    /// neuf. L'attente du verrou est elle-même annulable : une remise abandonnée ne prend
    /// jamais son tour.
    /// </summary>
    private async Task<T> RunExclusiveAsync<T>(Func<T> work, T onFailure, T onCanceled,
        Action<T>? trace, CancellationToken ct)
    {
        try
        {
            await _gate.WaitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return onCanceled;
        }

        try
        {
            var result = await RunOnStaAsync(work, onFailure).ConfigureAwait(false);
            trace?.Invoke(result);
            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Thread STA dédié (§8.3) — mais signalé par une <see cref="Task"/> : plus
    /// aucun <c>Join()</c> sur le fil de l'appelant (§8.7 contrat 1).</summary>
    private Task<T> RunOnStaAsync<T>(Func<T> work, T onFailure)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                done.SetResult(work());
            }
#pragma warning disable CA1031 // le worker ne doit JAMAIS remonter une exception brute (§8.7 contrat 7)
            catch (Exception ex)
#pragma warning restore CA1031
            {
                _log.Error("Échec inattendu de l'injection", ex);
                done.SetResult(onFailure);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        return done.Task;
    }

    private InjectionReport InjectCore(string text, IntPtr targetWindow, bool preserveClipboard,
        ForegroundPolicy policy, CancellationToken ct)
    {
        // §8.7 contrat 6 : une attente abandonnée n'écrit rien du tout.
        if (ct.IsCancellationRequested)
            return new InjectionReport(InjectionOutcome.Canceled, null);

        // §8.7 contrat 4 : la cible est revalidée ICI, dans le worker — entre l'appel et
        // l'effet il y a désormais une attente, et le premier plan a pu changer.
        if (!_platform.IsWindow(targetWindow))
        {
            _platform.SetTranscribedText(text);
            return new InjectionReport(InjectionOutcome.TargetLost,
                "Fenêtre cible fermée — texte copié dans le presse-papiers");
        }

        if (_platform.GetForegroundWindow() != targetWindow)
        {
            // §8.7 contrat 5 : la retouche ne réactive JAMAIS (§7.13.6) — elle dégrade.
            if (policy == ForegroundPolicy.RequireForeground)
            {
                _platform.SetTranscribedText(text);
                return new InjectionReport(InjectionOutcome.TargetLost,
                    "Fenêtre cible perdue — texte copié dans le presse-papiers");
            }

            // §8.6 (révisé après test terrain) : si la cible existe encore mais n'est plus
            // au premier plan (l'utilisateur a cliqué ailleurs pendant la dictée), on la
            // RÉACTIVE avant de coller.
            _platform.Reactivate(targetWindow);
            if (_platform.GetForegroundWindow() != targetWindow)
            {
                _platform.SetTranscribedText(text);
                return new InjectionReport(InjectionOutcome.TargetLost,
                    "Fenêtre cible perdue — texte copié dans le presse-papiers");
            }
            _log.Info("Fenêtre cible réactivée avant injection.");
        }

        // 1. Mémoriser le contenu actuel (§8.2, §8.4)
        if (_platform.ReadClipboard() is not { } before)
            return new InjectionReport(InjectionOutcome.ClipboardUnavailable,
                "Presse-papiers inaccessible — texte conservé dans l'historique");

        // §8.4 (révisé après test terrain) : l'injection a TOUJOURS lieu — la fonction
        // principale ne doit jamais sembler en panne. Le contenu non textuel, non
        // restaurable, est écrasé ; l'utilisateur en est notifié.

        // §8.7 contrat 6 : jeton consulté AVANT l'écriture du presse-papiers.
        if (ct.IsCancellationRequested)
            return new InjectionReport(InjectionOutcome.Canceled, null);

        // 2. Placer le texte transcrit
        if (!_platform.SetTranscribedText(text))
            return new InjectionReport(InjectionOutcome.ClipboardUnavailable,
                "Presse-papiers inaccessible — texte conservé dans l'historique");

        // 3. Propagation du presse-papiers (§8.2)
        _platform.Pause(40);

        // §8.7 contrat 6 : jeton consulté AVANT SendInput — zéro collage tardif.
        if (ct.IsCancellationRequested)
            return new InjectionReport(InjectionOutcome.Canceled, null);

        // §8.7 contrat 4 : dernière lecture de la cible, immédiatement avant l'effet. Le
        // texte est déjà dans le presse-papiers : le repli « texte copié » reste honnête.
        if (_platform.GetForegroundWindow() != targetWindow)
            return new InjectionReport(InjectionOutcome.TargetLost,
                "Fenêtre cible perdue — texte copié dans le presse-papiers");

        // 4. Ctrl+V — après relâchement des modificateurs encore enfoncés (§8.5)
        _platform.SendPaste();

        // 5. Traitement du collage par l'application cible (§8.2)
        _platform.Pause(120);

        // 6. Restaurer uniquement si le contenu initial était du texte (§8.4)
        if (before.HadText && preserveClipboard)
            _platform.RestoreUserText(before.PreviousText);

        return new InjectionReport(InjectionOutcome.Injected,
            before.HadNonText && preserveClipboard
                ? "Le contenu non textuel du presse-papiers n'a pas pu être préservé."
                : null);
    }
}
