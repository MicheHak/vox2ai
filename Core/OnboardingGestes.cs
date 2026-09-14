// Core/OnboardingGestes.cs — l'écran ⑥ du parcours de premier lancement (§17.4, ⑥) :
// les gestes essentiels.
//
// DEUX raccourcis, pas quatre : Dicter et Retoucher. La dictée continue (§7.19) et la
// palette de favoris (§7.17) sont NOMMÉES en une ligne, avec l'endroit où les activer —
// quatre gestes à retenir le jour de l'installation, personne ne les retient
// (`PLAN-31` §2.9 point 38).
//
// Le troisième saut conditionnel du §17.3 vit ici, dans son contenu : si « Plus tard » a
// été choisi à l'écran ⑤, « Retoucher » DISPARAÎT de la liste rendue. Retiré, jamais
// grisé : un contrôle grisé que personne ne sait expliquer coûte plus cher qu'un geste
// qu'on découvrira le jour où il servira. La liste elle-même vient de
// <see cref="OnboardingFlow.Gestes"/> : une seule fonction décide de ce retrait.
//
// Les capuchons de touche viennent de `HotkeySettings.Display` (§6.1) et JAMAIS d'un
// « Ctrl + ² » écrit ici : sur une disposition non française, le raccourci de dictée est
// « Ctrl + ` » (§6.1) et un capuchon codé en dur dirait faux à l'écran qui, justement,
// enseigne le geste.
//
// Tout ce fichier est PUR — pas de fenêtre, pas de réglages mutés, pas d'horloge
// (doctrine `BuildInvocation`, Annexe D 92-93).

namespace VoxLocal.Core;

/// <summary>
/// Une ligne de l'écran ⑥ (§17.4, ⑥) : un geste, ses capuchons de touche et les clés de
/// catalogue (§18.1) de son nom et de sa description — jamais du texte, que la culture
/// courante pourrait figer avant que l'écran ① ne la change (§18.3).
/// </summary>
/// <param name="Geste">Le geste enseigné.</param>
/// <param name="Capuchons">Les touches, découpées par <see cref="OnboardingHotkey.Capuchons"/>
/// à partir du libellé réel du raccourci (§6.1) — vide si le libellé l'est.</param>
/// <param name="CleDuNom">La clé du nom (« Dicter », « Retoucher »).</param>
/// <param name="CleDeLaDescription">La clé de la ligne de description.</param>
public readonly record struct LigneDeGeste(
    OnboardingGesture Geste,
    IReadOnlyList<string> Capuchons,
    string CleDuNom,
    string CleDeLaDescription);

/// <summary>
/// L'écran ⑥ « Gestes » (§17.4, ⑥) : des fonctions PURES, sans fenêtre.
/// </summary>
public static class OnboardingGestes
{
    /// <summary>
    /// La clé (§18.1) de la ligne unique qui NOMME la dictée continue (§7.19) et la palette
    /// de favoris (§7.17). Une ligne, pas deux écrans de plus : elles ne sont pas des
    /// gestes à retenir aujourd'hui.
    ///
    /// <para>Fonction PURE depuis la révision du 14/09/2026 (§17.10 point 16, constat A04).
    /// La phrase unique disait que les deux « s'activent dans les Paramètres » — or la
    /// palette de favoris est ACTIVE par défaut (`favorites.paletteEnabled`, §7.17.1) et
    /// son hook est déjà posé au moment où l'écran ⑥ s'affiche. Un texte ne décrit que ce
    /// qui est.</para>
    /// </summary>
    /// <param name="dicteeContinueActive"><c>transcription.continuousEnabled</c> (§7.19.2).</param>
    /// <param name="paletteActive"><c>favorites.paletteEnabled</c> (§7.17.1) — VRAI par défaut.</param>
    public static string CleDeLaMention(bool dicteeContinueActive, bool paletteActive)
        => (dicteeContinueActive, paletteActive) switch
        {
            (true, true) => "Parcours_Gestes_Mention_ToutActif",
            (true, false) => "Parcours_Gestes_Mention_Continue",
            (false, true) => "Parcours_Gestes_Mention_Palette",
            _ => "Parcours_Gestes_Mention_AActiver",
        };

    /// <summary>
    /// La clé (§18.1) de la ligne de sous-titre de l'écran ⑥. Fonction PURE : « Deux
    /// raccourcis à retenir » au-dessus d'UNE seule ligne est le constat A04 — le texte
    /// venait de la maquette, où les deux gestes étaient toujours là.
    /// </summary>
    public static string CleDuSousTitre(int nombreDeLignes)
        => nombreDeLignes <= 1 ? "Parcours_Gestes_SousTitre_Un" : "Parcours_Gestes_SousTitre";

    /// <summary>
    /// Les lignes de l'écran ⑥ (§17.4, ⑥). Fonction PURE : elle ne lit ni les réglages ni
    /// la culture — les libellés de raccourci lui sont DONNÉS, et le retrait de
    /// « Retoucher » est délégué à <see cref="OnboardingFlow.Gestes"/>, qui porte déjà le
    /// troisième saut du §17.3.
    /// </summary>
    /// <param name="etat">L'état de la machine — seul <c>IaConfiguree</c> compte ici.</param>
    /// <param name="libelleDicter">Le libellé du raccourci de dictée (<c>hotkey.display</c>).</param>
    /// <param name="libelleRetoucher">Celui de la retouche de sélection (§7.13).</param>
    public static IReadOnlyList<LigneDeGeste> Lignes(
        OnboardingState etat, string? libelleDicter, string? libelleRetoucher)
    {
        var lignes = new List<LigneDeGeste>(2);

        foreach (var geste in OnboardingFlow.Gestes(etat))
        {
            lignes.Add(geste switch
            {
                OnboardingGesture.Retoucher => new LigneDeGeste(
                    OnboardingGesture.Retoucher,
                    OnboardingHotkey.Capuchons(libelleRetoucher),
                    "Parcours_Gestes_Retoucher_Nom",
                    "Parcours_Gestes_Retoucher_Description"),

                _ => new LigneDeGeste(
                    OnboardingGesture.Dicter,
                    OnboardingHotkey.Capuchons(libelleDicter),
                    "Parcours_Gestes_Dicter_Nom",
                    "Parcours_Gestes_Dicter_Description"),
            });
        }

        return lignes;
    }
}
