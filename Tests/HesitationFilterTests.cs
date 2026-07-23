// Tests du retrait des hésitations (lot 16, §A3/§A5).
using VoxLocal.Core;
using Xunit;

namespace VoxLocal.Tests;

public class HesitationFilterTests
{
    [Theory]
    [InlineData("euh bonjour", "bonjour")]
    [InlineData("bonjour euh", "bonjour")]
    [InlineData("je pense euh que oui", "je pense que oui")]
    [InlineData("euh euh vraiment", "vraiment")]
    [InlineData("heu voilà", "voilà")]
    [InlineData("hum d'accord", "d'accord")]
    [InlineData("euhh allongé", "allongé")]            // allongement « euhh »
    public void RetireLesHesitationsIsolees(string input, string expected)
    {
        var result = HesitationFilter.Apply(input, out var n);
        Assert.Equal(expected, result);
        Assert.True(n >= 1);
    }

    [Fact]
    public void NettoieLArtefactVirgule()
    {
        // L'espace de gauche est absorbé → pas de «  , » résiduel.
        var result = HesitationFilter.Apply("je pense euh, que oui", out _);
        Assert.Equal("je pense, que oui", result);
    }

    [Theory]
    [InlineData("Euh, je pense que oui", "je pense que oui")]   // hésitation en tête + virgule
    [InlineData("Euh. Bonjour", "Bonjour")]                     // hésitation en tête + point
    [InlineData("euh, euh, alors", "alors")]                    // hésitations en cascade en tête
    public void RetirePonctuationOrphelineEnTete(string input, string expected)
    {
        var result = HesitationFilter.Apply(input, out var n);
        Assert.Equal(expected, result);
        Assert.True(n >= 1);
    }

    [Theory]
    [InlineData("euhorie totale")]      // ne PAS amputer « euhorie » → « orie »
    [InlineData("il est heureux")]      // « heu » interne à « heureux »
    [InlineData("un peu d'humour")]     // « hum » interne à « humour »
    [InlineData("reste humble")]        // « hum » interne à « humble »
    public void NAmputePasLesMotsContenantUnMarqueur(string text)
    {
        var result = HesitationFilter.Apply(text, out var n);
        Assert.Equal(text, result);
        Assert.Equal(0, n);
    }

    [Fact]
    public void SansHesitation_EstIdentite()
    {
        var result = HesitationFilter.Apply("une phrase parfaitement normale", out var n);
        Assert.Equal("une phrase parfaitement normale", result);
        Assert.Equal(0, n);
    }
}
