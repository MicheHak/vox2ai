// Tests/ActionOutcomeTests.cs — « L'opération a-t-elle eu lieu ? » (§7.14.9), lot F (F3).
//
// Pourquoi ces tests existent : `VerifyOutcome` + `DivergingFields` + `JsonEquivalent`
// portent DEUX verdicts vécus au premier passage réel (audit 29/07, O2/T1) —
//   · Annexe D 103 : un appel s'est terminé normalement, la bulle a dit « ACTION
//     EXÉCUTÉE », et AUCUN ticket n'existait (le CLI vide stdout aussi bien pour un échec
//     que pour un succès) ;
//   · Annexe D 101 : « les arguments diffèrent » n'apprend rien — il faut le NOM du champ
//     qui a bougé, jamais sa valeur (§13).
// Ces trois fonctions étaient pures en substance mais `private`, donc zéro test. Elles
// passent `internal` (l'`InternalsVisibleTo` existe) et voici leur filet.
//
// Aucun de ces tests n'atteint le réseau, le micro, ni le CLI Claude Code.
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class ActionOutcomeTests
{
    private static readonly string[] ChampState = ["state"];

    private const string Outil = "mcp__claude_ai_Linear__save_issue";

    /// <summary>Un service jetable : <c>VerifyOutcome</c> ne touche que <c>_log</c>
    /// (aucun réglage, aucun CLI).</summary>
    private static ActionService NewService()
    {
        var log = TestLog.Create();
        return new ActionService(log, new SettingsService(log), new ClaudeCodeAgent(log));
    }

    private static ActionProposal Proposal(string arguments)
        => new("Crée un ticket Linear", Outil, "claude.ai Linear", arguments);

    // ─── VerifyOutcome : « le CLI a rendu du texte » ≠ « l'opération a eu lieu » ───

    [Fact]
    public void Un_outil_jamais_appele_rend_ToolFailed()
    {
        // Le modèle a « répondu » sans jamais appeler l'outil confirmé — Annexe D 103.
        var run = new AgentRunResult(AgentStatus.Ok, "ACTION EXÉCUTÉE.",
            Calls: new[] { new AgentToolCall("mcp__claude_ai_Linear__list_issues", "{}") });

        var res = NewService().VerifyOutcome(run, Proposal("""{"title":"a"}"""));

        Assert.Equal(AgentStatus.ToolFailed, res.Status);
    }

    [Fact]
    public void Tous_les_appels_en_erreur_rendent_ToolFailed()
    {
        var run = new AgentRunResult(AgentStatus.Ok, "C'est fait.",
            Calls: new[]
            {
                new AgentToolCall(Outil, """{"title":"a"}""", Failed: true),
                new AgentToolCall(Outil, """{"title":"a"}""", Failed: true),
            });

        var res = NewService().VerifyOutcome(run, Proposal("""{"title":"a"}"""));

        Assert.Equal(AgentStatus.ToolFailed, res.Status);
    }

    [Fact]
    public void Un_seul_appel_reussi_suffit_le_statut_reste_Ok()
    {
        // Un échec PUIS un succès : l'opération a bien eu lieu (§7.14.9).
        var run = new AgentRunResult(AgentStatus.Ok, "C'est fait.",
            Calls: new[]
            {
                new AgentToolCall(Outil, """{"title":"a"}""", Failed: true),
                new AgentToolCall(Outil, """{"title":"a"}""", Failed: false),
            });

        var res = NewService().VerifyOutcome(run, Proposal("""{"title":"a"}"""));

        Assert.Equal(AgentStatus.Ok, res.Status);
    }

    // ─── DivergingFields / JsonEquivalent : la structure, jamais la valeur ───

    [Fact]
    public void Un_champ_reordonne_n_est_pas_une_divergence()
    {
        // Même contenu, ordre inversé : comparaison STRUCTURELLE ⇒ aucune divergence.
        var champs = ActionService.DivergingFields(
            """{"title":"a","state":"open"}""",
            """{"state":"open","title":"a"}""");

        Assert.Empty(champs);
    }

    [Fact]
    public void Une_valeur_changee_rend_le_nom_du_champ_jamais_sa_valeur()
    {
        var champs = ActionService.DivergingFields(
            """{"title":"a","state":"open"}""",
            """{"title":"a","state":"closed"}""");

        Assert.Equal(ChampState, champs);
        // §13 : le NOM du champ, jamais son contenu (« open »/« closed » sont de la donnée).
        var joint = string.Join(",", champs);
        Assert.DoesNotContain("open", joint);
        Assert.DoesNotContain("closed", joint);
    }

    [Fact]
    public void JsonEquivalent_ignore_l_ordre_et_la_mise_en_forme_pas_le_contenu()
    {
        Assert.True(ActionService.JsonEquivalent(
            """{"a":1,"b":2}""", """{ "b": 2,  "a": 1 }"""));
        Assert.False(ActionService.JsonEquivalent(
            """{"a":1}""", """{"a":2}"""));
    }
}
