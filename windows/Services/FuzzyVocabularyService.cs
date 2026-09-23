// Services/FuzzyVocabularyService.cs — correction FUZZY des termes techniques (lot 16, §A2).
// Mode Prompt UNIQUEMENT (câblé dans TranscriptPostProcessor). Corrige un mot mal
// transcrit vers un terme canonique proche (« rebaze » → « rebase »), sur la forme
// NORMALISÉE (accents retirés + minuscules), avec des seuils volontairement stricts.
//
// Principe directeur absolu (§ Danger n° 1 du plan) : abîmer un mot correct est PIRE
// que laisser passer une erreur. D'où :
//   • longueur ≥ 4 caractères (les mots courts collisionnent trop),
//   • distance d'édition ≤ 1 (4-6 car.) ou ≤ 2 (≥ 7 car.), sur la forme normalisée,
//   • jamais corriger un mot qui est DÉJÀ un terme canonique (on ne mue pas un terme
//     valide en un autre),
//   • seed par défaut trié pour n'avoir aucun voisin français proche (cf. journal).
//
// Journalisation : uniquement le NOMBRE de corrections (politique §10.3).
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace VoxLocal.Services;

public static class FuzzyVocabularyService
{
    // Un mot du transcript : lettres/chiffres uniquement. La ponctuation et les
    // espaces autour sont préservés tels quels par Regex.Replace.
    private static readonly Regex WordRegex = new(@"[\p{L}\p{N}]+", RegexOptions.Compiled);

    private const int MinLength = 4;   // en-dessous : jamais de fuzzy (collisions)

    /// <summary>
    /// Corrige en place les mots proches d'un terme canonique. Les termes multi-mots
    /// et les termes de moins de 4 caractères normalisés sont ignorés (le multi-mot et
    /// l'exact relèvent des règles de VocabularyService). <paramref name="corrections"/>
    /// reçoit le nombre de mots effectivement modifiés.
    /// </summary>
    public static string Apply(string text, IReadOnlyList<string> technicalTerms, out int corrections)
    {
        // Cibles fuzzy : un seul mot, ≥ 4 caractères une fois normalisé.
        var targets = new List<(string Canon, string Norm)>();
        var normSet = new HashSet<string>(StringComparer.Ordinal);
        foreach (var raw in technicalTerms)
        {
            var canon = raw?.Trim();
            if (string.IsNullOrEmpty(canon)) continue;
            if (canon.AsSpan().IndexOfAny(' ', '\t') >= 0) continue;   // multi-mot : ignoré ici
            var norm = Normalize(canon);
            if (norm.Length < MinLength) continue;
            if (normSet.Add(norm))
                targets.Add((canon, norm));
        }

        if (targets.Count == 0)
        {
            corrections = 0;
            return text;
        }

        int count = 0;
        string result = WordRegex.Replace(text, match =>
        {
            var src = match.Value;
            var nsrc = Normalize(src);
            if (nsrc.Length < MinLength) return src;

            // Déjà un terme canonique (au signe diacritique / à la casse près) :
            // on normalise seulement la graphie (« typescript » → « TypeScript »),
            // jamais vers un AUTRE terme.
            if (normSet.Contains(nsrc))
            {
                var canon = targets.First(t => t.Norm == nsrc).Canon;
                if (!string.Equals(src, canon, StringComparison.Ordinal))
                {
                    count++;
                    return MatchCase(src, canon);
                }
                return src;
            }

            int threshold = nsrc.Length <= 6 ? 1 : 2;
            string? best = null;
            int bestDist = int.MaxValue;
            foreach (var (canon, norm) in targets)
            {
                // Élagage par longueur : |Δlen| > seuil ⇒ distance > seuil.
                if (Math.Abs(norm.Length - nsrc.Length) > threshold) continue;
                int d = BoundedLevenshtein(nsrc, norm, threshold);
                if (d <= threshold && d < bestDist)
                {
                    bestDist = d;
                    best = canon;
                }
            }

            if (best is not null && bestDist >= 1)
            {
                count++;
                return MatchCase(src, best);
            }
            return src;
        });

        corrections = count;
        return result;
    }

    /// <summary>Minuscule + retrait des signes diacritiques (« Ribeïse » → « ribeise »).</summary>
    public static string Normalize(string s)
    {
        var decomposed = s.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>
    /// Reporte la casse initiale de la source sur la cible : si la source commence par
    /// une majuscule et la cible par une minuscule (« Ribeïse » en début de phrase →
    /// « Rebase »), on capitalise. Sinon la casse canonique gagne (« typescript » →
    /// « TypeScript », graphie propre des identifiants préservée).
    /// </summary>
    private static string MatchCase(string src, string canon)
    {
        if (src.Length > 0 && canon.Length > 0 &&
            char.IsUpper(src[0]) && char.IsLower(canon[0]))
            return char.ToUpperInvariant(canon[0]) + canon[1..];
        return canon;
    }

    /// <summary>
    /// Distance de Levenshtein bornée : renvoie une valeur > <paramref name="max"/>
    /// dès que la distance dépasse le seuil (évite de calculer au-delà de l'utile).
    /// </summary>
    private static int BoundedLevenshtein(string a, string b, int max)
    {
        int la = a.Length, lb = b.Length;
        if (Math.Abs(la - lb) > max) return max + 1;

        var prev = new int[lb + 1];
        var curr = new int[lb + 1];
        for (int j = 0; j <= lb; j++) prev[j] = j;

        for (int i = 1; i <= la; i++)
        {
            curr[0] = i;
            int rowMin = curr[0];
            char ca = a[i - 1];
            for (int j = 1; j <= lb; j++)
            {
                int cost = ca == b[j - 1] ? 0 : 1;
                curr[j] = Math.Min(Math.Min(prev[j] + 1, curr[j - 1] + 1), prev[j - 1] + cost);
                if (curr[j] < rowMin) rowMin = curr[j];
            }
            if (rowMin > max) return max + 1;   // toute la ligne dépasse : abandon
            (prev, curr) = (curr, prev);
        }
        return prev[lb];
    }
}
