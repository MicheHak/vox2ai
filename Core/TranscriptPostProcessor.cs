// Core/TranscriptPostProcessor.cs — post-traitement du transcript FINAL (lot 16, §2/§4).
// Point d'accroche UNIQUE, partagé par la dictée manuelle et les sessions MCP :
// appelé dans TranscriptionSession.FinalizeSession, après le redécodage intégral et
// AVANT l'historique / l'injection. Enchaîne les couches selon le mode :
//
//   Literal : remplacements exacts (VocabularyService) — déterministe, voulu par l'user.
//   Prompt  : exacts + fuzzy technique + retrait des hésitations.
//
// Garde-fou de non-régression (§8) : en mode Prompt, SANS nouveau terme technique et
// SANS retrait d'hésitations activé, la sortie est STRICTEMENT identique à l'ancien
// bloc « VocabularyService.Apply ». Le test A5 le prouve.
//
// Journalisation (§10.3) : uniquement des COMPTES, jamais le texte transcrit.
using VoxLocal.Models;
using VoxLocal.Services;

namespace VoxLocal.Core;

/// <summary>Compte-rendu du post-traitement — que des nombres (politique de logs §10.3).</summary>
public readonly record struct PostProcessReport(
    int ExactReplacements,
    int FuzzyCorrections,
    int HesitationsRemoved)
{
    public bool HasChanges => ExactReplacements > 0 || FuzzyCorrections > 0 || HesitationsRemoved > 0;

    public override string ToString()
        => $"exacts={ExactReplacements}, fuzzy={FuzzyCorrections}, hésitations={HesitationsRemoved}";
}

public static class TranscriptPostProcessor
{
    /// <summary>
    /// Applique les couches de post-traitement au texte final selon le mode.
    /// <paramref name="text"/> est supposé non vide (l'appelant filtre déjà le vide).
    /// </summary>
    public static string Process(string text, TranscriptionMode mode, Settings settings,
                                 out PostProcessReport report)
    {
        int exact = 0, fuzzy = 0, hesitations = 0;

        // 1) Remplacements exacts — TOUS les modes (déterministe, choix explicite de l'user).
        var rules = settings.Vocabulary.Rules;
        if (rules.Count > 0)
            text = VocabularyService.Apply(text, rules, out exact);

        // 2) Couches réservées au mode Prompt (jamais en Literal : le fuzzy abîmerait
        //    useState / TryStart / git ; les hésitations dans du code sont voulues).
        if (mode == TranscriptionMode.Prompt)
        {
            // 2a) Fuzzy technique (§A2) — ajouté à l'étape A2.
            var terms = settings.Vocabulary.TechnicalTerms;
            if (terms.Count > 0)
                text = FuzzyVocabularyService.Apply(text, terms, out fuzzy);

            // 2b) Retrait des hésitations (§A3) — ajouté à l'étape A3, sous réglage.
            if (settings.Transcription.RemoveHesitations)
                text = HesitationFilter.Apply(text, out hesitations);
        }

        report = new PostProcessReport(exact, fuzzy, hesitations);
        return text;
    }
}
