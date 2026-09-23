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
    /// §7.9.2 — extrait les QUATRE signaux mesurés de l'élément UIA puis délègue à la
    /// surcharge pure ci-dessous. L'extraction (couplée à UI Automation) reste ici ;
    /// la décision, elle, devient testable sans Chrome ni fenêtre réelle
    /// (audit du 29/07/2026, O2/T1, Annexe D 148).
    /// </summary>
    private static bool IsTextEntry(AutomationElement element, ControlType controlType, out string reason)
    {
        bool hasValue = element.TryGetCurrentPattern(ValuePattern.Pattern, out var value)
                        && value is ValuePattern;
        bool isReadOnly = hasValue && ((ValuePattern)value).Current.IsReadOnly;
        bool hasText = element.TryGetCurrentPattern(TextPattern.Pattern, out _);

        return IsTextEntry(hasValue, isReadOnly, controlType, hasText, out reason);
    }

    /// <summary>
    /// §7.9.2 — la table de décision proprement dite, sur les quatre signaux mesurés,
    /// corrigée sur mesures réelles le 25/07/2026. Fonction PURE (aucun appel UIA) :
    /// c'est ici que se joue la régression documentée (« la bulle n'apparaissait jamais »),
    /// un <c>ValuePattern</c> en lecture seule qui doit rendre FALSE.
    ///
    /// <c>hasValue</c> (<c>ValuePattern</c> présent) est le signal DÉCISIF, dans les deux
    /// sens : c'est lui qui distingue le document éditable du Bloc-notes (<c>isReadOnly</c>
    /// faux) du corps de page d'un navigateur (<c>isReadOnly</c> vrai) — la spec affirmait
    /// à tort qu'aucune propriété UIA ne le faisait.
    ///
    /// <c>hasText</c> (<c>TextPattern</c>) n'est plus un fourre-tout : Chromium/Electron
    /// l'exposent sur à peu près tout, y compris des <c>Group</c>, ce qui rendait la sonde
    /// toujours positive et la bulle inatteignable. Il n'est consulté que sur un Document
    /// ou un Text, où il signifie réellement « zone de texte » (Word, Windows Terminal).
    /// </summary>
    internal static bool IsTextEntry(bool hasValue, bool isReadOnly, ControlType type, bool hasText, out string reason)
    {
        // 1. ValuePattern présent → il tranche, et il prime sur le ControlType.
        //    Couvre les zones de saisie et les listes déroulantes éditables.
        if (hasValue)
        {
            reason = isReadOnly ? "ValuePattern en lecture seule" : "ValuePattern éditable";
            return !isReadOnly;
        }

        // 2. Aucun ValuePattern : seuls les types de contrôle textuels sont éligibles.
        if (type == ControlType.Edit)
        {
            reason = "Edit sans ValuePattern";
            return true;
        }

        if ((type == ControlType.Document || type == ControlType.Text) && hasText)
        {
            reason = "Document/Text avec TextPattern";
            return true;
        }

        reason = "type de contrôle non textuel";
        return false;
    }
}
