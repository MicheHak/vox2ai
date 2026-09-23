// Tests du wrapper de post-traitement (lot 16, §A5). Le cœur du garde-fou de
// non-régression : mode Prompt sans nouveau terme ni hésitation = sortie identique
// à l'ancien VocabularyService.Apply.
using VoxLocal.Core;
using VoxLocal.Models;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class TranscriptPostProcessorTests
{
    private static Settings MakeSettings(
        TranscriptionMode mode = TranscriptionMode.Prompt,
        bool removeHesitations = false,
        List<VocabularyRule>? rules = null,
        List<string>? terms = null)
    {
        var s = new Settings();   // vierge : Rules vides, TechnicalTerms vides, DefaultMode=Prompt
        s.Transcription.DefaultMode = mode;
        s.Transcription.RemoveHesitations = removeHesitations;
        if (rules is not null) s.Vocabulary.Rules = rules;
        if (terms is not null) s.Vocabulary.TechnicalTerms = terms;
        return s;
    }

    // ─── Non-régression (le test qui protège la dictée existante, §8) ────────────

    [Theory]
    [InlineData("Bonjour, ceci est une phrase normale.")]
    [InlineData("Le nouveau répertoire contient plusieurs fichiers.")]
    [InlineData("euh je pense que oui")]   // sans RemoveHesitations : « euh » CONSERVÉ
    public void Prompt_SansRegleNiTerme_EstIdentite(string text)
    {
        var settings = MakeSettings(TranscriptionMode.Prompt);
        var result = TranscriptPostProcessor.Process(text, TranscriptionMode.Prompt, settings, out var report);
        Assert.Equal(text, result);
        Assert.False(report.HasChanges);
    }

    [Fact]
    public void Prompt_AvecRegleExacte_IdentiqueAVocabularyService()
    {
        var rules = new List<VocabularyRule> { new() { From = "marge", To = "merge" } };
        var settings = MakeSettings(TranscriptionMode.Prompt, rules: rules);
        const string text = "fais la marge de la branche";

        var expected = VocabularyService.Apply(text, rules, out _);
        var actual = TranscriptPostProcessor.Process(text, TranscriptionMode.Prompt, settings, out var report);

        Assert.Equal(expected, actual);
        Assert.Equal("fais la merge de la branche", actual);
        Assert.Equal(1, report.ExactReplacements);
        Assert.Equal(0, report.FuzzyCorrections);
    }

    // ─── Modes : le fuzzy est INTERDIT en Literal ────────────────────────────────

    [Fact]
    public void Literal_NAppliquePasLeFuzzy()
    {
        // « rebaze » serait corrigé en « rebase » en Prompt ; en Literal, jamais.
        var terms = new List<string> { "rebase" };
        var settings = MakeSettings(TranscriptionMode.Literal, terms: terms);
        var result = TranscriptPostProcessor.Process("git rebaze", TranscriptionMode.Literal, settings, out var report);
        Assert.Equal("git rebaze", result);
        Assert.Equal(0, report.FuzzyCorrections);
    }

    [Fact]
    public void Literal_AppliqueQuandMemeLesReglesExactes()
    {
        var rules = new List<VocabularyRule> { new() { From = "marge", To = "merge" } };
        var settings = MakeSettings(TranscriptionMode.Literal, rules: rules);
        var result = TranscriptPostProcessor.Process("la marge", TranscriptionMode.Literal, settings, out var report);
        Assert.Equal("la merge", result);
        Assert.Equal(1, report.ExactReplacements);
    }

    [Fact]
    public void Literal_NAppliquePasLeRetraitDHesitations()
    {
        var settings = MakeSettings(TranscriptionMode.Literal, removeHesitations: true);
        var result = TranscriptPostProcessor.Process("euh voici du code", TranscriptionMode.Literal, settings, out var report);
        Assert.Equal("euh voici du code", result);
        Assert.Equal(0, report.HesitationsRemoved);
    }

    // ─── Prompt : les couches s'enchaînent ───────────────────────────────────────

    [Fact]
    public void Prompt_HesitationDesactivee_ConserveEuh()
    {
        // Défaut RemoveHesitations=false → « euh » conservé (non-régression décision n° 2).
        var settings = MakeSettings(TranscriptionMode.Prompt, removeHesitations: false);
        var result = TranscriptPostProcessor.Process("euh bonjour", TranscriptionMode.Prompt, settings, out var report);
        Assert.Equal("euh bonjour", result);
        Assert.Equal(0, report.HesitationsRemoved);
    }

    [Fact]
    public void Prompt_HesitationActivee_RetireEuh()
    {
        var settings = MakeSettings(TranscriptionMode.Prompt, removeHesitations: true);
        var result = TranscriptPostProcessor.Process("euh bonjour", TranscriptionMode.Prompt, settings, out var report);
        Assert.Equal("bonjour", result);
        Assert.Equal(1, report.HesitationsRemoved);
    }

    [Fact]
    public void Prompt_ExactPuisFuzzy_SEnchainent()
    {
        var rules = new List<VocabularyRule> { new() { From = "branche", To = "branch" } };
        var terms = new List<string> { "rebase" };
        var settings = MakeSettings(TranscriptionMode.Prompt, rules: rules, terms: terms);
        var result = TranscriptPostProcessor.Process("rebaze la branche", TranscriptionMode.Prompt, settings, out var report);
        Assert.Equal("rebase la branch", result);
        Assert.Equal(1, report.ExactReplacements);
        Assert.Equal(1, report.FuzzyCorrections);
    }

    // ─── Le seed par défaut ne doit pas abîmer du français courant ───────────────

    [Theory]
    [InlineData("Je révise le comité de rédaction et je range dans la marge.")]
    [InlineData("Je code une base de données, je révise la vue et je pousse sur la branche.")]
    [InlineData("Il commet une erreur dans les lieux qu'il avait choisis.")]   // commet/lieux/avait
    public void SeedParDefaut_NeToucheePasDuFrancaisCourant(string text)
    {
        var settings = Settings.CreateDefault();   // seed complet injecté
        var result = TranscriptPostProcessor.Process(text, TranscriptionMode.Prompt, settings, out var report);
        Assert.Equal(text, result);
        Assert.False(report.HasChanges);
    }

    [Fact]
    public void SeedParDefaut_EstCureContreLesCollisionsFrancaises()
    {
        var seed = Settings.CreateDefault().Vocabulary.TechnicalTerms;
        // Présents (longs, distinctifs, sans voisin français) :
        Assert.Contains("TypeScript", seed);
        Assert.Contains("rebase", seed);
        // Exclus (collision française à distance 1-2) — jamais dans le seed par défaut :
        foreach (var dangereux in new[] { "await", "code", "Claude", "request", "commit", "merge", "Linux" })
            Assert.DoesNotContain(dangereux, seed);
    }
}
