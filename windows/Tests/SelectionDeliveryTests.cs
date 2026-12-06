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
using VoxLocal.Resources;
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

    // ─────────────────────────────────────────────────────────────────────────────────
    // §7.13.9, lot R — le BANDEAU de la remise. Deux endroits le composaient chacun de leur
    // côté (le défaut de `App.HandOffSelectionRewrite` et le littéral du chemin question) :
    // le cas « image non envoyée » ajouté à l'un se serait oublié dans l'autre — c'est
    // exactement l'Annexe D 110, où le bandeau permanent du §7.12.1 n'avait été posé sur
    // AUCUN des deux chemins du §7.13.

    // Le cas neuf : une réponse rendue alors que l'image N'EST PAS partie (capacité
    // `SupportsImages` fausse, ou repli sans image après un 400, §7.13.9) le DIT.
    [Fact]
    public void UneReponseSansSonImageLeDitDansLeBandeau()
    {
        Assert.Equal(
            Loc.T("Note_Banner_AnswerImageNotSent"),
            SelectionDelivery.Banner(AiOutputKind.Draft, question: true, imageOmitted: true));
    }

    // Non-régression : une question dont l'image est bien partie — ou qui n'en portait
    // aucune — garde le bandeau du §7.13.7, à la lettre. Un bandeau « image non envoyée »
    // affiché par défaut serait l'Annexe D 103 à l'envers : affirmer une dégradation qui
    // n'a pas eu lieu.
    [Fact]
    public void UneReponseAvecSonImageGardeLeBandeauDuChapitre7137()
    {
        Assert.Equal(
            Loc.T("Note_Banner_Answer"),
            SelectionDelivery.Banner(AiOutputKind.Draft, question: true, imageOmitted: false));
    }

    // Non-régression des deux libellés du lot 21 : hors chemin question, la NATURE décide,
    // et elle seule. Leur français d'avant est figé par `AppAndBubbleLocalisationTests`
    // (§18.5, Annexe D 205) ; ici, c'est le CHOIX du libellé qui est gardé.
    [Theory]
    [InlineData(AiOutputKind.Draft, "Note_Banner_Drafted")]
    [InlineData(AiOutputKind.Rewrite, "Note_Bandeau_Retouche")]
    public void HorsQuestionLaNatureDecideDuBandeau(AiOutputKind kind, string expectedKey)
    {
        Assert.Equal(Loc.T(expectedKey), SelectionDelivery.Banner(kind, question: false, imageOmitted: false));
    }

    // Décision GELÉE du §7.13.9 : aucune image n'est jamais jointe à une retouche de
    // sélection, à la dictée `Ctrl+²` ni à la correction automatique. Le drapeau y est donc
    // sans objet — la fonction l'IGNORE plutôt que d'annoncer une dégradation impossible.
    // Sans cette garde, un futur appelant passant `imageOmitted: true` par mégarde ferait
    // dire à une retouche qu'elle a perdu une image qu'elle n'a jamais eue.
    [Theory]
    [InlineData(AiOutputKind.Draft, "Note_Banner_Drafted")]
    [InlineData(AiOutputKind.Rewrite, "Note_Bandeau_Retouche")]
    public void HorsQuestionLeDrapeauImageEstIgnore(AiOutputKind kind, string expectedKey)
    {
        Assert.Equal(Loc.T(expectedKey), SelectionDelivery.Banner(kind, question: false, imageOmitted: true));
    }

    // Le chemin QUESTION prime sur la NATURE : `AiOutputKind.Rewrite` sur une question
    // (cas qui ne se produit pas aujourd'hui — la remise force `Draft`) ne doit jamais
    // rendre « RETOUCHÉ PAR IA », il n'y a aucun original à retoucher (§7.13.7).
    [Fact]
    public void LeCheminQuestionPrimeSurLaNature()
    {
        Assert.Equal(
            Loc.T("Note_Banner_Answer"),
            SelectionDelivery.Banner(AiOutputKind.Rewrite, question: true, imageOmitted: false));
    }

    // Le champ qui PORTE le signal jusqu'au bandeau : additif, faux par défaut (§7.18.1).
    // Les fabriques `Ok` ne le lèvent jamais — seul un repli explicite le fera (lot R2).
    [Fact]
    public void LeChampImageOmittedEstAdditifEtFauxParDefaut()
    {
        Assert.False(new AiRewriteResult(AiRewriteStatus.Ok, Text: "x").ImageOmitted);
        Assert.False(AiRewriteResult.Ok("x").ImageOmitted);
        Assert.False(AiRewriteResult.Ok("x", AiOutputKind.Draft).ImageOmitted);
        Assert.True((AiRewriteResult.Ok("x") with { ImageOmitted = true }).ImageOmitted);
    }
}
