// UI/Glass/WheelNotch.cs — accumulation des crans de molette (§7.16.4)
namespace VoxLocal.UI.Glass;

/// <summary>
/// Traduit un flot de <c>WM_MOUSEWHEEL</c> en crans entiers. Fonction PURE, donc testable
/// — même raison qu'ailleurs dans le dépôt : ce qui décide d'un changement de réglage
/// facturé ne doit pas vivre au milieu d'un gestionnaire d'événement.
///
/// Pourquoi ce n'est pas <c>if (e.Delta > 0) cran++</c>. Une souris à crans envoie
/// exactement ±120 par encoche, mais un pavé tactile de précision Windows envoie une
/// RAFALE de deltas partiels (8 à 40), plus une traîne d'inertie après le lever du doigt.
/// Le test naïf ferait traverser les cinq crans d'un seul geste : l'utilisateur croirait
/// avoir monté d'un cran et se retrouverait au maximum sans le voir. La facture, elle, le
/// verrait. Le seul précédent du dépôt (<c>SettingsWindow.OnInnerScroll</c>) ne lit que le
/// signe, parce qu'il relaie un défilement — pas parce que c'est suffisant ici.
/// </summary>
public static class WheelNotch
{
    /// <summary><c>Mouse.MouseWheelDeltaForOneLine</c> — une encoche de souris standard.</summary>
    public const int Delta = 120;

    /// <summary>
    /// Ajoute <paramref name="delta"/> au reste du geste et rend les crans franchis.
    /// </summary>
    /// <param name="residu">Reste du geste précédent, à réinjecter tel quel.</param>
    /// <param name="delta">La valeur brute de l'événement.</param>
    /// <param name="reprise">
    /// Vrai quand un NOUVEAU geste commence (l'appelant le décide sur l'horodatage de
    /// l'événement, pour que cette fonction reste pure). Le reste est alors jeté : sans
    /// cela, 119 accumulés il y a cinq minutes plus une pichenette feraient un cran.
    /// </param>
    /// <returns>Les crans à appliquer (signés) et le nouveau reste.</returns>
    public static (int Notches, int Remainder) Accumulate(int remainder, int delta, bool resume)
    {
        // Somme en long : une traîne d'inertie ne doit pas pouvoir déborder et repartir
        // dans l'autre sens.
        long total = (resume ? 0 : remainder) + (long)delta;
        // La troncature vers zéro de C# fait exactement ce qu'il faut des négatifs :
        // -121 / 120 = -1, reste -1. Un changement de sens s'auto-annule donc — 119 suivi
        // de -119 rend zéro cran et zéro reste, au lieu d'un cran vers le bas.
        long notches = total / Delta;
        return ((int)notches, (int)(total - notches * Delta));
    }
}
