// Core/SelectionCapture.cs — capture du texte sélectionné dans l'application active (§7.13.3).
// Seule brique neuve du lot 18 : tout le reste du parcours réutilise DictationBroker,
// AiRewriteService, FocusProbe et TextInjector sans les modifier.
using System.Windows;
using VoxLocal.Native;
using VoxLocal.Services;

namespace VoxLocal.Core;

public enum SelectionCaptureStatus
{
    Ok,                    // du texte a été copié
    NothingSelected,       // la séquence du presse-papiers n'a pas bougé, ou contenu non textuel
    ConsoleRefused,        // §7.13.2 : Ctrl+C interromprait le processus en cours
    TooLong,               // au-delà de la borne : on prévient, on ne tronque jamais
    ClipboardUnavailable,  // presse-papiers tenu par une autre application malgré les reprises
}

/// <summary>Issue d'une capture. <see cref="Message"/> est prêt à être affiché tel
/// quel en notification — en français, sans jargon.</summary>
public sealed record SelectionCaptureResult(
    SelectionCaptureStatus Status, string? Text = null, string? Message = null)
{
    public bool IsOk => Status == SelectionCaptureStatus.Ok && !string.IsNullOrWhiteSpace(Text);
}

/// <summary>
/// §7.13.3 — copie la sélection courante par un `Ctrl+C` synthétique, en préservant le
/// presse-papiers.
///
/// TOUT le lot tient sur un fait : un `Ctrl+C` sur une sélection vide est un no-op
/// SILENCIEUX. Le presse-papiers garde son contenu précédent et rien dans l'API ne
/// distingue « la sélection a été copiée » de « il n'y avait rien à copier ». Sans la
/// sentinelle `GetClipboardSequenceNumber`, VoxLocal retoucherait le texte copié une
/// heure plus tôt et l'écraserait par-dessus la sélection supposée.
/// </summary>
public static class SelectionCapture
{
    /// <summary>Délai maximal accordé à l'application pour honorer le Ctrl+C.
    /// Au-delà, on considère que rien n'était sélectionné (§7.13.3).</summary>
    private const int CopyTimeoutMs = 600;
    private const int PollIntervalMs = 50;

