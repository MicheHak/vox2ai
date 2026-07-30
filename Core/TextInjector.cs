// Core/TextInjector.cs — injection presse-papiers + Ctrl+V (§8).
// Séquence §8.2 : mémoriser → placer → 40 ms → Ctrl+V → 120 ms → restaurer.
using System.Windows;
using VoxLocal.Native;
using VoxLocal.Services;

namespace VoxLocal.Core;

public enum InjectionOutcome
{
    Injected,               // texte collé dans la cible
    TargetLost,             // fenêtre cible disparue ou plus au premier plan (§8.6)
    ClipboardUnavailable,   // presse-papiers verrouillé malgré les réessais (§8.3)
}

public sealed record InjectionReport(InjectionOutcome Outcome, string? UserNotice);

public sealed class TextInjector
{
    private readonly Logger _log;

    public TextInjector(Logger log)
    {
        _log = log;
    }

    /// <summary>
    /// Injecte le texte dans la fenêtre cible. Appelable depuis n'importe quel
    /// thread : le travail s'exécute sur un thread STA dédié (exigence du
    /// presse-papiers), l'appelant est bloqué le temps de la séquence (~200 ms).
    /// </summary>
    public InjectionReport Inject(string text, IntPtr targetWindow, bool preserveClipboard)
    {
        InjectionReport report = new(InjectionOutcome.ClipboardUnavailable,
            "Presse-papiers inaccessible — texte conservé dans l'historique");
        var thread = new Thread(() =>
        {
            try
            {
                report = InjectCore(text, targetWindow, preserveClipboard);
            }
            catch (Exception ex)
            {
                _log.Error("Échec inattendu de l'injection", ex);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        thread.Join();
        _log.Info($"Injection : {report.Outcome}");
        return report;
    }

    private InjectionReport InjectCore(string text, IntPtr targetWindow, bool preserveClipboard)
    {
        // §8.6 (révisé après test terrain) : si la cible existe encore mais n'est
        // plus au premier plan (l'utilisateur a cliqué ailleurs pendant la dictée),
        // on la RÉACTIVE avant de coller. Le repli « texte copié » n'intervient
        // que si la fenêtre a disparu ou refuse de revenir au premier plan.
        if (!Win32.IsWindow(targetWindow))
        {
            TryClipboard(() => ClipboardPrivacy.SetText(text));
            return new InjectionReport(InjectionOutcome.TargetLost,
                "Fenêtre cible fermée — texte copié dans le presse-papiers");
        }

        if (Win32.GetForegroundWindow() != targetWindow)
        {
            // Une entrée synthétique de notre processus lève la restriction de
            // SetForegroundWindow (le dernier événement d'entrée vient de nous).
            var altUp = new[] { Win32.KeyUp((ushort)Win32.VK_MENU) };
            _ = Win32.SendInput(1, altUp, System.Runtime.InteropServices.Marshal.SizeOf<Win32.INPUT>());
            if (Win32.IsIconic(targetWindow))
                Win32.ShowWindow(targetWindow, Win32.SW_RESTORE);
            Win32.SetForegroundWindow(targetWindow);
            Thread.Sleep(150);

            if (Win32.GetForegroundWindow() != targetWindow)
            {
                TryClipboard(() => ClipboardPrivacy.SetText(text));
                return new InjectionReport(InjectionOutcome.TargetLost,
                    "Fenêtre cible perdue — texte copié dans le presse-papiers");
            }
            _log.Info("Fenêtre cible réactivée avant injection.");
        }

        // 1. Mémoriser le contenu actuel (§8.2, §8.4)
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
        if (!inspected)
            return new InjectionReport(InjectionOutcome.ClipboardUnavailable,
                "Presse-papiers inaccessible — texte conservé dans l'historique");

        // §8.4 (révisé après test terrain) : l'injection a TOUJOURS lieu — la
        // fonction principale ne doit jamais sembler en panne. Le contenu non
        // textuel, non restaurable, est écrasé ; l'utilisateur en est notifié.

        // 2. Placer le texte transcrit
        if (!TryClipboard(() => ClipboardPrivacy.SetText(text)))
            return new InjectionReport(InjectionOutcome.ClipboardUnavailable,
                "Presse-papiers inaccessible — texte conservé dans l'historique");

        // 3. Propagation du presse-papiers (§8.2)
        Thread.Sleep(40);

        // 4. Ctrl+V — après relâchement des modificateurs encore enfoncés (§8.5)
        WaitForModifierRelease();
        SendCtrlV();

        // 5. Traitement du collage par l'application cible (§8.2)
        Thread.Sleep(120);

        // 6. Restaurer uniquement si le contenu initial était du texte (§8.4)
        // Écriture EN CLAIR, délibérément : ce texte est celui de l'utilisateur, pas
        // une transcription. L'exclure (§8.4 v1.3) le retirerait de son propre
        // historique Win+V, où il se trouvait avant que VoxLocal ne passe.
        if (hadText && preserveClipboard)
            TryClipboard(() => Clipboard.SetText(previousText));

        return new InjectionReport(InjectionOutcome.Injected,
            hadNonText && preserveClipboard
                ? "Le contenu non textuel du presse-papiers n'a pas pu être préservé."
                : null);
    }

    /// <summary>Copie simple vers le presse-papiers (repli sans fenêtre cible), sur thread STA.</summary>
    // CA1822 : laissée méthode d'instance. Elle appartient à la surface publique de l'injecteur
    // (sœur d'Inject) et est appelée sur _injector en quatre sites (App, TranscriptionSession,
    // NoteBubbleWindow ×2) ; la passer static obligerait à requalifier ces appels pour un gain nul
    // — elle démarre un thread STA. Suppression justifiée plutôt que fix mécanique.
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Marquer les membres comme static",
        Justification = "Méthode d'instance publique de la surface de l'injecteur, appelée sur _injector ; la passer static obligerait à requalifier 4 sites d'appel pour un gain nul (elle démarre un thread STA).")]
    public bool CopyToClipboard(string text)
    {
        bool ok = false;
        var thread = new Thread(() => ok = TryClipboard(() => ClipboardPrivacy.SetText(text)));
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        thread.Join();
        return ok;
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
