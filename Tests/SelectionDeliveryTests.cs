// §7.13.4 — la cascade « Choix de la remise », désormais fonction pure `SelectionDelivery.Decide`
// (audit du 29/07/2026, O2/T1, Annexe D 148).
//
// Pourquoi ces tests existent : c'est la SEULE décision d'écrasement de texte du dépôt, et
// son ordre a déjà cédé une fois (Annexe D 109 : une rédaction qui « remplace la sélection »
// écrase l'original, perdu — ni historique ni presse-papiers ne le récupèrent). Jusqu'ici
// elle vivait enfouie dans `App.DeliverSelectionRewrite`, couplée à `GetForegroundWindow()`
// et à l'injecteur : aucun test ne pouvait s'y accrocher. Les cas ci-dessous figent les
// TROIS régressions du lot 21 — l'ordre des gardes EST le comportement.
//
// Aucun de ces tests n'atteint le réseau, le micro, ni une fenêtre réelle.
using VoxLocal.Core;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class SelectionDeliveryTests
{
    // Régression 1 (lot 21, Annexe D 109) : une RÉDACTION ne remplace jamais la sélection —
    // même dans un champ parfaitement éditable ET encore au premier plan (les deux autres
    // gardes fausses). Sans la règle 0 testée EN PREMIER, « Réponds à ce message » dans un
    // éditeur de courriel écraserait le message cité que l'utilisateur venait de sélectionner.
    [Fact]
    public void UneRedactionPartToujoursEnBulle_MemeCibleEditableEtAuPremierPlan()
    {
        Assert.Equal(
            SelectionDeliveryMode.Bubble,
            SelectionDelivery.Decide(AiOutputKind.Draft, hasInput: true, stillForeground: true));
    }

    // Régression 2 : une cible en LECTURE SEULE (une page web) reçoit le résultat en bulle.
    [Fact]
    public void UneRetoucheVersUneCibleNonEditablePartEnBulle()
    {
        Assert.Equal(
            SelectionDeliveryMode.Bubble,
            SelectionDelivery.Decide(AiOutputKind.Rewrite, hasInput: false, stillForeground: true));
    }

    // Régression 3 (§7.13.6) : la cible a perdu le premier plan — coller la réactiverait et
    // écraserait ce qui est MAINTENANT sélectionné, ailleurs. Donc bulle.
    [Fact]
    public void UneRetoucheVersUneCiblePerduePartEnBulle()
    {
        Assert.Equal(
            SelectionDeliveryMode.Bubble,
            SelectionDelivery.Decide(AiOutputKind.Rewrite, hasInput: true, stillForeground: false));
    }

    // Le SEUL cas d'injection : une retouche, vers un champ éditable, encore au premier plan.
    [Fact]
    public void UneRetoucheVersUnChampEditableEncoreAuPremierPlanEstInjectee()
    {
        Assert.Equal(
            SelectionDeliveryMode.Inject,
            SelectionDelivery.Decide(AiOutputKind.Rewrite, hasInput: true, stillForeground: true));
    }

    // La règle 0 (rédaction) prime sur TOUT — quelles que soient les deux autres entrées,
    // une rédaction ne s'injecte jamais. Fige l'ORDRE : déplacer la garde `Draft` après la
    // décision d'injection rendrait l'une de ces lignes rouge.
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void UneRedactionNeSInjecteJamais(bool hasInput, bool stillForeground)
    {
        Assert.Equal(
            SelectionDeliveryMode.Bubble,
            SelectionDelivery.Decide(AiOutputKind.Draft, hasInput, stillForeground));
    }
}
