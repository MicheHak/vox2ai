// Lecture de la sortie structurée de la retouche IA (§7.13.4, lot 21).
//
// Pourquoi ces tests existent : `TryReadOutput` décide si le texte rendu va REMPLACER la
// sélection de l'utilisateur ou partir en bulle. Une erreur dans un sens écrase du texte
// que l'utilisateur voulait garder ; dans l'autre, elle prive le raccourci de sa fonction
// principale. La fonction est pure et publique exactement pour ça — même raison que
// `ClaudeCodeAgent.BuildInvocation` (Annexe D 92-93), qui a mis le lot 19 à terre deux
// fois parce qu'aucun test ne pouvait s'accrocher à une décision noyée dans un appel.
//
// Aucun de ces tests n'atteint le réseau.
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class AiOutputKindTests
{
    [Fact]
    public void UneRedactionEstReconnue()
    {
        Assert.True(AiRewriteService.TryReadOutput(
            """{"text":"Bonjour, je passe jeudi.","kind":"redaction"}""",
            out var text, out var kind));

        Assert.Equal("Bonjour, je passe jeudi.", text);
        Assert.Equal(AiOutputKind.Draft, kind);
    }

    [Fact]
    public void UneRetoucheEstReconnue()
    {
        Assert.True(AiRewriteService.TryReadOutput(
            """{"text":"Avez-vous pu effectuer votre relevé ?","kind":"retouche"}""",
            out var text, out var kind));

        Assert.Equal("Avez-vous pu effectuer votre relevé ?", text);
        Assert.Equal(AiOutputKind.Rewrite, kind);
    }

    /// <summary>Le cas de <c>CorrectAsync</c> (§7.15) : son schéma ne déclare PAS `kind`,
    /// et son texte est destiné à remplacer la dictée. L'absence du champ doit donc être
    /// un cas normal, pas un échec de lecture.</summary>
    [Fact]
    public void SansLeChampKindCEstUneRetouche()
    {
        Assert.True(AiRewriteService.TryReadOutput(
            """{"text":"Le texte corrigé."}""", out var text, out var kind));

        Assert.Equal("Le texte corrigé.", text);
        Assert.Equal(AiOutputKind.Rewrite, kind);
    }

    /// <summary>
    /// Le défaut SÛR est le comportement historique. Un `kind` fantaisiste ne doit jamais
    /// détourner vers la bulle une retouche que l'utilisateur attend à la place de sa
    /// sélection — l'inverse (écraser une sélection avec une rédaction) est le seul cas
    /// destructeur, et il exige une valeur explicitement reconnue.
    /// </summary>
    [Theory]
    [InlineData("""{"text":"T","kind":"draft"}""")]
    [InlineData("""{"text":"T","kind":""}""")]
    [InlineData("""{"text":"T","kind":"n'importe quoi"}""")]
    [InlineData("""{"text":"T","kind":42}""")]
    [InlineData("""{"text":"T","kind":null}""")]
    public void UnKindInconnuRetombeSurLaRetouche(string json)
    {
        Assert.True(AiRewriteService.TryReadOutput(json, out _, out var kind));
        Assert.Equal(AiOutputKind.Rewrite, kind);
    }

    [Fact]
    public void LaValeurEstLueSansEgardALaCasse()
    {
        Assert.True(AiRewriteService.TryReadOutput(
            """{"text":"T","kind":"Redaction"}""", out _, out var kind));
        Assert.Equal(AiOutputKind.Draft, kind);
    }

    /// <summary>La sortie structurée garantit le schéma ; on ne lui fait pas confiance
    /// pour autant. Chacun de ces cas doit produire un échec propre — jamais une
    /// exception qui remonterait jusqu'à la bulle.</summary>
    [Theory]
    [InlineData("")]                                  // vide
    [InlineData("pas du json")]                       // illisible
    [InlineData("[1,2,3]")]                           // pas un objet
    [InlineData("""{"kind":"redaction"}""")]          // `text` absent
    [InlineData("""{"text":123}""")]                  // `text` pas une chaîne
    [InlineData("""{"text":"   "}""")]                // `text` blanc après Trim
    [InlineData("""{"text":null}""")]
    public void UneSortieIllisibleEchoueProprement(string json)
    {
        Assert.False(AiRewriteService.TryReadOutput(json, out var text, out var kind));
        Assert.Equal("", text);
        Assert.Equal(AiOutputKind.Rewrite, kind);     // jamais laissé indéterminé
    }

    [Fact]
    public void LeTexteEstDetoure()
    {
        Assert.True(AiRewriteService.TryReadOutput(
            "{\"text\":\"  Bonjour.\\n\",\"kind\":\"retouche\"}", out var text, out _));
        Assert.Equal("Bonjour.", text);
    }
}
