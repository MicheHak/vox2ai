// Tests du matching fuzzy (lot 16, §A2/§A5). L'accent est mis sur l'ANTI-RÉGRESSION :
// prouver que le français correct n'est jamais abîmé (le danger n° 1 du plan).
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class FuzzyVocabularyServiceTests
{
    private static readonly List<string> Seed = new()
    {
        "TypeScript", "JavaScript", "Parakeet", "VoxLocal",
        "useState", "Kubernetes", "rebase",
    };

    private static string Apply(string text, out int n) => FuzzyVocabularyService.Apply(text, Seed, out n);

    // ─── Corrections attendues (la valeur) ───────────────────────────────────────

    [Theory]
    [InlineData("git rebaze", "git rebase")]                 // distance 1
    [InlineData("un rebse rapide", "un rebase rapide")]      // insertion, distance 1
    [InlineData("du typescrit", "du TypeScript")]            // distance 1 (+ casse canonique)
    [InlineData("du javascrip partout", "du JavaScript partout")]
    public void CorrigeUnMotProche(string input, string expected)
    {
        var result = Apply(input, out var n);
        Assert.Equal(expected, result);
        Assert.Equal(1, n);
    }

    [Theory]
    [InlineData("typescript", "TypeScript")]     // casse seule (distance 0 normalisée)
    [InlineData("voxlocal", "VoxLocal")]
    [InlineData("kubernetes", "Kubernetes")]
    public void NormaliseLaCasseDUnTermeDejaCorrect(string input, string expected)
    {
        var result = Apply(input, out var n);
        Assert.Equal(expected, result);
        Assert.Equal(1, n);
    }

    [Fact]
    public void PreserveLaMajusculeInitialeDePhrase()
    {
        // « Rebaze » en début de phrase → « Rebase » (casse de phrase reportée).
        var result = Apply("Rebaze puis pousse", out _);
        Assert.Equal("Rebase puis pousse", result);
    }

    [Fact]
    public void NeRetouchePasUnTermeDejaExact()
    {
        var result = Apply("git rebase propre", out var n);
        Assert.Equal("git rebase propre", result);
        Assert.Equal(0, n);
    }

    // ─── Anti-régression : ne JAMAIS abîmer du français correct ──────────────────

    [Theory]
    [InlineData("le comité de rédaction")]        // comité ≈ commit (d2) — non touché
    [InlineData("range ça dans la marge")]        // marge ≈ merge — mais merge hors seed
    [InlineData("on part de la base commune")]    // base ≈ rebase (d2) — seuil ≤1 protège
    [InlineData("il commet une faute")]           // commet ≈ commit (d1) — commit hors seed
    [InlineData("tout est dans les lieux")]       // lieux ≈ Linux (d1) — Linux hors seed
    public void NeToucheePasLeFrancaisCourant(string text)
    {
        var result = Apply(text, out var n);
        Assert.Equal(text, result);
        Assert.Equal(0, n);
    }

    [Fact]
    public void RibeiseEstAuDelaDuSeuilConservateur_NonCorrige()
    {
        // « ribeïse » → « rebase » est une distance d'édition de 3 (ribeise↔rebase).
        // Le seuil conservateur (≤2 pour 7 car.) le REJETTE VOLONTAIREMENT : l'accepter
        // impliquerait d'accepter aussi des collisions françaises à distance 2-3.
        // Décision documentée (journal) : pour ce cas dur, une règle EXACTE est le bon outil.
        var result = Apply("fais un ribeïse", out var n);
        Assert.Equal("fais un ribeïse", result);
        Assert.Equal(0, n);
    }

    [Fact]
    public void IgnoreLesMotsCourts()
    {
        // « git » (3 car.) ne fuzzy jamais, même proche d'un terme.
        var result = Apply("le git et le npm", out var n);
        Assert.Equal("le git et le npm", result);
        Assert.Equal(0, n);
    }

    [Fact]
    public void ListeVide_EstIdentite()
    {
        var result = FuzzyVocabularyService.Apply("git rebaze", new List<string>(), out var n);
        Assert.Equal("git rebaze", result);
        Assert.Equal(0, n);
    }

    [Fact]
    public void TermeMultiMots_IgnorePourLeFuzzy()
    {
        // Un terme multi-mots n'est pas une cible fuzzy (relève des règles exactes).
        var result = FuzzyVocabularyService.Apply("git ribeïse", new List<string> { "git rebase" }, out var n);
        Assert.Equal("git ribeïse", result);
        Assert.Equal(0, n);
    }

    [Fact]
    public void Normalize_RetireAccentsEtCasse()
    {
        Assert.Equal("ribeise", FuzzyVocabularyService.Normalize("Ribeïse"));
        Assert.Equal("rebase", FuzzyVocabularyService.Normalize("Rébase"));
    }
}