    /// <summary>
    /// Capture la sélection de <paramref name="targetWindow"/>. Appelable depuis
    /// n'importe quel thread : le travail s'exécute sur un thread STA dédié (exigence
    /// du presse-papiers, comme <see cref="TextInjector"/>), l'appelant est bloqué le
    /// temps de la séquence (~250 ms en cas de succès, ~700 ms si rien n'est copié).
    /// </summary>
    public static SelectionCaptureResult Capture(
        IntPtr targetWindow, int maxCharacters, bool preserveClipboard, Logger log)
    {
        // §7.13.2 : garde structurelle. Dans une console, Ctrl+C n'est pas « copier ».
        if (Win32.IsConsoleWindow(targetWindow))
        {
            log.Info("§7.13.2 : fenêtre console au premier plan — capture refusée.");
            return new(SelectionCaptureStatus.ConsoleRefused,
                Message: "Retouche de sélection indisponible dans un terminal : Ctrl+C y interrompt le programme en cours.");
        }

        SelectionCaptureResult result = new(SelectionCaptureStatus.ClipboardUnavailable,
            Message: "Presse-papiers inaccessible — la sélection n'a pas pu être lue.");
        var thread = new Thread(() =>
        {
            try
            {
                result = CaptureCore(maxCharacters, preserveClipboard, log);
            }
            catch (Exception ex)
            {
                log.Error("Échec inattendu de la capture de la sélection", ex);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        thread.Join();

        // §13 : le statut et une LONGUEUR, jamais le texte sélectionné.
        log.Info($"§7.13.3 : capture de la sélection — {result.Status}" +
                 (result.Text is null ? "" : $" ({result.Text.Length} caractères)"));
        return result;
    }

    private static SelectionCaptureResult CaptureCore(int maxCharacters, bool preserveClipboard, Logger log)
    {
        uint sequenceBefore = Win32.GetClipboardSequenceNumber();

        // 1. Mémoriser le contenu textuel actuel. Le contenu non textuel n'est pas
        //    restaurable — même doctrine qu'au §8.4 : on prévient, on ne bloque pas.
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
            return new(SelectionCaptureStatus.ClipboardUnavailable,
                Message: "Presse-papiers inaccessible — la sélection n'a pas pu être lue.");

        // 2. §7.13.3 : ATTENDRE LE RELÂCHEMENT DES MODIFICATEURS avant d'envoyer la
        //    frappe. Le raccourci se déclenche sur l'appui : avec le défaut
        //    « Ctrl + Alt + ² », Alt est encore enfoncé et l'application cible
        //    recevrait Ctrl+Alt+C — au mieux rien, au pire une autre commande.
        WaitForModifierRelease();
        SendCtrlC();

        // 3. Sonder la sentinelle. Séquence inchangée ⇒ rien n'était sélectionné :
        //    le presse-papiers n'a pas bougé, on n'y touche pas non plus.
        bool changed = false;
        for (int elapsed = 0; elapsed < CopyTimeoutMs; elapsed += PollIntervalMs)
        {
            Thread.Sleep(PollIntervalMs);
            if (Win32.GetClipboardSequenceNumber() != sequenceBefore)
            {
                changed = true;
                break;
            }
        }

        if (!changed)
            return new(SelectionCaptureStatus.NothingSelected,
                Message: "Aucun texte sélectionné — sélectionnez du texte avant d'utiliser ce raccourci.");

        // 4. Lire, puis RESTAURER IMMÉDIATEMENT. La restauration ne doit pas attendre
        //    la fin de la dictée et de l'appel API : l'utilisateur se sert de son
        //    presse-papiers pendant ce temps-là.
        string copied = "";
        TryClipboard(() => copied = Clipboard.GetText());

        if (preserveClipboard)
        {
            if (hadText) TryClipboard(() => Clipboard.SetText(previousText));
            else if (!hadNonText) TryClipboard(Clipboard.Clear);
            // hadNonText : rien à faire — une image ou un fichier ne se restaure pas
            // depuis ce qu'on a su lire (§8.4). L'appelant le signale à l'utilisateur.
        }

        if (string.IsNullOrWhiteSpace(copied))
        {
            // La séquence a bougé mais il n'y a pas de texte : l'application a copié
            // autre chose (un fichier dans l'Explorateur, une image). Rien à retoucher.
            log.Info("§7.13.3 : copie non textuelle — traitée comme « rien n'était sélectionné ».");
            return new(SelectionCaptureStatus.NothingSelected,
                Message: "La sélection ne contient pas de texte.");
        }

        if (copied.Length > maxCharacters)
            return new(SelectionCaptureStatus.TooLong,
                Message: $"Sélection trop longue ({copied.Length} caractères, maximum {maxCharacters}) — " +
                         "sélectionnez un passage plus court.");

        return new(SelectionCaptureStatus.Ok, Text: copied,
            Message: hadNonText && preserveClipboard
                ? "Le contenu non textuel du presse-papiers n'a pas pu être préservé."
                : null);
    }

    /// <summary>Boucle de reprise du presse-papiers (§8.3) : 5 tentatives, 20 ms.
    /// La MÊME que celle de TextInjector — une seconde doctrine divergerait.</summary>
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

    /// <summary>§8.5, §7.13.3 : attendre jusqu'à 400 ms que Maj, Alt et Win soient
    /// relâchés (Ctrl est exclu : la séquence l'enfonce elle-même). Plus long que les
    /// 200 ms de l'injection — ici la touche vient littéralement d'être pressée.</summary>
    private static void WaitForModifierRelease()
    {
        for (int elapsed = 0; elapsed < 400; elapsed += 10)
        {
            if (!Win32.IsKeyDown(Win32.VK_SHIFT) &&
                !Win32.IsKeyDown(Win32.VK_MENU) &&
                !Win32.IsKeyDown(Win32.VK_LWIN) &&
                !Win32.IsKeyDown(Win32.VK_RWIN))
                return;
            Thread.Sleep(10);
        }
    }

    /// <summary>Ordre strict : Ctrl↓, C↓, C↑, Ctrl↑ (§8.5).</summary>
    private static void SendCtrlC()
    {
        var inputs = new[]
        {
            Win32.KeyDown((ushort)Win32.VK_CONTROL),
            Win32.KeyDown((ushort)Win32.VK_C),
            Win32.KeyUp((ushort)Win32.VK_C),
            Win32.KeyUp((ushort)Win32.VK_CONTROL),
        };
        Win32.SendInput((uint)inputs.Length, inputs, System.Runtime.InteropServices.Marshal.SizeOf<Win32.INPUT>());
    }
}
