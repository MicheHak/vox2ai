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
    private const string Outil = "mcp__claude_ai_Linear__list_issues";
    private const string Autre = "mcp__claude_ai_Linear__list_teams";

    private static string Flux(params string[] lignes) => string.Join("\n", lignes);

    private const string Init = """{"type":"system","subtype":"init","tools":["ToolSearch"]}""";

    // Concaténation plutôt qu'un littéral brut interpolé : les accolades finales du JSON
    // collent au délimiteur et le compilateur ne sait plus les départager (CS9007).
    private static string Usage(string id, string outil)
        => "{\"type\":\"assistant\",\"message\":{\"content\":[{\"type\":\"tool_use\",\"id\":\""
           + id + "\",\"name\":\"" + outil + "\",\"input\":{}}]}}";

    private static string Retour(string id, bool echec)
        => "{\"type\":\"user\",\"message\":{\"content\":[{\"type\":\"tool_result\",\"tool_use_id\":\""
           + id + "\"" + (echec ? ",\"is_error\":true" : "") + ",\"content\":\"x\"}]}}";

    private const string Fin = """{"type":"result","subtype":"success","num_turns":3,"result":"C'est fait."}""";

    private static HashSet<string> Attendus(params string[] n)
        => new(n.Append(ClaudeCodeAgent.SchemaLoader), StringComparer.Ordinal);

    // ─── Contrat 1 : pas de défaut optimiste ───

    /// <summary>LE constat AST-06. Sans le correctif ce flux rendait un appel
    /// <c>Failed = false</c>, que `VerifyOutcome` lisait comme un succès.</summary>
    [Fact]
    public void Un_tool_use_sans_tool_result_reste_indetermine()
    {
        var lu = ClaudeCodeAgent.ReadStream(Flux(Init, Usage("t1", Outil), Fin), Attendus(Outil));

        var appel = Assert.Single(lu.Calls);
        Assert.Equal(ToolOutcome.Pending, appel.Outcome);
        Assert.NotEqual(ToolOutcome.Succeeded, appel.Outcome);
        Assert.Equal("C'est fait.", lu.Text);   // le CLI a bel et bien rendu du texte
    }

    /// <summary>Un `tool_use` sans identifiant lisible ne pourra jamais être rattaché :
    /// il reste indéterminé, et un résultat quelconque ne l'adopte pas.</summary>
    [Fact]
    public void Un_appel_sans_identifiant_ne_peut_jamais_etre_resolu()
    {
        var sansId = "{\"type\":\"assistant\",\"message\":{\"content\":[{\"type\":\"tool_use\","
                     + "\"name\":\"" + Outil + "\",\"input\":{}}]}}";

        var lu = ClaudeCodeAgent.ReadStream(Flux(Init, sansId, Retour("t1", echec: false), Fin),
                                            Attendus(Outil));

        var appel = Assert.Single(lu.Calls);
        Assert.Equal("", appel.Id);
        Assert.Equal(ToolOutcome.Pending, appel.Outcome);
        Assert.Equal(1, lu.IgnoredResults);
    }

    // ─── Contrat 2 : rattachement à l'identifiant EXACT ───

    [Fact]
    public void Un_resultat_se_rattache_a_l_identifiant_exact()
    {
        var flux = Flux(Init, Usage("t1", Outil), Usage("t2", Autre),
                        Retour("t2", echec: true), Retour("t1", echec: false), Fin);

        var lu = ClaudeCodeAgent.ReadStream(flux, Attendus(Outil, Autre));

        Assert.Equal(2, lu.Calls.Count);
        Assert.Equal(ToolOutcome.Succeeded, lu.Calls[0].Outcome);   // t1, résolu EN DERNIER
        Assert.Equal(ToolOutcome.Failed, lu.Calls[1].Outcome);      // t2, résolu en premier
        Assert.Equal(0, lu.IgnoredResults);
    }

    /// <summary>Un résultat d'un identifiant inconnu est ÉCARTÉ — jamais appliqué au
    /// dernier appel vu, ce qui ferait porter à un outil l'échec d'un autre.</summary>
    [Fact]
    public void Un_resultat_d_identifiant_inconnu_est_ecarte()
    {
        var flux = Flux(Init, Usage("t1", Outil), Retour("zz", echec: true), Fin);

        var lu = ClaudeCodeAgent.ReadStream(flux, Attendus(Outil));

        Assert.Equal(ToolOutcome.Pending, Assert.Single(lu.Calls).Outcome);
        Assert.Equal(1, lu.IgnoredResults);
    }

    // ─── Contrat 3 : hors ordre et identifiants dupliqués ───

    /// <summary>Le PREMIER `tool_use` qui porte un identifiant le possède : un second
    /// appel qui le réutilise reste indéterminé plutôt que d'hériter du verdict de son
    /// homonyme.</summary>
    [Fact]
    public void Un_identifiant_duplique_ne_transmet_pas_son_verdict()
    {
        var flux = Flux(Init, Usage("t1", Outil), Usage("t1", Outil),
                        Retour("t1", echec: false), Fin);

        var lu = ClaudeCodeAgent.ReadStream(flux, Attendus(Outil));

        Assert.Equal(2, lu.Calls.Count);
        Assert.Equal(ToolOutcome.Succeeded, lu.Calls[0].Outcome);
        Assert.Equal(ToolOutcome.Pending, lu.Calls[1].Outcome);
    }

    /// <summary>Un second résultat pour un appel déjà résolu NE RÉTROGRADE PAS son issue :
    /// le premier fait foi, le suivant est compté.</summary>
    [Fact]
    public void Un_second_resultat_ne_retrograde_pas_une_issue_terminale()
    {
        var flux = Flux(Init, Usage("t1", Outil),
                        Retour("t1", echec: false), Retour("t1", echec: true), Fin);

        var lu = ClaudeCodeAgent.ReadStream(flux, Attendus(Outil));

        Assert.Equal(ToolOutcome.Succeeded, Assert.Single(lu.Calls).Outcome);
        Assert.Equal(1, lu.IgnoredResults);
    }

    // ─── Contrat 6 : valider la forme AVANT de lire, et borner les nombres ───

    /// <summary>`TryGetProperty` n'est pas un « try » : il JETTE sur un élément qui n'est
    /// pas un objet. Un `message` textuel faisait donc remonter une exception de tout
    /// `ReadStream`, et l'appel entier se perdait en « échec inattendu ».</summary>
    [Fact]
    public void Un_message_qui_n_est_pas_un_objet_ne_fait_pas_tomber_la_lecture()
    {
        var flux = Flux(Init,
                        """{"type":"assistant","message":"texte au lieu d'un objet"}""",
                        """{"type":"user","message":[1,2,3]}""",
                        Usage("t1", Outil), Retour("t1", echec: false), Fin);

        var lu = ClaudeCodeAgent.ReadStream(flux, Attendus(Outil));

        Assert.Null(lu.Blocked);
        Assert.Equal(ToolOutcome.Succeeded, Assert.Single(lu.Calls).Outcome);
    }

    /// <summary>`GetInt32` jette sur un nombre hors bornes, et `num_turns` vient d'un
    /// processus tiers. Un compte illisible ou négatif vaut 0 — c'est un chiffre de
    /// journal, il ne décide de rien.</summary>
    [Theory]
    [InlineData("999999999999999999999")]
    [InlineData("-4")]
    [InlineData("\"trois\"")]
    public void Un_nombre_de_tours_hors_bornes_ne_fait_pas_tomber_la_lecture(string tours)
    {
        var fin = "{\"type\":\"result\",\"subtype\":\"success\",\"num_turns\":" + tours
                  + ",\"result\":\"ok\"}";

        var lu = ClaudeCodeAgent.ReadStream(Flux(Init, fin), Attendus());

        Assert.Equal(0, lu.Turns);
        Assert.Equal("ok", lu.Text);
    }

    // ─── Contrat 4 : le statut terminal du CLI ───

    [Theory]
    [InlineData("""{"type":"result","subtype":"success","result":"ok"}""", CliTerminal.Succeeded)]
    [InlineData("""{"type":"result","subtype":"error_during_execution","result":"ok"}""", CliTerminal.Failed)]
    [InlineData("""{"type":"result","subtype":"success","is_error":true,"result":"ok"}""", CliTerminal.Failed)]
    [InlineData("""{"type":"result","result":"ok"}""", CliTerminal.Unknown)]
    public void Le_terminal_du_CLI_est_retenu(string fin, CliTerminal attendu)
        => Assert.Equal(attendu, ClaudeCodeAgent.ReadStream(Flux(Init, fin), Attendus()).Terminal);

    /// <summary>Flux tronqué : aucun événement `result`. Le terminal est ABSENT — pas
    /// « réussi par défaut ».</summary>
    [Fact]
    public void Un_flux_tronque_laisse_le_terminal_absent()
    {
        var lu = ClaudeCodeAgent.ReadStream(Flux(Init, Usage("t1", Outil)), Attendus(Outil));

        Assert.Equal(CliTerminal.Absent, lu.Terminal);
        Assert.Equal(ToolOutcome.Pending, Assert.Single(lu.Calls).Outcome);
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
        CliTerminal terminal, int code, bool texte, AgentStatus attendu)
        => Assert.Equal(attendu, ClaudeCodeAgent.TerminalStatus(terminal, code, texte));

    // ─── Contrat 5 : un effet acquis n'est pas « rien n'a eu lieu » ───

    /// <summary>Un outil qui réussit PUIS un CLI qui se termine en erreur : l'effet est
    /// acquis chez le tiers. Le rejouer le doublerait (AST-03).</summary>
    [Fact]
    public void Un_succes_d_outil_survit_a_une_erreur_du_CLI()
    {
        var flux = Flux(Init, Usage("t1", Outil), Retour("t1", echec: false),
                        """{"type":"result","subtype":"error_during_execution","result":"plantage"}""");

        var lu = ClaudeCodeAgent.ReadStream(flux, Attendus(Outil));

        Assert.Equal(ToolOutcome.Succeeded, Assert.Single(lu.Calls).Outcome);
        Assert.Equal(CliTerminal.Failed, lu.Terminal);
        Assert.Equal(AgentStatus.Failed, ClaudeCodeAgent.TerminalStatus(lu.Terminal, 1, true));

        // Et le résultat construit à partir de là n'ouvre AUCUN droit de rejeu.
        var run = new AgentRunResult(AgentStatus.Failed, lu.Text, "erreur CLI", lu.Calls,
                                     lu.Terminal, 1);
        Assert.True(run.HasEffectAtRisk);
        Assert.Equal(ExecutionEvidence.CompletedSucceeded, run.Evidence);
        Assert.False(ActionService.ShouldRetryStandalone(run));
    }
}
