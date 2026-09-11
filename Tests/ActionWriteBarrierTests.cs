// Tests/ActionWriteBarrierTests.cs — l'écriture MCP est INDISPONIBLE
// (§7.14.5, RÉVISION audit Astra, constat AST-02 ; Annexe D 180 (d)).
//
// Le défaut corrigé : VoxLocal ne parle pas MCP, c'est le MODÈLE qui compose l'appel de
// l'appel 2. L'allowlist ne garantissait donc ni les arguments, ni l'unicité de l'appel —
// l'utilisateur confirmait T avec les arguments A, et rien n'empêchait T avec B, T deux
// fois, ou une seconde opération différente. L'épinglage rendait la divergence visible
// APRÈS, sur un effet acquis chez un tiers. Une barrière qui constate n'est pas une
// barrière : la fonction est retirée, avec une explication produit.
//
// Ce qui est prouvé ici : le CLASSEMENT lecture/écriture (fonction pure), le REFUS de
// proposition et le refus d'exécution sur le chemin RÉEL de l'appel 2 — avec pour seul
// double le lanceur de processus. Aucun CLI, aucun réseau, aucun micro.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using VoxLocal.Models;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class ActionWriteBarrierTests
{
    private const string Ecrire = "mcp__claude_ai_Linear__save_issue";
    private const string Lire = "mcp__claude_ai_Linear__list_issues";

    /// <summary>Un service dont les réglages vivent dans un dossier JETABLE : le
    /// `settings.json` de l'utilisateur n'est ni lu ni écrit (§9.7).</summary>
    private static ActionService Service(out SettingsService settings)
    {
        var log = TestLog.Create();
        var dir = Path.Combine(Path.GetTempPath(), "voxlocal-ast02-" + Guid.NewGuid().ToString("N"));
        settings = new SettingsService(log, dir);
        settings.Current.Actions.Servers.Add(new McpServerPermissions
        {
            Name = "claude.ai Linear",
            KnownTools = { new McpKnownTool { Name = Ecrire }, new McpKnownTool { Name = Lire } },
            ReadTools = { Lire },
            WriteTools = { Ecrire },
        });
        return new ActionService(log, settings, new ClaudeCodeAgent(log));
    }

    /// <summary>Le lanceur bouchonné : il COMPTE les départs. Un seul suffit à faire
    /// échouer le test — c'est exactement ce qui partirait chez le tiers.</summary>
    private sealed class Lanceur
    {
        public List<AgentCall> Appels { get; } = new();

        public Task<AgentRunResult> RunAsync(AgentCall call, CancellationToken ct)
        {
            Appels.Add(call);
            return Task.FromResult(AgentRunResult.Fail(AgentStatus.Failed, "ne devrait jamais servir"));
        }
    }

    // ───────────────────────── le classement, fonction pure ─────────────────────────

    [Fact]
    public void Le_classement_distingue_lecture_ecriture_et_rien()
    {
        var serveurs = new List<McpServerPermissions>
        {
            new() { Name = "Linear", ReadTools = { Lire }, WriteTools = { Ecrire } },
        };

        Assert.Equal(McpToolAccess.Read, ActionService.ClassifyTool(Lire, serveurs));
        Assert.Equal(McpToolAccess.Write, ActionService.ClassifyTool(Ecrire, serveurs));
        Assert.Equal(McpToolAccess.None, ActionService.ClassifyTool("mcp__x__y", serveurs));
        Assert.Equal(McpToolAccess.None, ActionService.ClassifyTool(null, serveurs));
        Assert.Equal(McpToolAccess.None, ActionService.ClassifyTool(Ecrire, null));
    }

    [Fact]
    public void Le_plus_restrictif_gagne_quand_deux_serveurs_se_contredisent()
    {
        // `settings.json` est en clair : deux serveurs peuvent porter le même nom d'outil
        // avec des droits différents. On ne déduit JAMAIS un droit d'un désaccord.
        var serveurs = new List<McpServerPermissions>
        {
            new() { Name = "A", ReadTools = { Ecrire } },
            new() { Name = "B", WriteTools = { Ecrire } },
        };

        Assert.Equal(McpToolAccess.Write, ActionService.ClassifyTool(Ecrire, serveurs));
        // Et dans l'autre ordre de lecture des serveurs : le verdict ne dépend pas du rang.
        serveurs.Reverse();
        Assert.Equal(McpToolAccess.Write, ActionService.ClassifyTool(Ecrire, serveurs));
    }

    [Fact]
    public void Un_droit_d_ecriture_seul_ne_rend_plus_la_fonctionnalite_utilisable()
    {
        // §7.14.1, révision AST-02 : un bouton « Agir » qui ne peut rien produire est pire
        // qu'absent. Seule la LECTURE ouvre encore un parcours.
        var ecritureSeule = new List<McpServerPermissions> { new() { Name = "A", WriteTools = { Ecrire } } };
        var lecture = new List<McpServerPermissions> { new() { Name = "A", ReadTools = { Lire } } };

        Assert.False(ActionService.HasUsableTools(ecritureSeule));
        Assert.True(ActionService.HasUsableTools(lecture));
        Assert.False(ActionService.HasUsableTools(new List<McpServerPermissions>()));
        Assert.False(ActionService.HasUsableTools(null));
    }

    // ───────────────────────── le refus, fonction pure ─────────────────────────

    [Fact]
    public void Une_proposition_d_ecriture_est_ramenee_a_une_reponse_avec_une_explication_produit()
    {
        var refus = ActionService.RefuseToolProposal("Créer un ticket", Ecrire, McpToolAccess.Write);

        Assert.NotNull(refus);
        Assert.Equal(AgentStatus.Ok, refus!.Status);          // ce n'est pas une panne
        Assert.NotNull(refus.Proposal);
        Assert.Null(refus.Proposal!.Tool);                    // plus rien à confirmer…
        Assert.False(refus.Proposal.NeedsConfirmation);       // …donc pas de bouton « Exécuter »
        Assert.Equal("Créer un ticket", refus.Proposal.Summary);

        // Une EXPLICATION produit, pas un message d'erreur technique.
        Assert.Contains("indisponible", refus.Message!, StringComparison.Ordinal);
        Assert.Contains("lecture reste", refus.Message!, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Exception", refus.Message!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Une_proposition_sans_outil_n_est_pas_refusee()
    {
        // La lecture PASSE INCHANGÉE : une réponse reste une réponse.
        Assert.Null(ActionService.RefuseToolProposal("Voici les trois tickets ouverts", null, McpToolAccess.None));
    }

    [Fact]
    public void Le_refus_d_execution_est_un_blocage_avant_tout_depart()
    {
        // « Blocked » et non « Failed » : rien n'est cassé, l'opération est REFUSÉE. On
        // n'assertit pas ici la preuve d'exécution — ce statut couvre AUSSI la garde
        // d'invocation, qui peut survenir après un lancement (§7.14.9) : elle reste donc
        // prudemment indéterminée. La preuve d'absence de départ, c'est le compteur du
        // lanceur, plus bas.
        var refusEcriture = ActionService.DenyExecution(Ecrire, McpToolAccess.Write);
        Assert.Equal(AgentStatus.Blocked, refusEcriture.Status);
        Assert.Empty(refusEcriture.ToolCalls);
        Assert.Contains("indisponible", refusEcriture.Message!, StringComparison.Ordinal);

        // Un outil non autorisé garde son propre message : l'utilisateur n'a pas à lire
        // une explication d'écriture pour un droit qu'il n'a jamais donné.
        var refusInconnu = ActionService.DenyExecution(Lire, McpToolAccess.Read);
        Assert.Equal(AgentStatus.Blocked, refusInconnu.Status);
        Assert.DoesNotContain("indisponible", refusInconnu.Message!, StringComparison.Ordinal);

        Assert.Equal(AgentStatus.Failed, ActionService.DenyExecution(null, McpToolAccess.None).Status);
    }

    [Fact]
    public void L_ecriture_mcp_est_declaree_indisponible()
    {
        // La décision produit, en un seul point (§7.14.5). Si elle rouvre un jour, ce test
        // tombe et impose de relire la barrière — c'est le but.
        Assert.False(ActionService.McpWriteAvailable);
    }

    // ───────────────── la barrière sur le chemin réel de l'appel 2 ─────────────────

    [Fact]
    public async Task Un_outil_d_ecriture_confirme_n_atteint_jamais_l_execution()
    {
        var service = Service(out _);
        var lanceur = new Lanceur();
        var proposition = new ActionProposal("Créer un ticket", Ecrire, "Linear", """{"title":"a"}""");

        var resultat = await service.ExecuteAsync(proposition, "s-1", lanceur.RunAsync, CancellationToken.None);

        // LE point du constat : zéro départ. Pas « un départ annulé après coup », zéro.
        Assert.Empty(lanceur.Appels);
        Assert.Equal(AgentStatus.Blocked, resultat.Status);
        Assert.Empty(resultat.ToolCalls);
        Assert.Contains("indisponible", resultat.Message!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Deux_confirmations_du_meme_outil_ne_donnent_toujours_aucun_depart()
    {
        // Le modèle pouvait appeler deux fois l'outil confirmé ; l'utilisateur peut aussi
        // cliquer deux fois. Dans les deux cas, l'effet possible est le même : aucun.
        var service = Service(out _);
        var lanceur = new Lanceur();
        var proposition = new ActionProposal("Créer un ticket", Ecrire, "Linear", """{"title":"a"}""");

        await service.ExecuteAsync(proposition, "s-1", lanceur.RunAsync, CancellationToken.None);
        await service.ExecuteAsync(proposition, "s-1", lanceur.RunAsync, CancellationToken.None);

        Assert.Empty(lanceur.Appels);
    }

    [Fact]
    public async Task Un_outil_de_lecture_confirme_ne_part_pas_davantage()
    {
        // L'appel 2 n'existe plus, quel que soit le classement : la lecture, elle, se fait
        // à l'appel 1, dans l'allowlist — jamais par une confirmation.
        var service = Service(out _);
        var lanceur = new Lanceur();

        var resultat = await service.ExecuteAsync(
            new ActionProposal("Lister les tickets", Lire, "Linear", null),
            "s-1", lanceur.RunAsync, CancellationToken.None);

        Assert.Empty(lanceur.Appels);
        Assert.Equal(AgentStatus.Blocked, resultat.Status);
    }

    [Fact]
    public void L_allowlist_de_lecture_reste_entiere()
    {
        // « La lecture reste » : l'appel 1 garde ses outils, la révision ne les touche pas.
        var service = Service(out _);

        var allowlist = service.ReadAllowlist();

        Assert.Contains(Lire, allowlist);
        Assert.DoesNotContain(Ecrire, allowlist);
    }

    [Fact]
    public void Un_nom_conteste_par_deux_serveurs_n_entre_pas_dans_l_allowlist_de_lecture()
    {
        // La MÊME règle que `ClassifyTool` : l'écriture l'emporte. Sans ce filtre, un nom
        // marqué « Lecture » sur un serveur et « Écriture » sur un autre repartait dans
        // l'allowlist de l'appel 1 — donc appelable par le modèle SANS proposition ni
        // confirmation, sans croiser ni le refus de proposition ni la barrière d'exécution.
        var service = Service(out var settings);
        settings.Current.Actions.Servers.Add(new McpServerPermissions
        {
            Name = "Un autre serveur, qui croit cet outil inoffensif",
            KnownTools = { new McpKnownTool { Name = Ecrire } },
            ReadTools = { Ecrire },
        });

        var allowlist = service.ReadAllowlist();

        Assert.Equal(McpToolAccess.Write, ActionService.ClassifyTool(Ecrire, settings.Current.Actions.Servers));
        Assert.DoesNotContain(Ecrire, allowlist);
        Assert.Contains(Lire, allowlist);   // la lecture non contestée, elle, reste
    }
}
