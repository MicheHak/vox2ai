// Services/VocabularyService.cs — vocabulaire personnel (§9.6, ajout v1.2).
// Remplacements déterministes sur le texte FINAL uniquement, mots entiers,
// insensibles à la casse, majuscule initiale préservée. C'est la réponse
// pragmatique à la limite de code-switching du modèle (§3.1) tant que les
// hotwords sherpa-onnx ne sont pas fiables sur Parakeet v3.
using System.Text.RegularExpressions;
using VoxLocal.Models;

namespace VoxLocal.Services;

public static class VocabularyService
{
    public static string Apply(string text, IReadOnlyList<VocabularyRule> rules, out int replacements)
    {
        int count = 0;
        foreach (var rule in rules)
        {
            var from = rule.From?.Trim();
            var to = rule.To?.Trim();
            if (string.IsNullOrEmpty(from) || to is null) continue;

            var pattern = $@"\b{Regex.Escape(from)}\b";
            text = Regex.Replace(text, pattern, match =>
            {
                count++;
                // « Marge » en début de phrase → « Merge ». Casse INVARIANTE : le
                // remplacement est déterministe (§9.6), il ne doit pas dépendre des
                // paramètres régionaux de la machine (piège du « i » turc). CA1304.
                if (match.Value.Length > 0 && char.IsUpper(match.Value[0]) &&
                    to.Length > 0 && char.IsLower(to[0]))
                    return char.ToUpperInvariant(to[0]) + to[1..];
                return to;
            }, RegexOptions.IgnoreCase);
        }
        replacements = count;
        return text;
    }
}
