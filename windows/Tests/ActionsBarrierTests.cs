// Tests/ActionsBarrierTests.cs — la barrière des actions dictées (§7.14.4), lot 19.
//
// Pourquoi ces tests existent : le calcul des refus a mis la fonctionnalité entière à
// terre DEUX fois de suite — Annexe D 92 (un serveur stdio sans rapport faisait abandonner
// tous les appels) puis Annexe D 93 (la découverte refusait le serveur qu'elle
// découvrait). Les deux fois, rien ne pouvait s'y accrocher : le calcul vivait au milieu
// d'un lancement de processus. Il est extrait en fonction pure, et voici son filet.
//
// Aucun de ces tests n'atteint le réseau, le micro, ni le CLI Claude Code.
using System.Text.Json;
using VoxLocal.Models;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class ActionsBarrierTests
{
    private static readonly string[] VoxlocalTool = ["mcp__voxlocal__ask_user"];

    /// <summary>Le relevé réel de cette machine (§7.14.3), voxlocal exclu comme le fait
    /// <c>ListServersAsync</c>.</summary>
    private static readonly string[] Survey =
    [
        "claude.ai Sentry", "claude.ai Linear", "claude.ai Gmail",
        "claude.ai higgsfield", "google-ads", "keyword-planner",
    ];

    private const string LinearRead = "mcp__claude_ai_Linear__list_issues";
    private const string LinearWrite = "mcp__claude_ai_Linear__save_issue";
    private const string LinearOther = "mcp__claude_ai_Linear__delete_comment";

    private static (List<string> Allowed, List<string> Refused) Lists(
        ClaudeCodeAgent.AgentInvocation plan)
    {
        var args = plan.Args.ToList();
        int a = args.IndexOf("--allowedTools");
        int d = args.IndexOf("--disallowedTools");
        Assert.True(a >= 0 && d > a, "les deux listes doivent être présentes, dans cet ordre");
        return (args[(a + 1)..d], args[(d + 1)..].TakeWhile(x => !x.StartsWith("--", StringComparison.Ordinal)).ToList());
    }

    // ─── Annexe D 93 : la découverte refusait sa propre cible ────────────────

    [Fact]
    public void Decouverte_ne_refuse_pas_le_serveur_qu_elle_decouvre()
    {
        var plan = ClaudeCodeAgent.BuildInvocation(
            new AgentCall("prompt", Array.Empty<string>(), 120, DiscoveryServer: "claude.ai Linear"),
            Survey);

        var (allowed, refused) = Lists(plan);

        // LE défaut d'Annexe D 93, en une assertion.
        Assert.DoesNotContain("mcp__claude_ai_Linear", refused);
        // Les cinq autres serveurs, eux, restent refusés en bloc (Annexe D 92).
        Assert.Contains("mcp__keyword-planner", refused);
        Assert.Contains("mcp__claude_ai_Sentry", refused);
        Assert.Equal(5, plan.DeniedServerCount);
        // Une découverte n'autorise QUE le chargeur de schémas.
        Assert.Equal(new[] { ClaudeCodeAgent.SchemaLoader }, allowed);
    }

    // ─── S5(b) : la découverte durcie refuse les écritures connues de sa cible ──

    [Fact]
    public void La_decouverte_durcie_refuse_les_ecritures_connues_de_la_cible_pas_le_serveur()
    {
        var s = Settings.CreateDefault();
        s.Actions.Servers.Add(new McpServerPermissions
        {
            Name = "claude.ai Linear",
            KnownTools =
            {
                new McpKnownTool { Name = LinearRead },
                new McpKnownTool { Name = LinearWrite },
            },
            ReadTools = { LinearRead },
            WriteTools = { LinearWrite },
        });
        s.Actions.Servers.Add(new McpServerPermissions
        {
            Name = "claude.ai Sentry",
            KnownTools = { new McpKnownTool { Name = "mcp__claude_ai_Sentry__update_issue" } },
            WriteTools = { "mcp__claude_ai_Sentry__update_issue" },   // un AUTRE serveur
        });

        // Le point de vérité : SEULES les écritures connues de la cible — jamais ses
        // lectures, jamais les écritures d'un autre serveur.
        var writes = ActionService.CachedWriteTools(s.Actions.Servers, "claude.ai Linear");
        Assert.Equal(new[] { LinearWrite }, writes.Select(t => t.Name).ToArray());

        // Passées en refus nominal pendant la découverte, la barrière les retire — sans
        // jamais refuser le serveur cible en bloc (Annexe D 93 : la panne totale du lot).
        var plan = ClaudeCodeAgent.BuildInvocation(
            new AgentCall("p", Array.Empty<string>(), 120,
                KnownMcpTools: writes.Select(t => t.Name).ToList(),
                DiscoveryServer: "claude.ai Linear"),
            Survey);
        var (allowed, refused) = Lists(plan);
        Assert.Contains(LinearWrite, refused);
        Assert.DoesNotContain("mcp__claude_ai_Linear", refused);
        Assert.Equal(new[] { ClaudeCodeAgent.SchemaLoader }, allowed);
    }

    [Fact]
    public void Une_redecouverte_ne_perd_pas_l_ecriture_deja_connue()
    {
        // Le refus nominal masque l'écriture de ToolSearch (Annexe D 95) : la découverte
        // ne la rend plus. Sans réinjection, l'appelant l'effacerait du cache ET du droit.
        var fresh = new List<McpKnownTool> { new() { Name = LinearRead, Description = "Lister" } };
        var known = new List<McpKnownTool> { new() { Name = LinearWrite, Description = "Écrire" } };

        var rendered = ActionService.PreserveKnownWrites(fresh, known);

        Assert.Contains(rendered, t => t.Name == LinearRead);
        Assert.Contains(rendered, t => t.Name == LinearWrite);   // survit à la redécouverte

        // Additif et dédupliqué : une écriture déjà rendue par la découverte n'est pas
        // doublée.
        var withoutDuplicate = ActionService.PreserveKnownWrites(
            new List<McpKnownTool> { new() { Name = LinearWrite } }, known);
        Assert.Single(withoutDuplicate);
    }

    // ─── Annexe D 92 : un serveur stdio sans rapport bloquait tout ───────────

    [Fact]
    public void Tout_serveur_sans_outil_autorise_est_refuse_nommement()
    {
        var plan = ClaudeCodeAgent.BuildInvocation(
            new AgentCall("prompt", new[] { LinearRead }, 120), Survey);

        var (_, refused) = Lists(plan);

        Assert.DoesNotContain("mcp__claude_ai_Linear", refused);   // il fournit un outil autorisé
        foreach (var other in new[] { "mcp__claude_ai_Sentry", "mcp__claude_ai_Gmail",
                                      "mcp__claude_ai_higgsfield", "mcp__google-ads",
                                      "mcp__keyword-planner" })
            Assert.Contains(other, refused);
    }

    // ─── Annexe D 94/95 : le refus NOMINAL, seule barrière côté MCP ──────────

    [Fact]
    public void Un_outil_connu_non_autorise_est_refuse_par_son_nom()
    {
        // Le cas qui compte : l'appel 1 ne doit pas pouvoir écrire, et le reçu `init` ne
        // voit PAS les outils MCP (Annexe D 94). Seul le refus nominal l'en empêche.
        var plan = ClaudeCodeAgent.BuildInvocation(
            new AgentCall("prompt", new[] { LinearRead }, 120,
                KnownMcpTools: new[] { LinearRead, LinearWrite, LinearOther }),
            Survey);

        var (allowed, refused) = Lists(plan);

        Assert.Contains(LinearRead, allowed);
        Assert.Contains(LinearWrite, refused);
        Assert.Contains(LinearOther, refused);
        Assert.DoesNotContain(LinearRead, refused);   // un refus l'emporterait sur l'autorisation
        Assert.Equal(2, plan.DeniedToolCount);
    }

    [Fact]
    public void Appel_2_autorise_le_seul_outil_confirme_et_refuse_les_autres()
    {
        var plan = ClaudeCodeAgent.BuildInvocation(
            new AgentCall("prompt", new[] { LinearRead, LinearWrite }, 120,
                KnownMcpTools: new[] { LinearRead, LinearWrite, LinearOther },
                SessionId: "3f2a7c10-9b4d-4e21-8a55-0c1d2e3f4a5b", Resume: true),
            Survey);

        var (allowed, refused) = Lists(plan);

        Assert.Contains(LinearWrite, allowed);
        Assert.Contains(LinearOther, refused);        // pas l'allowlist d'écriture entière
        Assert.Contains("--resume", plan.Args);
        Assert.DoesNotContain("--session-id", plan.Args);
    }

    [Fact]
    public void Un_outil_d_un_serveur_deja_refuse_en_bloc_n_est_pas_renomme()
    {
        // Allonger la ligne de commande sans rien fermer de plus : le serveur entier est
        // déjà refusé.
        var plan = ClaudeCodeAgent.BuildInvocation(
            new AgentCall("prompt", new[] { LinearRead }, 120,
                KnownMcpTools: new[] { LinearWrite, "mcp__claude_ai_Sentry__update_issue" }),
            Survey);

        var (_, refused) = Lists(plan);

        Assert.Contains("mcp__claude_ai_Sentry", refused);
        Assert.DoesNotContain("mcp__claude_ai_Sentry__update_issue", refused);
        Assert.Contains(LinearWrite, refused);       // Linear, lui, n'est pas refusé en bloc
    }

    // ─── Annexe D 97 : --json-schema ajoute StructuredOutput au reçu ─────────

    [Fact]
    public void Le_schema_json_ajoute_StructuredOutput_au_recu_et_lui_seul()
    {
        var without = ClaudeCodeAgent.BuildInvocation(
            new AgentCall("prompt", Array.Empty<string>(), 120), Survey);
        var with = ClaudeCodeAgent.BuildInvocation(
            new AgentCall("prompt", Array.Empty<string>(), 120, JsonSchema: """{"type":"object"}"""), Survey);

        // Sans le drapeau, l'attendre masquerait un ajout futur du CLI.
        Assert.DoesNotContain(ClaudeCodeAgent.StructuredOutputTool, without.Expected);
        Assert.Contains(ClaudeCodeAgent.StructuredOutputTool, with.Expected);
        Assert.Contains("--json-schema", with.Args);
        // Il n'entre PAS dans l'allowlist : c'est le CLI qui l'expose, pas nous.
        Assert.DoesNotContain(ClaudeCodeAgent.StructuredOutputTool, Lists(with).Allowed);
    }

    // ─── §7.14.7, piège 9 : notre propre serveur, jamais ─────────────────────

    [Fact]
    public void Le_serveur_voxlocal_ne_peut_jamais_etre_autorise()
    {
        Assert.False(ClaudeCodeAgent.IsAllowableMcpTool("mcp__voxlocal__ask_user"));
        Assert.False(ClaudeCodeAgent.IsAllowableMcpTool("Bash"));
        Assert.False(ClaudeCodeAgent.IsAllowableMcpTool("mcp__serveur"));
        Assert.False(ClaudeCodeAgent.IsAllowableMcpTool("mcp__x__y; rm -rf /"));
        Assert.True(ClaudeCodeAgent.IsAllowableMcpTool(LinearWrite));

        // Même passé de force, il n'entre dans aucune allowlist.
        var plan = ClaudeCodeAgent.BuildInvocation(
            new AgentCall("p", VoxlocalTool, 120), Survey);
        Assert.DoesNotContain("mcp__voxlocal__ask_user", Lists(plan).Allowed);
    }

    [Fact]
    public void Les_outils_integres_dangereux_sont_toujours_refuses()
    {
        var (_, refused) = Lists(ClaudeCodeAgent.BuildInvocation(
            new AgentCall("p", Array.Empty<string>(), 120), Survey));

        // Pas seulement le disque (Annexe D 90) : le web, la programmation, la délégation.
        foreach (var tool in new[] { "Bash", "PowerShell", "Write", "Edit", "Read",
                                      "Artifact", "CronCreate", "Workflow", "Task",
                                      "WebFetch", "SendMessage", "mcp__voxlocal" })
            Assert.Contains(tool, refused);
    }

    [Fact]
    public void Le_nom_de_serveur_est_normalise_comme_par_Claude_Code()
    {
        Assert.Equal("mcp__claude_ai_Linear", ClaudeCodeAgent.ServerToken("claude.ai Linear"));
        Assert.Equal("mcp__google-ads", ClaudeCodeAgent.ServerToken("google-ads"));
        Assert.Equal("mcp__claude_ai_Linear__", ClaudeCodeAgent.ToolPrefix("claude.ai Linear"));
    }

    // ─── §7.14.5 : ce que la confirmation montre ─────────────────────────────

    [Fact]
    public void Les_arguments_confirmes_sont_rendus_lisibles_et_tronques()
    {
        var proposal = new ActionProposal("Créer un ticket", LinearWrite, "Ticket",
            """{"title":"Corriger l'aura","description":"Une ligne\nsur deux"}""");

        var rendered = proposal.DescribeArguments(maxPerValue: 10);

        Assert.NotNull(rendered);
        Assert.Contains("title : Corriger l", rendered);
        Assert.Contains("…", rendered);                 // tronqué
        Assert.DoesNotContain("\r", rendered);
        // Les retours à la ligne d'une valeur ne cassent pas le rendu ligne-à-ligne.
        Assert.Equal(2, rendered!.Split('\n').Length);
    }

    [Fact]
    public void Une_proposition_sans_outil_n_appelle_aucune_confirmation()
    {
        Assert.False(new ActionProposal("La réponse est 42", null, null).NeedsConfirmation);
        Assert.True(new ActionProposal("Créer", LinearWrite, "T", "{}").NeedsConfirmation);
        Assert.Null(new ActionProposal("R", null, null).DescribeArguments());
        Assert.Null(new ActionProposal("R", LinearWrite, "T", "pas du json").DescribeArguments());
    }

    // ─── §7.14.4 : un refus de sécurité n'est JAMAIS retenté ─────────────────

    [Fact]
    public void Un_refus_de_securite_ou_un_renoncement_ne_sont_pas_retentes()
    {
        // §7.14.9 (révision AST-03) : le repli de l'appel 2 ne s'arme plus sur un STATUT
        // d'échec, mais sur la preuve qu'aucun lancement n'a eu lieu. Un refus de sécurité
        // et un renoncement n'en sont pas — retenter contournerait la barrière.
        Assert.False(ActionService.ShouldRetryStandalone(AgentRunResult.Fail(AgentStatus.Blocked, "x")));
        Assert.False(ActionService.ShouldRetryStandalone(AgentRunResult.Fail(AgentStatus.Cancelled, "x")));
        Assert.False(ActionService.ShouldRetryStandalone(AgentRunResult.Fail(AgentStatus.NotInstalled, "x")));
        Assert.False(ActionService.ShouldRetryStandalone(new AgentRunResult(AgentStatus.Ok, "fait")));

        // Le cas d'Annexe D 96 lui-même, CONSERVÉ : `--resume` sur session inconnue — le
        // CLI s'arrête de lui-même, sans jamais annoncer de session ni rien rendre.
        Assert.True(ActionService.ShouldRetryStandalone(
            new AgentRunResult(AgentStatus.Unreadable, "", "x", ExitCode: 1, Resumed: true)));

        // Et les échecs de CONVERSATION qui l'armaient à tort : le défaut d'AST-03.
        Assert.False(ActionService.ShouldRetryStandalone(
            AgentRunResult.Fail(AgentStatus.TimedOut, "x") with { Resumed = true }));
        Assert.False(ActionService.ShouldRetryStandalone(
            AgentRunResult.Fail(AgentStatus.NoServerList, "x") with { Resumed = true }));
    }

    // ─── §9.9 : assainissement des réglages ─────────────────────────────────

    [Fact]
    public void Un_droit_ne_survit_pas_a_la_disparition_de_l_outil_du_cache()
    {
        var s = Settings.CreateDefault();
        s.Actions.Enabled = true;
        s.Actions.Servers.Add(new McpServerPermissions
        {
            Name = "claude.ai Linear",
            KnownTools = { new McpKnownTool { Name = LinearRead, Description = "Lister" } },
            ReadTools = { LinearRead, "mcp__claude_ai_Linear__disparu" },
            WriteTools = { "mcp__claude_ai_Linear__disparu_aussi" },
        });

        Sanitize(s);

        var server = s.Actions.Find("claude.ai Linear")!;
        Assert.Equal(new[] { LinearRead }, server.ReadTools);
        Assert.Empty(server.WriteTools);
    }

    [Fact]
    public void Lecture_et_ecriture_sont_exclusives_l_ecriture_gagne()
    {
        var s = Settings.CreateDefault();
        s.Actions.Enabled = true;
        s.Actions.Servers.Add(new McpServerPermissions
        {
            Name = "claude.ai Linear",
            KnownTools = { new McpKnownTool { Name = LinearWrite } },
            ReadTools = { LinearWrite },      // un fichier édité à la main
            WriteTools = { LinearWrite },
        });

        Sanitize(s);

        var server = s.Actions.Find("claude.ai Linear")!;
        // Sinon l'outil entrerait dans l'allowlist de l'appel 1, qui doit être en
        // lecture seule.
        Assert.Empty(server.ReadTools);
        Assert.Equal(new[] { LinearWrite }, server.WriteTools);
    }

    [Fact]
    public void L_entree_heritee_de_la_voie_connector_abandonnee_est_retiree()
    {
        var s = Settings.CreateDefault();
        s.Actions.Enabled = true;
        // Ce que `settings.json` portait encore après le commit 9f08846 (Annexe D 83) :
        // un nom qui ne correspondra JAMAIS à « claude.ai Linear ».
        s.Actions.Servers.Add(new McpServerPermissions { Name = "linear" });

        Sanitize(s);

        Assert.Empty(s.Actions.Servers);
        // Plus un seul droit ⇒ plus rien à activer, sinon « Agir » s'afficherait pour
        // échouer au premier clic.
        Assert.False(s.Actions.Enabled);
    }

    // ─── §7.14.9 : « du texte rendu » n'est pas « l'opération a eu lieu » ───

    private static string Stream(params string[] rows) => string.Join("\n", rows);

    private const string Init = """{"type":"system","subtype":"init","tools":["ToolSearch"]}""";

    // Concaténation plutôt qu'un littéral brut interpolé : les accolades finales du JSON
    // collent au délimiteur et le compilateur ne sait plus les départager (CS9007).
    private static string Usage(string id, string tool, string args)
        => "{\"type\":\"assistant\",\"message\":{\"content\":[{\"type\":\"tool_use\",\"id\":\""
           + id + "\",\"name\":\"" + tool + "\",\"input\":" + args + "}]}}";

    private static string ToolResult(string id, bool failure)
        => "{\"type\":\"user\",\"message\":{\"content\":[{\"type\":\"tool_result\",\"tool_use_id\":\""
           + id + "\"" + (failure ? ",\"is_error\":true" : "") + ",\"content\":\"x\"}]}}";

    private const string Finish = """{"type":"result","subtype":"success","num_turns":3,"result":"C'est fait."}""";

    private static HashSet<string> Expected(params string[] n)
        => new(n.Append(ClaudeCodeAgent.SchemaLoader), StringComparer.Ordinal);

    [Fact]
    public void Un_outil_en_erreur_est_releve_comme_tel()
    {
        // Annexe D 103 : le modèle raconte l'échec en prose et le code de sortie reste 0.
        // Seul `is_error` du tool_result dit structurellement que rien n'a eu lieu.
        var feed = Stream(Init, Usage("t1", LinearWrite, """{"title":"x"}"""), ToolResult("t1", failure: true), Finish);

        var read = ClaudeCodeAgent.ReadStream(feed, Expected(LinearWrite));

        Assert.Null(read.Blocked);
        Assert.Equal("C'est fait.", read.Text);          // la prose ment, et on la garde telle quelle
        var call = Assert.Single(read.Calls);
        Assert.Equal(ToolOutcome.Failed, call.Outcome); // le verdict, lui, ne ment pas
    }

    [Fact]
    public void Un_outil_qui_reussit_n_est_pas_marque_en_echec()
    {
        var feed = Stream(Init, Usage("t1", LinearWrite, """{"title":"x"}"""), ToolResult("t1", failure: false), Finish);
        var call = Assert.Single(ClaudeCodeAgent.ReadStream(feed, Expected(LinearWrite)).Calls);
        // §7.14.9 (AST-06) : la preuve est POSITIVE — un `tool_result` reçu sans
        // `is_error`. « Pas marqué en échec » ne prouvait rien, c'était le défaut même.
        Assert.Equal(ToolOutcome.Succeeded, call.Outcome);
        Assert.Equal("t1", call.Id);
        Assert.Equal("""{"title":"x"}""", call.ArgumentsJson);
    }

    [Fact]
    public void La_garde_d_invocation_abandonne_sur_un_outil_hors_allowlist()
    {
        // §7.14.4, règle 6 — le seul contrôle qui voie les outils MCP : ce qui a été
        // APPELÉ, pas ce que le reçu exposait.
        var feed = Stream(Init, Usage("t1", "mcp__claude_ai_Linear__delete_comment", "{}"), ToolResult("t1", false), Finish);

        var read = ClaudeCodeAgent.ReadStream(feed, Expected(LinearRead));

        Assert.NotNull(read.Blocked);
        Assert.Contains("delete_comment", read.Blocked);
        Assert.Empty(read.Text);                          // rien n'est rendu d'un appel abandonné
        Assert.Empty(read.Calls);
    }

    [Fact]
    public void Le_recu_abandonne_sur_un_outil_integre_inattendu()
    {
        var feed = Stream("""{"type":"system","subtype":"init","tools":["ToolSearch","Bash"]}""", Finish);
        var read = ClaudeCodeAgent.ReadStream(feed, Expected());
        Assert.NotNull(read.Blocked);
        Assert.Contains("Bash", read.Blocked);
    }

    // ─── S5(a) : le message dépend du contrôle qui a déclenché (§7.14.7, piège 16) ──

    [Fact]
    public void La_garde_d_invocation_ne_promet_pas_l_annulation_que_le_recu_garantit()
    {
        // Règle 6, *a posteriori* : le flux est relu APRÈS la fin du processus, l'effet a
        // pu avoir lieu — le message ne doit plus dire « annulée ».
        var afterTheFact = Stream(Init, Usage("t1", LinearOther, "{}"), ToolResult("t1", failure: false), Finish);
        var invocation = ClaudeCodeAgent.ReadStream(afterTheFact, Expected(LinearRead));
        Assert.NotNull(invocation.Blocked);
        Assert.Equal(ClaudeCodeAgent.BlockOrigin.Invocation, invocation.BlockedBy);

        // Règle 5, préventif : le reçu `init` agit AVANT le premier jeton — « annulée »
        // reste vrai.
        var received = Stream("""{"type":"system","subtype":"init","tools":["ToolSearch","Bash"]}""", Finish);
        var receipt = ClaudeCodeAgent.ReadStream(received, Expected());
        Assert.NotNull(receipt.Blocked);
        Assert.Equal(ClaudeCodeAgent.BlockOrigin.Receipt, receipt.BlockedBy);

        // Les deux libellés rendus à l'utilisateur DIVERGENT — c'est tout l'objet de S5.
        var msgInvocation = ClaudeCodeAgent.BlockedMessage(invocation.BlockedBy);
        var msgReceipt = ClaudeCodeAgent.BlockedMessage(receipt.BlockedBy);
        Assert.Contains("a pu avoir lieu", msgInvocation);
        Assert.DoesNotContain("annulée", msgInvocation);
        Assert.Contains("annulée", msgReceipt);
    }

    // ─── §7.14.8 : le modèle est LE facteur de latence ──────────────────────

    [Fact]
    public void Le_modele_et_l_effort_partent_bien_sur_la_ligne_de_commande()
    {
        var plan = ClaudeCodeAgent.BuildInvocation(
            new AgentCall("p", Array.Empty<string>(), 240, Model: "sonnet", Effort: "low"), Survey);

        var args = plan.Args.ToList();
        Assert.Equal("sonnet", args[args.IndexOf("--model") + 1]);
        Assert.Equal("low", args[args.IndexOf("--effort") + 1]);

        // Absents = modèle de session, mesuré 3× plus lent (Annexe D 102).
        var without = ClaudeCodeAgent.BuildInvocation(new AgentCall("p", Array.Empty<string>(), 240), Survey);
        Assert.DoesNotContain("--model", without.Args);
        Assert.DoesNotContain("--effort", without.Args);
    }

    [Fact]
    public void Un_modele_ou_un_effort_arbitraire_ne_traverse_pas_l_assainissement()
    {
        // settings.json est en clair et editable : rien d'arbitraire ne doit atteindre
        // la ligne de commande.
        var s = Settings.CreateDefault();
        s.Actions.Model = "gpt-5 --dangerously-skip-permissions";
        s.Actions.Effort = "maximum";
        Sanitize(s);
        Assert.Equal("sonnet", s.Actions.Model);
        Assert.Equal("low", s.Actions.Effort);

        s.Actions.Model = "OPUS"; s.Actions.Effort = "HIGH";
        Sanitize(s);
        Assert.Equal("opus", s.Actions.Model);     // la casse est tolérée, pas la valeur
        Assert.Equal("high", s.Actions.Effort);
    }

    [Fact]
    public void Le_delai_est_borne()
    {
        var s = Settings.CreateDefault();
        s.Actions.TimeoutSeconds = 5;      Sanitize(s); Assert.Equal(20, s.Actions.TimeoutSeconds);
        s.Actions.TimeoutSeconds = 100_000; Sanitize(s); Assert.Equal(600, s.Actions.TimeoutSeconds);
    }

    /// <summary>Appel DIRECT de l'assainissement, jamais via <c>Load()</c> : le chemin de
    /// `settings.json` est fixe (%APPDATA%\VoxLocal), et un test qui passerait par le
    /// chargement écraserait les réglages réels de l'utilisateur.</summary>
    private static void Sanitize(Settings s) => SettingsService.Sanitize(s);
}
