// Tests/ClipboardImageSizingTests.cs — dimensionnement de la pièce jointe image
// (§7.13.9, plan 28, §3 étape 4).
//
// Pourquoi ces tests existent : cette fonction fixe à elle seule le poids de ce
// qui part sur le réseau et la mémoire que l'application alloue pour une pièce
// jointe FACULTATIVE. Ses pannes sont muettes des deux côtés — un grand côté
// laissé à 4 000 px n'échoue nulle part, il rend juste chaque question plus
// lente et plus lourde ; une image de 100 mégapixels acceptée ne se voit qu'au
// moment où le poste se met à ramer.
//
// Aucun de ces tests ne touche le presse-papiers ni ne décode un bitmap : la
// règle est PURE, elle ne reçoit que des entiers.
using VoxLocal.Core;
using Xunit;

namespace VoxLocal.Tests;

public class ClipboardImageSizingTests
{
    [Fact]
    public void Une_image_carree_est_ramenee_a_la_cible_sur_les_deux_cotes()
    {
        var cible = ClipboardImageSizingRule.Compute(3000, 3000);

        Assert.Equal(ClipboardImageSizing.Reduite, cible.Verdict);
        Assert.Equal(ClipboardImageSizingRule.LongSideMax, cible.Width);
        Assert.Equal(ClipboardImageSizingRule.LongSideMax, cible.Height);
        Assert.True(cible.IsUsable);
    }

    [Fact]
    public void Une_panoramique_garde_ses_proportions_et_le_grand_cote_seul_touche_la_cible()
    {
        // 4 000 × 1 000 : le facteur vaut 0,392 tout rond, le petit côté suit.
        var cible = ClipboardImageSizingRule.Compute(4000, 1000);

        Assert.Equal(ClipboardImageSizing.Reduite, cible.Verdict);
        Assert.Equal(1568, cible.Width);
        Assert.Equal(392, cible.Height);
    }

    [Fact]
    public void Le_portrait_est_traite_symetriquement()
    {
        // Le grand côté est la HAUTEUR : c'est elle qui doit toucher la cible.
        // Une règle qui ne regarderait que la largeur rendrait ici 1568 × 6272.
        var cible = ClipboardImageSizingRule.Compute(1000, 4000);

        Assert.Equal(ClipboardImageSizing.Reduite, cible.Verdict);
        Assert.Equal(392, cible.Width);
        Assert.Equal(1568, cible.Height);
    }

    [Fact]
    public void Une_image_deja_plus_petite_que_la_cible_n_est_jamais_agrandie()
    {
        // Agrandir alourdirait la requête sans ajouter un pixel d'information.
        var cible = ClipboardImageSizingRule.Compute(800, 600);

        Assert.Equal(ClipboardImageSizing.Inchangee, cible.Verdict);
        Assert.Equal(800, cible.Width);
        Assert.Equal(600, cible.Height);
    }

    [Fact]
    public void Une_image_pile_a_la_cible_passe_telle_quelle()
    {
        // Borne INCLUSIVE : « grand côté ≤ 1568 » — à 1568 pile, rien à faire.
        var cible = ClipboardImageSizingRule.Compute(1568, 1000);

        Assert.Equal(ClipboardImageSizing.Inchangee, cible.Verdict);
        Assert.Equal(1568, cible.Width);
        Assert.Equal(1000, cible.Height);
    }

    [Fact]
    public void Le_grand_cote_ne_depasse_jamais_la_cible_d_un_pixel()
    {
        // 3 001 × 3 000 : un facteur calculé puis arrondi sur les DEUX côtés
        // peut rendre 1569. Le grand côté est posé, pas calculé.
        var cible = ClipboardImageSizingRule.Compute(3001, 3000);

        Assert.Equal(1568, cible.Width);
        Assert.True(cible.Height <= 1568);
    }

    [Fact]
    public void Une_image_demesuree_est_refusee_sans_dimensions()
    {
        // 9 000 × 5 000 = 45 Mpx : au-delà de la borne d'ENTRÉE, on renonce avant
        // tout décodage (≈ 180 Mo en BGRA).
        var cible = ClipboardImageSizingRule.Compute(9000, 5000);

        Assert.Equal(ClipboardImageSizing.Demesuree, cible.Verdict);
        Assert.Equal(0, cible.Width);
        Assert.Equal(0, cible.Height);
        Assert.False(cible.IsUsable);
    }

    [Fact]
    public void La_borne_d_entree_est_atteignable_mais_pas_franchissable()
    {
        // Exactement 40 Mpx : accepté. Un pixel de plus : refusé.
        Assert.Equal(
            ClipboardImageSizing.Reduite,
            ClipboardImageSizingRule.Compute(8000, 5000).Verdict);
        Assert.Equal(
            ClipboardImageSizing.Demesuree,
            ClipboardImageSizingRule.Compute(8000, 5001).Verdict);
    }

    [Fact]
    public void Une_image_dont_le_produit_deborde_un_entier_est_refusee()
    {
        // 60 000 × 60 000 = 3,6 milliards : calculé en `int`, le produit devient
        // NÉGATIF, donc « sous la borne », donc accepté — et l'allocation suit.
        var cible = ClipboardImageSizingRule.Compute(60000, 60000);

        Assert.Equal(ClipboardImageSizing.Demesuree, cible.Verdict);
    }

    [Fact]
    public void Des_dimensions_nulles_ou_negatives_sont_invalides()
    {
        Assert.Equal(
            ClipboardImageSizing.Invalide,
            ClipboardImageSizingRule.Compute(0, 100).Verdict);
        Assert.Equal(
            ClipboardImageSizing.Invalide,
            ClipboardImageSizingRule.Compute(100, 0).Verdict);
        Assert.Equal(
            ClipboardImageSizing.Invalide,
            ClipboardImageSizingRule.Compute(-5, 10).Verdict);
        Assert.False(ClipboardImageSizingRule.Compute(0, 0).IsUsable);
    }

    [Fact]
    public void Une_image_tres_allongee_garde_au_moins_un_pixel_de_petit_cote()
    {
        // 20 000 × 5 : le petit côté vaut 0,392 px après mise à l'échelle. Arrondi
        // à zéro, il ne serait plus encodable — la pièce jointe disparaîtrait sans
        // un mot au moment de l'encodage, loin d'ici.
        var cible = ClipboardImageSizingRule.Compute(20000, 5);

        Assert.Equal(ClipboardImageSizing.Reduite, cible.Verdict);
        Assert.Equal(1568, cible.Width);
        Assert.Equal(1, cible.Height);
    }
}
