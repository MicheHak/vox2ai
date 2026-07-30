// §7.13.4 — « Choix de la remise » : la SEULE décision d'écrasement de texte du dépôt.
// Extraite de `App.DeliverSelectionRewrite` (audit du 29/07/2026, O2/T1, Annexe D 148)
// vers une fonction PURE et testée — même doctrine que `AiRewriteService.TryReadOutput`
// et `ClaudeCodeAgent.BuildInvocation` (Annexe D 92-93) : ce qui décide d'un écrasement
// de texte ne doit jamais rester enfoui dans une méthode à effets, sans prise de test.
using VoxLocal.Services;

namespace VoxLocal.Core;

/// <summary>Verdict de la cascade §7.13.4 : coller le texte (écrase la sélection) ou le
/// déposer en bulle (n'efface rien).</summary>
public enum SelectionDeliveryMode
{
    /// <summary>Injection dans la cible — le texte remplace la sélection.</summary>
    Inject,

    /// <summary>Remise en bulle — la sélection reste intacte (filet du §7.13.6).</summary>
    Bubble,
}

/// <summary>
/// §7.13.4 : la cascade « Choix de la remise ». TROIS raisons de ne PAS coller, toutes
/// définitives, sont testées AVANT l'injection — leur ORDRE est le comportement (Annexe
/// D 109 : une rédaction qui « remplace la sélection » écrase l'original, perdu).
/// L'échec de l'injection elle-même reste géré par l'appelant (repli en bulle du
/// §7.13.6, hors du périmètre de <see cref="Decide"/>).
/// </summary>
public static class SelectionDelivery
{
    /// <summary>
    /// Rend <see cref="SelectionDeliveryMode.Bubble"/> si l'une des trois gardes tombe,
    /// sinon <see cref="SelectionDeliveryMode.Inject"/>. Ordre figé (§7.13.4) :
    /// <list type="number">
    ///   <item>règle 0 — le modèle a RÉDIGÉ au lieu de retoucher (lot 21) : la sélection
    ///   ne doit jamais être remplacée, même dans un champ parfaitement éditable ;</item>
    ///   <item>règle 1 — la cible est en lecture seule (<paramref name="hasInput"/> faux,
    ///   verdict de <c>FocusProbe</c>) ;</item>
    ///   <item>règle 2 — la cible n'est plus au premier plan (§7.13.6) : coller
    ///   réactiverait la cible et écraserait ce qui est MAINTENANT sélectionné, ailleurs ;</item>
    ///   <item>règle 3 — sinon, injection.</item>
    /// </list>
    /// </summary>
    public static SelectionDeliveryMode Decide(AiOutputKind kind, bool hasInput, bool stillForeground)
    {
        if (kind == AiOutputKind.Draft) return SelectionDeliveryMode.Bubble;   // règle 0
        if (!hasInput) return SelectionDeliveryMode.Bubble;                    // règle 1
        if (!stillForeground) return SelectionDeliveryMode.Bubble;            // règle 2
        return SelectionDeliveryMode.Inject;                                   // règle 3
    }
}
