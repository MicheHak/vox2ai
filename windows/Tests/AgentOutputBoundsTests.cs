// Tests/AgentOutputBoundsTests.cs — la borne de VOLUME de la sortie du CLI (§7.14.4,
// Annexe D 161), tâche [E3] du plan 25 (§3.4, point 2).
//
// Pourquoi ces tests existent : le backstop des actions bornait la DURÉE (240 s, arbre
// tué) et rien d'autre. `stdout` et `stderr` étaient chacun avalés par un `ReadToEndAsync`
// pendant toute cette durée, puis redécoupés — pic transitoire à ~2-3× le volume lu. Un
// CLI ou un connecteur MCP bavard faisait donc grossir deux chaînes sans plafond. Plafond
// gelé par la spec : 16 Mo CUMULÉS sur les deux flux ; au-delà, l'arbre est tué et l'action
// échoue explicitement — jamais une troncature silencieuse (§7.14.9), jamais une exception
// non gérée. Aucun processus n'est lancé ici : la lecture bornée s'exerce sur des
// `MemoryStream`, et c'est précisément pour ça qu'elle a été extraite.
using System.IO;
using System.Text;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class AgentOutputBoundsTests
{
    private static async Task<(string Text, bool Overflowed)> ReadTool(
        string content, ClaudeCodeAgent.OutputBudget budget)
    {
        using var feed = new MemoryStream(Encoding.UTF8.GetBytes(content));
        using var reader = new StreamReader(feed, new UTF8Encoding(false));
        return await ClaudeCodeAgent.ReadBoundedAsync(reader, budget, CancellationToken.None);
    }

    /// <summary>Le cas nominal, qui est TOUT le trafic réel : quelques lignes de
    /// `stream-json`, très loin du plafond. La lecture par blocs doit rendre le flux
    /// intégralement — un seul caractère perdu fausserait l'analyse du `result`.</summary>
    [Fact]
    public async Task Une_sortie_nominale_est_rendue_intacte()
    {
        var content = string.Join('\n', Enumerable.Range(0, 500)
            .Select(i => $"{{\"type\":\"assistant\",\"n\":{i},\"text\":\"café — ligne {i}\"}}"));

        var (text, overflowed) = await ReadTool(content, new ClaudeCodeAgent.OutputBudget(ClaudeCodeAgent.MaxOutputChars));

        Assert.False(overflowed);
        Assert.Equal(content, text);
    }

    /// <summary>Un flux qui remplit le budget EXACTEMENT passe : la borne est un plafond,
    /// pas un seuil qu'on franchit en l'atteignant. Le bloc de lecture fait 8 192
    /// caractères, donc ce cas traverse plusieurs tours de boucle avec un dernier tour
    /// partiel — la comptabilité du budget doit tenir sur tout le parcours.</summary>
    [Fact]
    public async Task Un_flux_exactement_au_plafond_passe_encore()
    {
        var content = new string('x', 20_000);

        var (text, overflowed) = await ReadTool(content, new ClaudeCodeAgent.OutputBudget(20_000));

        Assert.False(overflowed);
        Assert.Equal(20_000, text.Length);
    }

    /// <summary>Le cas que la tâche corrige : au-delà du plafond, la lecture rend la main
    /// avec son drapeau — sans lever (le §13 veut un message, pas un plantage) — et
    /// ABANDONNE ce qu'elle avait déjà lu. Rendre un texte tronqué serait pire que rien :
    /// `ReadStream` en tirerait un compte rendu d'apparence complète (§7.14.9).</summary>
    [Fact]
    public async Task Au_dela_du_plafond_la_lecture_deborde_sans_rien_retenir()
    {
        var content = new string('y', 20_001);

        var (text, overflowed) = await ReadTool(content, new ClaudeCodeAgent.OutputBudget(20_000));

        Assert.True(overflowed);
        Assert.Equal(string.Empty, text);
    }

    /// <summary>Le plafond est CUMULÉ sur stdout + stderr, pas appliqué à chacun : deux
    /// flux sages pris séparément peuvent saturer la mémoire ensemble. Ce test est celui
    /// qu'un budget par flux raterait — chacun des deux tient sous la borne.</summary>
    [Fact]
    public async Task Le_budget_est_partage_par_les_deux_flux()
    {
        var budget = new ClaudeCodeAgent.OutputBudget(20_000);

        var (first, firstOverflowed) = await ReadTool(new string('a', 15_000), budget);
        var (second, secondOverflowed) = await ReadTool(new string('b', 15_000), budget);

        Assert.False(firstOverflowed);
        Assert.Equal(15_000, first.Length);
        Assert.True(secondOverflowed);
        Assert.Equal(string.Empty, second);
    }

    /// <summary>La valeur du plafond est GELÉE par la spec (§7.14.4, Annexe D 161) : 16 Mo
    /// cumulés. La changer est une décision de spec, pas un réglage — ce test est là pour
    /// que la modifier oblige à rouvrir le document.</summary>
    [Fact]
    public void Le_plafond_gele_vaut_16_Mo_cumules()
    {
        Assert.Equal(16 * 1024 * 1024, ClaudeCodeAgent.MaxOutputChars);
    }
}
