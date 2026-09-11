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

    // §7.14.9 (révision AST-06) : un appel d'outil ne se FABRIQUE plus avec un booléen
    // dont `false` voudrait dire « ça a marché ». Chaque montage nomme son issue, et
    // l'issue « on ne sait pas » (`Pending`) a désormais un nom — c'est tout l'objet du
    // constat. Ces deux fabriques existent pour que la migration ne recrée pas le défaut
    // sous un autre nom : aucun `new AgentToolCall(...)` sans issue explicite ici.
    private static AgentToolCall Reussi(string id, string outil, string args)
        => new(id, outil, args, ToolOutcome.Succeeded);

    private static AgentToolCall Echoue(string id, string args)
        => new(id, Outil, args, ToolOutcome.Failed);

    // ─── VerifyOutcome : « le CLI a rendu du texte » ≠ « l'opération a eu lieu » ───

    [Fact]
    public void Un_outil_jamais_appele_rend_ToolFailed()
    {
        // Le modèle a « répondu » sans jamais appeler l'outil confirmé — Annexe D 103.
        var run = new AgentRunResult(AgentStatus.Ok, "ACTION EXÉCUTÉE.",
            Calls: new[] { Reussi("t1", "mcp__claude_ai_Linear__list_issues", "{}") });

        var res = NewService().VerifyOutcome(run, Proposal("""{"title":"a"}"""));

        Assert.Equal(AgentStatus.ToolFailed, res.Status);
    }

    [Fact]
    public void Tous_les_appels_en_erreur_rendent_ToolFailed()
    {
        var run = new AgentRunResult(AgentStatus.Ok, "C'est fait.",
            Calls: new[]
            {
                Echoue("t1", """{"title":"a"}"""),
                Echoue("t2", """{"title":"a"}"""),
            });

        var res = NewService().VerifyOutcome(run, Proposal("""{"title":"a"}"""));

        Assert.Equal(AgentStatus.ToolFailed, res.Status);
    }

    // ─── §7.14.9, contrat 7 (AST-06) : l'incertitude ne se moyenne pas ───

    /// <summary>LE défaut d'AST-06 : un `tool_use` émis, un texte final, et aucun
    /// `tool_result` — flux tronqué, processus tué, plafond de sortie atteint. L'ancien
    /// `Failed = false` en faisait un succès et la bulle disait « ACTION EXÉCUTÉE ».
    /// Rouge sans le correctif : le statut y valait <c>Ok</c>.</summary>
    [Fact]
    public void Un_appel_sans_resultat_ne_vaut_jamais_action_executee()
    {
        var run = new AgentRunResult(AgentStatus.Ok, "J'ai créé le ticket.",
            Calls: new[] { new AgentToolCall("t1", Outil, """{"title":"a"}""") });

        var res = NewService().VerifyOutcome(run, Proposal("""{"title":"a"}"""));

        Assert.Equal(AgentStatus.ToolUnknown, res.Status);
        Assert.NotEqual(AgentStatus.Ok, res.Status);
        Assert.Equal("J'ai créé le ticket.", res.Text);   // le compte rendu reste utile
    }

    /// <summary>Contrat 7 — deux appels dont un indéterminé : le succès de l'autre ne
    /// « moyenne » pas l'ensemble en « exécutée ».</summary>
    [Fact]
    public void Deux_appels_dont_un_pending_ne_concluent_pas_globalement()
    {
        var run = new AgentRunResult(AgentStatus.Ok, "C'est fait.",
            Calls: new[]
            {
                Reussi("t1", Outil, """{"title":"a"}"""),
                new AgentToolCall("t2", Outil, """{"title":"a"}"""),
            });

        var res = NewService().VerifyOutcome(run, Proposal("""{"title":"a"}"""));

        Assert.Equal(AgentStatus.ToolUnknown, res.Status);
    }

    /// <summary>Un effet ACQUIS ou INDÉTERMINÉ ferme le droit de retenter (contrat 5) :
    /// c'est ce raisonnement-là qui rejouerait une opération déjà passée (AST-03).</summary>
    [Fact]
    public void Un_effet_acquis_ou_indetermine_interdit_le_rejeu()
    {
        var acquis = new AgentRunResult(AgentStatus.Failed, "", "erreur CLI",
            new[] { Reussi("t1", Outil, "{}") });
        var indetermine = new AgentRunResult(AgentStatus.Failed, "", "erreur CLI",
            new[] { new AgentToolCall("t1", Outil, "{}") });
        var rienAcquis = new AgentRunResult(AgentStatus.Failed, "", "erreur CLI",
            new[] { Echoue("t1", "{}") });

        Assert.False(acquis.IsRetryableFailure);
        Assert.False(indetermine.IsRetryableFailure);
        Assert.True(rienAcquis.IsRetryableFailure);       // rien n'a eu lieu : on peut retenter
    }

    [Fact]
    public void Un_seul_appel_reussi_suffit_le_statut_reste_Ok()
    {
        // Un échec PUIS un succès : l'opération a bien eu lieu (§7.14.9).
        var run = new AgentRunResult(AgentStatus.Ok, "C'est fait.",
            Calls: new[]
            {
                Echoue("t1", """{"title":"a"}"""),
                Reussi("t2", Outil, """{"title":"a"}"""),
            });

        var res = NewService().VerifyOutcome(run, Proposal("""{"title":"a"}"""));

        Assert.Equal(AgentStatus.Ok, res.Status);
    }

    // ─── §7.14.9, contrat 5 : le verdict d'outil PRIME sur le verdict terminal ───
    //
    // Retouche d'examen (AST-06) : `TerminalStatus` fait désormais sortir en `Failed` un
    // CLI mal terminé (`error_max_turns`, code ≠ 0). Tant que le verdict d'outil n'était
    // appliqué qu'aux runs `IsOk`, une exécution dont l'outil avait RÉUSSI ressortait
    // `Failed` — et la bulle, sur `!IsOk`, garde la proposition et le bouton « Exécuter »
    // (`RestoreAfterAi`). On invitait donc à rejouer une opération déjà passée chez le
    // tiers : le doublon même qu'interdisent les contrats 5 et 7.

    /// <summary>Le run en échec CLI qui porte un effet acquis DOIT passer par le verdict.
    /// Celui qui n'a rien à risque ne le doit pas : rien n'a eu lieu, la reprise reste
    /// légitime.</summary>
    [Fact]
    public void Seul_un_run_portant_un_effet_a_risque_passe_par_le_verdict()
    {
        var acquis = new AgentRunResult(AgentStatus.Failed, "", "L'agent s'est terminé en erreur.",
            new[] { Reussi("t1", Outil, "{}") });
        var indetermine = new AgentRunResult(AgentStatus.Failed, "", "L'agent s'est terminé en erreur.",
            new[] { new AgentToolCall("t1", Outil, "{}") });
        var rienAcquis = new AgentRunResult(AgentStatus.Failed, "", "L'agent s'est terminé en erreur.",
            new[] { Echoue("t1", "{}") });
        var refus = AgentRunResult.Fail(AgentStatus.Blocked, "Outil inattendu.");

        Assert.True(ActionService.NeedsOutcomeVerdict(acquis));
        Assert.True(ActionService.NeedsOutcomeVerdict(indetermine));
        Assert.False(ActionService.NeedsOutcomeVerdict(rienAcquis));
        Assert.False(ActionService.NeedsOutcomeVerdict(refus));
    }

    /// <summary>Rouge avant la retouche : `FinalVerdict` rendait le run tel quel, donc
    /// `Failed` — statut qui laisse la bulle réoffrir « Exécuter » sur un effet ACQUIS.
    /// Le message du CLI, lui, doit survivre : il dit une chose vraie.</summary>
    [Fact]
    public void Un_outil_reussi_malgre_une_fin_anormale_ferme_la_proposition()
    {
        var run = new AgentRunResult(AgentStatus.Failed, "J'ai créé le ticket.",
            "L'agent s'est terminé en erreur.",
            new[] { Reussi("t1", Outil, """{"title":"a"}""") },
            CliTerminal.Failed, 1);

        var res = NewService().FinalVerdict(run, Proposal("""{"title":"a"}"""));

        Assert.Equal(AgentStatus.Ok, res.Status);
        Assert.True(res.ClosesProposal);
        Assert.Contains("L'agent s'est terminé en erreur.", res.Message ?? "");
        Assert.Equal("J'ai créé le ticket.", res.Text);     // le compte rendu reste
    }

    /// <summary>Même chemin, issue INDÉTERMINÉE : le CLI a mal fini et l'appel n'a jamais
    /// reçu son résultat. Ni « exécutée » ni « à refaire » — mais la proposition se ferme,
    /// car l'effet a pu avoir lieu (contrat 7).</summary>
    [Fact]
    public void Un_appel_pending_dans_un_run_en_echec_ne_laisse_aucune_reprise()
    {
        var run = new AgentRunResult(AgentStatus.Failed, "J'ai tenté la création.",
            "L'agent s'est terminé en erreur.",
            new[] { new AgentToolCall("t1", Outil, """{"title":"a"}""") },
            CliTerminal.Failed, 1);

        var res = NewService().FinalVerdict(run, Proposal("""{"title":"a"}"""));

        Assert.Equal(AgentStatus.ToolUnknown, res.Status);
        Assert.True(res.ClosesProposal);
    }

    /// <summary>Le pendant : rien à risque, la reprise RESTE offerte — la retouche ne doit
    /// pas fermer la proposition sur un échec où il ne s'est rien passé.</summary>
    [Fact]
    public void Un_echec_sans_effet_a_risque_laisse_la_reprise_offerte()
    {
        var run = new AgentRunResult(AgentStatus.Failed, "", "L'agent s'est terminé en erreur.",
            new[] { Echoue("t1", """{"title":"a"}""") },
            CliTerminal.Failed, 1);

        var res = NewService().FinalVerdict(run, Proposal("""{"title":"a"}"""));

        Assert.Equal(AgentStatus.Failed, res.Status);
        Assert.False(res.ClosesProposal);
    }

    /// <summary>§13 + contrat 5 : les deux avertissements coexistent — celui du CLI et
    /// celui de la divergence d'arguments. Aucun n'écrase l'autre.</summary>
    [Fact]
    public void Une_divergence_ne_chasse_pas_le_message_du_CLI()
    {
        var run = new AgentRunResult(AgentStatus.Failed, "C'est fait.",
            "L'agent s'est terminé en erreur.",
            new[] { Reussi("t1", Outil, """{"title":"b"}""") },
            CliTerminal.Failed, 1);

        var res = NewService().FinalVerdict(run, Proposal("""{"title":"a"}"""));

        Assert.Equal(AgentStatus.Ok, res.Status);
        Assert.Contains("L'agent s'est terminé en erreur.", res.Message ?? "");
        Assert.Contains("title", res.Message ?? "");
    }

    /// <summary>La fonction pure d'assemblage : le premier message dit l'essentiel (ne pas
    /// relancer), les deux autres sont conservés s'ils existent.</summary>
    [Fact]
    public void L_avis_d_effet_acquis_conserve_ce_qu_on_lui_donne()
    {
        var seul = ActionService.EffectAcquiredNotice(null, null);
        var deux = ActionService.EffectAcquiredNotice("erreur CLI", "  ");
        var trois = ActionService.EffectAcquiredNotice("erreur CLI", "divergence");

        Assert.Contains("ne la relancez pas", seul);
        Assert.DoesNotContain("erreur CLI", seul);
        Assert.Contains("erreur CLI", deux);
        Assert.DoesNotContain("divergence", deux);         // une chaîne blanche n'est pas un message
        Assert.Contains("erreur CLI", trois);
        Assert.Contains("divergence", trois);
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
