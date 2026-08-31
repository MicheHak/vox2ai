// Core/ClipboardImage.cs — §7.13.9 (plan 28, §3 étape 4) : la pièce jointe image
// du presse-papiers, côté pixels.
//
// Ce fichier ne porte pour l'instant que le CALCUL — une fonction pure, sans
// bitmap, sans WPF, sans presse-papiers : uniquement des entiers en entrée et en
// sortie. C'est délibéré. Le dimensionnement décide à lui seul de ce qui part sur
// le réseau (poids du corps de requête) et de ce que l'application alloue en
// mémoire ; l'isoler de la lecture STA le rend testable sans machine graphique
// (doctrine `BuildInvocation`, Annexe D 92-93).
namespace VoxLocal.Core;

/// <summary>
/// Verdict du dimensionnement d'une image du presse-papiers (§7.13.9).
/// </summary>
internal enum ClipboardImageSizing
{
    /// <summary>L'image tient déjà sous la cible : elle est envoyée telle quelle.
    /// On ne rééchantillonne pas pour rien, et surtout on n'AGRANDIT jamais —
    /// agrandir alourdirait la requête sans ajouter un seul détail.</summary>
    Inchangee,

    /// <summary>Le grand côté dépasse la cible : les dimensions rendues sont
    /// celles du rééchantillonnage à faire.</summary>
    Reduite,

    /// <summary>Dimensions absurdes (nulles ou négatives) : rien à joindre. Une
    /// image du presse-papiers peut arriver vide ; c'est « illisible » au sens de
    /// l'étape 6 du flux, pas une exception.</summary>
    Invalide,

    /// <summary>Au-delà de la borne d'entrée : l'image est REFUSÉE sans être
    /// décodée. Le bornage porte sur l'entrée, pas sur la sortie — c'est le
    /// décodage lui-même qui coûterait (quatre octets par pixel en mémoire), donc
    /// il faut renoncer AVANT, sur les seules dimensions annoncées.</summary>
    Demesuree,
}

/// <summary>
/// Ce que rend <see cref="ClipboardImageSizingRule.Compute"/> : le verdict et,
/// quand il est favorable, les dimensions à produire.
/// </summary>
/// <param name="Verdict">Le verdict du bornage.</param>
/// <param name="Width">Largeur cible en pixels ; <c>0</c> si l'image est refusée.</param>
/// <param name="Height">Hauteur cible en pixels ; <c>0</c> si l'image est refusée.</param>
internal readonly record struct ClipboardImageTarget(
    ClipboardImageSizing Verdict,
    int Width,
    int Height)
{
    /// <summary>Y a-t-il quelque chose à joindre ?</summary>
    internal bool IsUsable =>
        Verdict is ClipboardImageSizing.Inchangee or ClipboardImageSizing.Reduite;
}

/// <summary>
/// La règle de dimensionnement de la pièce jointe image (§7.13.9), isolée de WPF
/// pour être testable : elle ne reçoit que les dimensions annoncées par le
/// presse-papiers et ne rend que des entiers.
/// </summary>
internal static class ClipboardImageSizingRule
{
    /// <summary>
    /// Cible du §7.13.9 : <b>grand côté ≤ 1568 px</b>. Au-delà, un modèle de
    /// vision rééchantillonne de toute façon — envoyer plus large ne fait que
    /// grossir le corps de la requête et allonger l'attente, sans rien apprendre
    /// au modèle.
    /// </summary>
    internal const int LongSideMax = 1568;

    /// <summary>
    /// Borne d'ENTRÉE : 40 mégapixels. Ce n'est pas la même limite que
    /// <see cref="LongSideMax"/> — celle-ci protège le réseau, celle-là protège la
    /// mémoire du poste. Une image de 40 Mpx pèse déjà ~160 Mo une fois décodée en
    /// BGRA ; au-delà, on renonce plutôt que de faire vaciller l'application pour
    /// une pièce jointe facultative.
    /// </summary>
    internal const long InputPixelMax = 40L * 1_000_000L;

    /// <summary>
    /// Calcule les dimensions cibles. Fonction PURE : aucun accès au
    /// presse-papiers, aucun décodage, aucun journal.
    /// </summary>
    /// <param name="width">Largeur annoncée par le presse-papiers, en pixels.</param>
    /// <param name="height">Hauteur annoncée, en pixels.</param>
    /// <param name="longSideMax">Cible du grand côté (paramétrable pour les tests).</param>
    /// <param name="inputPixelMax">Borne d'entrée, en pixels.</param>
    internal static ClipboardImageTarget Compute(
        int width,
        int height,
        int longSideMax = LongSideMax,
        long inputPixelMax = InputPixelMax)
    {
        if (width <= 0 || height <= 0)
            return new ClipboardImageTarget(ClipboardImageSizing.Invalide, 0, 0);

        // Produit en `long` : 60 000 × 60 000 déborde un `int`, et un débordement
        // rendrait un nombre de pixels NÉGATIF — donc « sous la borne », donc une
        // image démesurée acceptée. La panne serait muette jusqu'à l'allocation.
        if ((long)width * height > inputPixelMax)
            return new ClipboardImageTarget(ClipboardImageSizing.Demesuree, 0, 0);

        var grandCote = Math.Max(width, height);
        if (grandCote <= longSideMax)
            return new ClipboardImageTarget(ClipboardImageSizing.Inchangee, width, height);

        // Le grand côté est posé EXACTEMENT à la cible, il n'est pas calculé :
        // multiplier puis arrondir le rendrait parfois à 1567 ou 1569 selon les
        // aléas du flottant, et l'invariant « jamais plus de 1568 » ne serait plus
        // vrai par construction. Seul le petit côté est mis à l'échelle.
        var facteur = (double)longSideMax / grandCote;
        if (width >= height)
        {
            var h = Echelle(height, facteur);
            return new ClipboardImageTarget(ClipboardImageSizing.Reduite, longSideMax, h);
        }

        var l = Echelle(width, facteur);
        return new ClipboardImageTarget(ClipboardImageSizing.Reduite, l, longSideMax);
    }

    /// <summary>
    /// Met un côté à l'échelle, avec un plancher à 1 pixel : une image très
    /// allongée (20 000 × 5) donnerait un côté nul par arrondi, et une image de
    /// hauteur nulle n'est pas encodable.
    /// </summary>
    private static int Echelle(int cote, double facteur) =>
        Math.Max(1, (int)Math.Round(cote * facteur, MidpointRounding.AwayFromZero));
}
