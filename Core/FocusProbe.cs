// Core/FocusProbe.cs — « la fenêtre cible a-t-elle un champ de saisie focalisé ? » (§7.9.2).
using System.Diagnostics;
using System.Windows.Automation;
using VoxLocal.Services;

namespace VoxLocal.Core;

/// <summary>
/// Sonde UI Automation utilisée pour décider si le texte doit être injecté (§8)
/// ou remis dans une bulle de note (§7.9).
///
/// RÈGLE DE CONCEPTION, NON NÉGOCIABLE (§7.9.2) : en cas de doute, la sonde répond
/// « il y a un champ ». Un faux négatif casse la fonction principale (dictée
/// transcrite mais non insérée) ; un faux positif ne fait que reproduire le
/// comportement v1.2 (Ctrl+V sans effet). Timeout, exception, élément indisponible
/// ou inconnu ⇒ TRUE.
///
/// GetGUIThreadInfo/hwndCaret a été écarté : WPF, Chromium et Electron ne créent
/// pas de caret Win32 — la sonde répondrait « pas de champ » sur Chrome et VS Code,
/// c'est-à-dire sur les cibles les plus fréquentes.
/// </summary>
public static class FocusProbe
{
    /// <summary>§7.9.2 : un appel UIA peut bloquer plusieurs secondes sur une
    /// application qui ne répond pas. Au-delà, on renonce et on injecte.</summary>
    private const int TimeoutMs = 400;

    /// <summary>
    /// Lancée au DÉMARRAGE de la session (même sémantique que la fenêtre cible,
    /// §8.6 : l'état au moment du déclenchement fait foi). Ne bloque jamais
    /// l'appelant : le travail UIA part sur un thread du pool (client UIA en MTA),
    /// jamais sur le thread UI. Le résultat est consommé en fin de session, soit
    /// au minimum ~1 s plus tard.
    /// </summary>
    public static Task<bool> HasTextInputAsync(IntPtr foregroundWindow, Logger log)
    {
        if (foregroundWindow == IntPtr.Zero)
            return Task.FromResult(false);   // pas de cible du tout : rien à sonder

        return Task.Run(async () =>
        {
            var probe = Task.Run(() => Probe(log));
            if (await Task.WhenAny(probe, Task.Delay(TimeoutMs)).ConfigureAwait(false) != probe)
            {
                log.Warn($"§7.9.2 : sonde du champ de saisie au-delà de {TimeoutMs} ms — " +
                         "injection maintenue (biais sûr).");
                return true;
            }
            return probe.Result;
        });
    }

    private static bool Probe(Logger log)
    {
        try
        {
            var focused = AutomationElement.FocusedElement;
            if (focused is null)
            {
                log.Info("§7.9.2 : aucun élément focalisé rapporté par UIA — injection maintenue.");
                return true;
            }

            var controlType = focused.Current.ControlType;
            bool hasInput = IsTextEntry(focused, controlType, out string reason);

            // §7.9.2 : sans le processus ni la règle appliquée, une application qui
            // se déclare mal est indiagnosticable. Jamais le NOM de l'élément (il peut
            // porter du contenu utilisateur), jamais de texte transcrit (§10.3).
            string process = "?";
            try { process = Process.GetProcessById(focused.Current.ProcessId).ProcessName; }
            catch { /* processus déjà parti */ }

            log.Info($"§7.9.2 : {process} / {controlType.ProgrammaticName} — {reason} → " +
                     (hasInput ? "champ de saisie" : "aucun champ de saisie (bulle de note)"));
            return hasInput;
        }
        catch (Exception ex)
        {
            log.Warn($"§7.9.2 : sonde impossible ({ex.GetType().Name}) — injection maintenue (biais sûr).");
            return true;
        }
    }

    /// <summary>
    /// §7.9.2 — table de décision, corrigée sur mesures réelles le 25/07/2026.
    /// <c>ValuePattern</c> est le signal DÉCISIF, dans les deux sens : c'est lui qui
    /// distingue le document éditable du Bloc-notes (IsReadOnly faux) du corps de page
    /// d'un navigateur (IsReadOnly vrai) — la spec affirmait à tort qu'aucune propriété
    /// UIA ne le faisait.
    ///
    /// <c>TextPattern</c> n'est plus un fourre-tout : Chromium/Electron l'exposent sur
    /// à peu près tout, y compris des <c>Group</c>, ce qui rendait la sonde toujours
    /// positive et la bulle inatteignable. Il n'est consulté que sur un Document ou un
    /// Text, où il signifie réellement « zone de texte » (Word, Windows Terminal).
    /// </summary>
    private static bool IsTextEntry(AutomationElement element, ControlType controlType, out string reason)
    {
        // 1. ValuePattern présent → il tranche, et il prime sur le ControlType.
        //    Couvre les zones de saisie et les listes déroulantes éditables.
        if (element.TryGetCurrentPattern(ValuePattern.Pattern, out var value) && value is ValuePattern pattern)
        {
            bool readOnly = pattern.Current.IsReadOnly;
            reason = readOnly ? "ValuePattern en lecture seule" : "ValuePattern éditable";
            return !readOnly;
        }

        // 2. Aucun ValuePattern : seuls les types de contrôle textuels sont éligibles.
        if (controlType == ControlType.Edit)
        {
            reason = "Edit sans ValuePattern";
            return true;
        }

        if ((controlType == ControlType.Document || controlType == ControlType.Text) &&
            element.TryGetCurrentPattern(TextPattern.Pattern, out _))
        {
            reason = "Document/Text avec TextPattern";
            return true;
        }

        reason = "type de contrôle non textuel";
        return false;
    }
}
