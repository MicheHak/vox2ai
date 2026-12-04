// Tests/AgentToolOutcomeTests.cs — l'issue d'un appel d'outil (§7.14.9, révision audit
// Astra du 11/09/2026, constat AST-06), lot B (B1).
//
// Pourquoi ce fichier : `AgentToolCall` naissait `Failed = false` et ne passait à `true`
// que si un `tool_result` portait `is_error: true`. Autrement dit, L'ABSENCE DE NOUVELLE
// VALAIT BONNE NOUVELLE — un `tool_use` émis puis un texte final, sans aucun résultat
// (flux tronqué, processus tué, plafond de sortie atteint), passait pour « action
// exécutée ». C'est le §7.14.9 rejoué un cran plus bas : on ne lisait plus la prose du
// modèle, on lisait un DÉFAUT DE CHAMP.
//
// Tout se prouve ici sur des fonctions PURES — `ReadStream` et `TerminalStatus`. Aucun
// test n'atteint le CLI Claude Code, le réseau ni le micro.
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class AgentToolOutcomeTests
{
    private const string Tool = "mcp__claude_ai_Linear__list_issues";
    private const string Other = "mcp__claude_ai_Linear__list_teams";

    private static string Stream(params string[] rows) => string.Join("\n", rows);

    private const string Init = """{"type":"system","subtype":"init","tools":["ToolSearch"]}""";

    // Concaténation plutôt qu'un littéral brut interpolé : les accolades finales du JSON
    // collent au délimiteur et le compilateur ne sait plus les départager (CS9007).
    private static string Usage(string id, string tool)
        => "{\"type\":\"assistant\",\"message\":{\"content\":[{\"type\":\"tool_use\",\"id\":\""
           + id + "\",\"name\":\"" + tool + "\",\"input\":{}}]}}";

    private static string ToolResult(string id, bool failure)
        => "{\"type\":\"user\",\"message\":{\"content\":[{\"type\":\"tool_result\",\"tool_use_id\":\""
           + id + "\"" + (failure ? ",\"is_error\":true" : "") + ",\"content\":\"x\"}]}}";

    private const string Finish = """{"type":"result","subtype":"success","num_turns":3,"result":"C'est fait."}""";

    private static HashSet<string> Expected(params string[] n)
        => new(n.Append(ClaudeCodeAgent.SchemaLoader), StringComparer.Ordinal);

    // ─── Contrat 1 : pas de défaut optimiste ───

    /// <summary>LE constat AST-06. Sans le correctif ce flux rendait un appel
    /// <c>Failed = false</c>, que `VerifyOutcome` lisait comme un succès.</summary>
    [Fact]
    public void Un_tool_use_sans_tool_result_reste_indetermine()
    {
        var read = ClaudeCodeAgent.ReadStream(Stream(Init, Usage("t1", Tool), Finish), Expected(Tool));

        var call = Assert.Single(read.Calls);
        Assert.Equal(ToolOutcome.Pending, call.Outcome);
        Assert.NotEqual(ToolOutcome.Succeeded, call.Outcome);
        Assert.Equal("C'est fait.", read.Text);   // le CLI a bel et bien rendu du texte
    }

    /// <summary>Un `tool_use` sans identifiant lisible ne pourra jamais être rattaché :
    /// il reste indéterminé, et un résultat quelconque ne l'adopte pas.</summary>
    [Fact]
    public void Un_appel_sans_identifiant_ne_peut_jamais_etre_resolu()
    {
        var withoutId = "{\"type\":\"assistant\",\"message\":{\"content\":[{\"type\":\"tool_use\","
                     + "\"name\":\"" + Tool + "\",\"input\":{}}]}}";

        var read = ClaudeCodeAgent.ReadStream(Stream(Init, withoutId, ToolResult("t1", failure: false), Finish),
                                            Expected(Tool));

        var call = Assert.Single(read.Calls);
        Assert.Equal("", call.Id);
        Assert.Equal(ToolOutcome.Pending, call.Outcome);
        Assert.Equal(1, read.IgnoredResults);
    }

    // ─── Contrat 2 : rattachement à l'identifiant EXACT ───

    [Fact]
    public void Un_resultat_se_rattache_a_l_identifiant_exact()
    {
        var feed = Stream(Init, Usage("t1", Tool), Usage("t2", Other),
                        ToolResult("t2", failure: true), ToolResult("t1", failure: false), Finish);

        var read = ClaudeCodeAgent.ReadStream(feed, Expected(Tool, Other));

        Assert.Equal(2, read.Calls.Count);
        Assert.Equal(ToolOutcome.Succeeded, read.Calls[0].Outcome);   // t1, résolu EN DERNIER
        Assert.Equal(ToolOutcome.Failed, read.Calls[1].Outcome);      // t2, résolu en premier
        Assert.Equal(0, read.IgnoredResults);
    }

    /// <summary>Un résultat d'un identifiant inconnu est ÉCARTÉ — jamais appliqué au
    /// dernier appel vu, ce qui ferait porter à un outil l'échec d'un autre.</summary>
    [Fact]
    public void Un_resultat_d_identifiant_inconnu_est_ecarte()
    {
        var feed = Stream(Init, Usage("t1", Tool), ToolResult("zz", failure: true), Finish);

        var read = ClaudeCodeAgent.ReadStream(feed, Expected(Tool));

        Assert.Equal(ToolOutcome.Pending, Assert.Single(read.Calls).Outcome);
        Assert.Equal(1, read.IgnoredResults);
    }

    // ─── Contrat 3 : hors ordre et identifiants dupliqués ───

    /// <summary>Le PREMIER `tool_use` qui porte un identifiant le possède : un second
    /// appel qui le réutilise reste indéterminé plutôt que d'hériter du verdict de son
    /// homonyme.</summary>
    [Fact]
    public void Un_identifiant_duplique_ne_transmet_pas_son_verdict()
    {
        var feed = Stream(Init, Usage("t1", Tool), Usage("t1", Tool),
                        ToolResult("t1", failure: false), Finish);

        var read = ClaudeCodeAgent.ReadStream(feed, Expected(Tool));

        Assert.Equal(2, read.Calls.Count);
        Assert.Equal(ToolOutcome.Succeeded, read.Calls[0].Outcome);
        Assert.Equal(ToolOutcome.Pending, read.Calls[1].Outcome);
    }

    /// <summary>Un second résultat pour un appel déjà résolu NE RÉTROGRADE PAS son issue :
    /// le premier fait foi, le suivant est compté.</summary>
    [Fact]
    public void Un_second_resultat_ne_retrograde_pas_une_issue_terminale()
    {
        var feed = Stream(Init, Usage("t1", Tool),
                        ToolResult("t1", failure: false), ToolResult("t1", failure: true), Finish);

        var read = ClaudeCodeAgent.ReadStream(feed, Expected(Tool));

        Assert.Equal(ToolOutcome.Succeeded, Assert.Single(read.Calls).Outcome);
        Assert.Equal(1, read.IgnoredResults);
    }

    // ─── Contrat 6 : valider la forme AVANT de lire, et borner les nombres ───

    /// <summary>`TryGetProperty` n'est pas un « try » : il JETTE sur un élément qui n'est
    /// pas un objet. Un `message` textuel faisait donc remonter une exception de tout
    /// `ReadStream`, et l'appel entier se perdait en « échec inattendu ».</summary>
    [Fact]
    public void Un_message_qui_n_est_pas_un_objet_ne_fait_pas_tomber_la_lecture()
    {
        var feed = Stream(Init,
                        """{"type":"assistant","message":"texte au lieu d'un objet"}""",
                        """{"type":"user","message":[1,2,3]}""",
                        Usage("t1", Tool), ToolResult("t1", failure: false), Finish);

        var read = ClaudeCodeAgent.ReadStream(feed, Expected(Tool));

        Assert.Null(read.Blocked);
        Assert.Equal(ToolOutcome.Succeeded, Assert.Single(read.Calls).Outcome);
    }

    /// <summary>`GetInt32` jette sur un nombre hors bornes, et `num_turns` vient d'un
    /// processus tiers. Un compte illisible ou négatif vaut 0 — c'est un chiffre de
    /// journal, il ne décide de rien.</summary>
    [Theory]
    [InlineData("999999999999999999999")]
    [InlineData("-4")]
    [InlineData("\"trois\"")]
    public void Un_nombre_de_tours_hors_bornes_ne_fait_pas_tomber_la_lecture(string turns)
    {
        var end = "{\"type\":\"result\",\"subtype\":\"success\",\"num_turns\":" + turns
                  + ",\"result\":\"ok\"}";

        var read = ClaudeCodeAgent.ReadStream(Stream(Init, end), Expected());

        Assert.Equal(0, read.Turns);
        Assert.Equal("ok", read.Text);
    }

    // ─── Contrat 4 : le statut terminal du CLI ───

    [Theory]
    [InlineData("""{"type":"result","subtype":"success","result":"ok"}""", CliTerminal.Succeeded)]
    [InlineData("""{"type":"result","subtype":"error_during_execution","result":"ok"}""", CliTerminal.Failed)]
    [InlineData("""{"type":"result","subtype":"success","is_error":true,"result":"ok"}""", CliTerminal.Failed)]
    [InlineData("""{"type":"result","result":"ok"}""", CliTerminal.Unknown)]
    public void Le_terminal_du_CLI_est_retenu(string end, CliTerminal expected)
        => Assert.Equal(expected, ClaudeCodeAgent.ReadStream(Stream(Init, end), Expected()).Terminal);

    /// <summary>Flux tronqué : aucun événement `result`. Le terminal est ABSENT — pas
    /// « réussi par défaut ».</summary>
    [Fact]
    public void Un_flux_tronque_laisse_le_terminal_absent()
    {
        var read = ClaudeCodeAgent.ReadStream(Stream(Init, Usage("t1", Tool)), Expected(Tool));

        Assert.Equal(CliTerminal.Absent, read.Terminal);
        Assert.Equal(ToolOutcome.Pending, Assert.Single(read.Calls).Outcome);
    }

    /// <summary>§7.14.9, contrat 4 — « du texte rendu » ne vaut plus `Ok` à lui seul : le
    /// code de sortie et le terminal comptent. Fonction pure, c'est elle qui décide.</summary>
    [Theory]
    [InlineData(CliTerminal.Succeeded, 0, true, AgentStatus.Ok)]
    [InlineData(CliTerminal.Unknown, 0, true, AgentStatus.Ok)]       // terminal muet : toléré
    [InlineData(CliTerminal.Succeeded, 1, true, AgentStatus.Failed)] // code de sortie non nul
    [InlineData(CliTerminal.Failed, 0, true, AgentStatus.Failed)]    // terminal en erreur
    [InlineData(CliTerminal.Succeeded, 0, false, AgentStatus.Unreadable)]
    [InlineData(CliTerminal.Absent, 0, false, AgentStatus.Unreadable)]
    public void Le_statut_final_tient_compte_du_terminal_et_du_code_de_sortie(
        CliTerminal terminal, int code, bool text, AgentStatus expected)
        => Assert.Equal(expected, ClaudeCodeAgent.TerminalStatus(terminal, code, text));

    // ─── Contrat 5 : un effet acquis n'est pas « rien n'a eu lieu » ───

    /// <summary>Un outil qui réussit PUIS un CLI qui se termine en erreur : l'effet est
    /// acquis chez le tiers. Le rejouer le doublerait (AST-03).</summary>
    [Fact]
    public void Un_succes_d_outil_survit_a_une_erreur_du_CLI()
    {
        var feed = Stream(Init, Usage("t1", Tool), ToolResult("t1", failure: false),
                        """{"type":"result","subtype":"error_during_execution","result":"plantage"}""");

        var read = ClaudeCodeAgent.ReadStream(feed, Expected(Tool));

        Assert.Equal(ToolOutcome.Succeeded, Assert.Single(read.Calls).Outcome);
        Assert.Equal(CliTerminal.Failed, read.Terminal);
        Assert.Equal(AgentStatus.Failed, ClaudeCodeAgent.TerminalStatus(read.Terminal, 1, true));

        // Et le résultat construit à partir de là n'ouvre AUCUN droit de rejeu.
        var run = new AgentRunResult(AgentStatus.Failed, read.Text, "erreur CLI", read.Calls,
                                     read.Terminal, 1);
        Assert.True(run.HasEffectAtRisk);
        Assert.Equal(ExecutionEvidence.CompletedSucceeded, run.Evidence);
        Assert.False(ActionService.ShouldRetryStandalone(run));
    }
}
