// Core/HesitationFilter.cs — retrait des hésitations (lot 16, §A3). Mode Prompt +
// réglage RemoveHesitations uniquement (câblé dans TranscriptPostProcessor).
//
// Périmètre DÉLIBÉRÉMENT restreint aux marqueurs d'hésitation isolés « euh / heu /
// hum » (et leurs allongements « euhh », « heuu »…), bordés par des limites de mot.
//
// NON fait volontairement : le retrait des « répétitions immédiates d'un même mot »
// prévu au plan. En français il abîmerait du texte CORRECT — réfléchis (« nous nous
// préparons », « vous vous lavez »), emphases (« très très bien », « oui oui »), noms
// propres (« New York New York »), nombres (« cent cent »). Le garde-fou du lot est
// explicite : « abîmer du texte correct est PIRE que laisser passer une erreur ; dans
// le doute, ne corrige pas. » Ce retrait est donc reporté (design allowlist dans le
// journal). Le retrait des « euh » isolés, lui, est sûr : la limite de mot protège
// « euhorie », « heureux », « humour », « humble ».
using System.Text.RegularExpressions;

namespace VoxLocal.Core;

public static class HesitationFilter
{
    // Marqueurs d'hésitation isolés. \b des deux côtés → « euhorie » n'est jamais amputé.
    // On absorbe l'espace de GAUCHE : « je pense euh, que » → « je pense, que » (pas de
    // « espace , » résiduel) ; « je pense euh que » → « je pense que ».
    private static readonly Regex HesitationRegex =
        new(@"\s*\b(?:euh+|heu+|hum+)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // Comptage seul (avant retrait) : politique de logs §10.3, jamais le texte.
    private static readonly Regex CountRegex =
        new(@"\b(?:euh+|heu+|hum+)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex MultiSpaceRegex =
        new(@"[ \t]{2,}", RegexOptions.Compiled);

    // Une hésitation EN TÊTE (« Euh, je pense… », pattern français très courant) laisse
    // une ponctuation orpheline en début de chaîne — jamais légitime. On la retire.
    private static readonly Regex LeadingPunctRegex =
        new(@"^[\s,;:.]+", RegexOptions.Compiled);

    /// <summary>Retire les hésitations isolées et nettoie les artefacts résiduels.</summary>
    public static string Apply(string text, out int removed)
    {
        removed = CountRegex.Matches(text).Count;
        if (removed == 0) return text;

        var cleaned = HesitationRegex.Replace(text, "");
        cleaned = MultiSpaceRegex.Replace(cleaned, " ");
        cleaned = LeadingPunctRegex.Replace(cleaned, "");   // « Euh, je pense » → « je pense »
        return cleaned.Trim();
    }
}
