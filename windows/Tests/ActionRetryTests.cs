// Tests/ActionRetryTests.cs — « a-t-on le droit de renvoyer ça chez le tiers ? »
// (§7.14.9, contrat du droit de retenter — révision audit Astra, constat AST-03).
//
// Le défaut corrigé : le repli autonome de l'appel 2 s'armait sur un ÉCHEC DE
// CONVERSATION (`IsRetryableFailure` : délai dépassé, flux illisible, volume dépassé, …).
// Or un CLI tué APRÈS que l'outil a créé un objet chez le tiers rend exactement le même
// statut qu'un CLI qui n'a jamais rien lancé — le flux, lui, est perdu avec le processus.
// Le second appel créait donc un DEUXIÈME objet, sans que rien ne le dise.
//
// Ces tests exercent le VRAI corps de l'appel 2 (`ExecuteCoreAsync`, celui qu'appelle
// `ExecuteAsync`), avec pour seul double le lanceur de processus : on ne lance jamais le
// CLI Claude Code, on ne touche ni le réseau, ni le micro, ni un processus externe.
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class ActionRetryTests
{
    private const string Outil = "mcp__claude_ai_Linear__save_issue";

    private static ActionService NewService()
    {
        var log = TestLog.Create();
        return new ActionService(log, new SettingsService(log), new ClaudeCodeAgent(log));
    }

    private static ActionProposal Proposal()
        => new("Crée un ticket Linear", Outil, "claude.ai Linear", """{"title":"a"}""");

    /// <summary>L'appel 2 tel que le construit <c>ExecuteAsync</c> : reprise de la session
    /// de l'appel 1.</summary>
    private static AgentCall Call()
        => new("prompt", new[] { Outil }, 120, SessionId: "s-1", Resume: true);

    /// <summary>Le lanceur bouchonné : il COMPTE les départs et rend, dans l'ordre, les
    /// résultats qu'on lui donne. Un départ de plus que prévu est une erreur de test aussi
    /// bien qu'un doublon chez le tiers — c'est exactement ce qu'on mesure.</summary>
    private sealed class Lanceur
    {
        private readonly Queue<AgentRunResult> _reponses;
        public List<AgentCall> Appels { get; } = new();

        public Lanceur(params AgentRunResult[] reponses) => _reponses = new Queue<AgentRunResult>(reponses);

        public Task<AgentRunResult> RunAsync(AgentCall call, CancellationToken ct)
        {
            Appels.Add(call);
            return Task.FromResult(_reponses.Count > 0
                ? _reponses.Dequeue()
                : throw new InvalidOperationException("Départ non prévu : un envoi de trop chez le tiers."));
        }
    }

    private static AgentRunResult Termine(AgentStatus statut, string texte, string? message,
                                          IReadOnlyList<AgentToolCall>? appels, CliTerminal terminal, int code)
        => new(statut, texte, message, appels, terminal, code, SessionStarted: true, Resumed: true);

    // ─── Un seul effet : le cœur d'AST-03 ────────────────────────────────────

    /// <summary>L'outil a RÉUSSI, puis le CLI s'est mal terminé. Un seul départ, et la
    /// proposition est close sur un effet acquis.</summary>
    [Fact]
    public async Task Un_effet_acquis_puis_une_erreur_du_CLI_ne_repart_jamais()
    {
        var lanceur = new Lanceur(Termine(AgentStatus.Failed, "", "L'agent s'est terminé en erreur.",
            new[] { new AgentToolCall("t1", Outil, """{"title":"a"}""", ToolOutcome.Succeeded) },
            CliTerminal.Failed, 1));

        var res = await NewService().ExecuteCoreAsync(Proposal(), Call(), lanceur.RunAsync, CancellationToken.None);

        Assert.Single(lanceur.Appels);
        Assert.Equal(AgentStatus.Ok, res.Status);
        Assert.True(res.ClosesProposal);
    }

    /// <summary>LE défaut : délai dépassé après le départ. Le flux est perdu avec le
    /// processus, donc AUCUN appel d'outil n'est visible — et c'est précisément ce vide
    /// que l'ancien code prenait pour « rien n'a eu lieu ». Un seul départ ; le droit est
    /// consommé et l'issue est annoncée indéterminée.</summary>
    [Fact]
    public async Task Un_delai_depasse_apres_le_depart_consomme_le_droit()
    {
        var lanceur = new Lanceur(
            AgentRunResult.Fail(AgentStatus.TimedOut, "L'agent n'a pas répondu dans le délai imparti.")
                with { Resumed = true });

        var res = await NewService().ExecuteCoreAsync(Proposal(), Call(), lanceur.RunAsync, CancellationToken.None);

        Assert.Single(lanceur.Appels);
        Assert.Equal(AgentStatus.ToolUnknown, res.Status);
        Assert.True(res.ClosesProposal);              // la bulle ne repropose pas « Exécuter »
        Assert.NotEqual("", res.Text);                // …et elle porte un compte rendu (contrat 8)
    }

    /// <summary>Flux tronqué (EOF) et JSON illisible : le CLI a annoncé sa session puis
    /// s'est arrêté sans événement terminal. Zéro appel VU n'est pas zéro appel FAIT.</summary>
    [Theory]
    [InlineData(AgentStatus.Unreadable, 0)]
    [InlineData(AgentStatus.Failed, 1)]
    public async Task Un_flux_tronque_apres_le_recu_init_ne_repart_jamais(AgentStatus statut, int code)
    {
        var lanceur = new Lanceur(Termine(statut, "", "Réponse inattendue de l'agent.",
                                          null, CliTerminal.Absent, code));

        var res = await NewService().ExecuteCoreAsync(Proposal(), Call(), lanceur.RunAsync, CancellationToken.None);

        Assert.Single(lanceur.Appels);
        Assert.Equal(AgentStatus.ToolUnknown, res.Status);
    }

    /// <summary>Plafond de volume franchi : l'arbre de processus a été TUÉ. Aucun code de
    /// sortie n'a été lu, donc rien ne prouve que rien n'est parti.</summary>
    [Fact]
    public async Task Un_depassement_de_volume_ne_repart_jamais()
    {
        var lanceur = new Lanceur(
            AgentRunResult.Fail(AgentStatus.Unreadable, "Sortie de l'agent trop volumineuse.")
                with { Resumed = true });

        var res = await NewService().ExecuteCoreAsync(Proposal(), Call(), lanceur.RunAsync, CancellationToken.None);

        Assert.Single(lanceur.Appels);
        Assert.Equal(AgentStatus.ToolUnknown, res.Status);
    }

    // ─── La SEULE reprise permise : session absente avant tout lancement ──────

    /// <summary>Annexe D 96, conservée : `--resume` sur session inconnue. Le CLI s'arrête
    /// de lui-même (code de sortie lu), sans reçu `init`, sans texte et sans appel — la
    /// preuve précise qu'aucune opération n'a démarré. UNE reprise autonome, pas deux, et
    /// elle repart sans identifiant de session.</summary>
    [Fact]
    public async Task Une_session_de_reprise_absente_rouvre_UNE_reprise_autonome()
    {
        var lanceur = new Lanceur(
            new AgentRunResult(AgentStatus.Unreadable, "", "Réponse inattendue de l'agent.",
                               ExitCode: 1, SessionStarted: false, Resumed: true),
            Termine(AgentStatus.Ok, "Ticket créé.", null,
                    new[] { new AgentToolCall("t1", Outil, """{"title":"a"}""", ToolOutcome.Succeeded) },
                    CliTerminal.Succeeded, 0));

        var res = await NewService().ExecuteCoreAsync(Proposal(), Call(), lanceur.RunAsync, CancellationToken.None);

        Assert.Equal(2, lanceur.Appels.Count);
        Assert.True(lanceur.Appels[0].Resume);
        Assert.False(lanceur.Appels[1].Resume);
        Assert.Null(lanceur.Appels[1].SessionId);
        Assert.Equal(AgentStatus.Ok, res.Status);
    }

    /// <summary>La même signature, mais l'appel ne demandait AUCUNE reprise : il n'y a
    /// alors pas de session manquante à rattraper, et rien à relancer.</summary>
    [Fact]
    public async Task Sans_reprise_demandee_la_meme_signature_ne_relance_rien()
    {
        var lanceur = new Lanceur(
            new AgentRunResult(AgentStatus.Unreadable, "", "Réponse inattendue de l'agent.",
                               ExitCode: 1, SessionStarted: false, Resumed: false));

        await NewService().ExecuteCoreAsync(Proposal(), Call() with { SessionId = null, Resume = false },
                                            lanceur.RunAsync, CancellationToken.None);

        Assert.Single(lanceur.Appels);
    }

    // ─── Renoncement et refus de sécurité : aucun rejeu, et rien d'inventé ────

    /// <summary>L'utilisateur a renoncé. Aucun départ de plus — et la proposition n'est PAS
    /// close sur une « issue indéterminée » qu'on n'a pas constatée : c'est lui qui a
    /// arrêté, à lui de décider s'il relance.</summary>
    [Fact]
    public async Task Un_renoncement_de_l_utilisateur_ne_rejoue_rien()
    {
        var lanceur = new Lanceur(AgentRunResult.Fail(AgentStatus.Cancelled, "Action annulée.")
                                      with { Resumed = true });

        var res = await NewService().ExecuteCoreAsync(Proposal(), Call(), lanceur.RunAsync, CancellationToken.None);

        Assert.Single(lanceur.Appels);
        Assert.Equal(AgentStatus.Cancelled, res.Status);
    }

    /// <summary>Refus de sécurité (§7.14.4) : jamais de seconde tentative, sans quoi la
    /// barrière se contournerait toute seule. Le message du refus est CONSERVÉ.</summary>
    [Fact]
    public async Task Un_refus_de_securite_ne_rejoue_rien()
    {
        var lanceur = new Lanceur(AgentRunResult.Fail(AgentStatus.Blocked, "Action annulée par sécurité.")
                                      with { Resumed = true });

        var res = await NewService().ExecuteCoreAsync(Proposal(), Call(), lanceur.RunAsync, CancellationToken.None);

        Assert.Single(lanceur.Appels);
        Assert.Equal(AgentStatus.Blocked, res.Status);
        Assert.Equal("Action annulée par sécurité.", res.Message);
    }

    // ─── Redémarrage de l'application ────────────────────────────────────────

    /// <summary>Un résultat inconnu ne laisse RIEN derrière lui : le service ne persiste
    /// aucune exécution en attente, donc un redémarrage (un service neuf, sur les mêmes
    /// réglages) ne peut pas rejouer l'opération restée en suspens.
    ///
    /// Le service neuf est réellement EXERCÉ : on lui redemande la même proposition, avec
    /// un lanceur qui n'a qu'UNE réponse en réserve — tout départ supplémentaire jette.
    /// Un résidu d'état qui rejouerait l'opération inconnue ferait donc rougir ce test
    /// (retouche d'examen : les deux assertions précédentes ne pouvaient pas échouer).</summary>
    [Fact]
    public async Task Un_redemarrage_apres_un_resultat_inconnu_ne_rejoue_rien()
    {
        var premier = new Lanceur(
            AgentRunResult.Fail(AgentStatus.TimedOut, "L'agent n'a pas répondu.") with { Resumed = true });
        var res = await NewService().ExecuteCoreAsync(Proposal(), Call(), premier.RunAsync, CancellationToken.None);
        Assert.Equal(AgentStatus.ToolUnknown, res.Status);   // l'opération reste d'issue inconnue

        // « Redémarrage » : un service NEUF, sur les mêmes réglages, à qui l'utilisateur
        // redemande la même proposition. Il doit partir UNE fois — la sienne —, sans
        // ajouter le rattrapage de l'opération d'avant.
        var apres = new Lanceur(
            Termine(AgentStatus.Ok, "Ticket créé.", null,
                    new[] { new AgentToolCall("t1", Outil, """{"title":"a"}""", ToolOutcome.Succeeded) },
                    CliTerminal.Succeeded, 0));
        var apresRes = await NewService().ExecuteCoreAsync(
            Proposal(), Call() with { SessionId = "s-2" }, apres.RunAsync, CancellationToken.None);

        Assert.Single(apres.Appels);
        Assert.Equal(AgentStatus.Ok, apresRes.Status);
    }

    // ─── La preuve d'exécution elle-même (fonction pure) ─────────────────────

    [Fact]
    public void La_preuve_d_execution_nomme_les_quatre_cas()
    {
        // Un appel réussi : effet acquis.
        Assert.Equal(ExecutionEvidence.CompletedSucceeded,
            Termine(AgentStatus.Ok, "fait", null,
                    new[] { new AgentToolCall("t1", Outil, "{}", ToolOutcome.Succeeded) },
                    CliTerminal.Succeeded, 0).Evidence);

        // Un appel sans résultat lu : indéterminé, même si le CLI s'est bien terminé.
        Assert.Equal(ExecutionEvidence.StartedOutcomeUnknown,
            Termine(AgentStatus.Ok, "fait", null,
                    new[] { new AgentToolCall("t1", Outil, "{}") },
                    CliTerminal.Succeeded, 0).Evidence);

        // Des appels, tous en erreur : tentée, pas eue.
        Assert.Equal(ExecutionEvidence.CompletedFailed,
            Termine(AgentStatus.Ok, "raté", null,
                    new[] { new AgentToolCall("t1", Outil, "{}", ToolOutcome.Failed) },
                    CliTerminal.Succeeded, 0).Evidence);

        // Flux COMPLET sans le moindre appel : rien n'a démarré.
        Assert.Equal(ExecutionEvidence.NotStarted,
            Termine(AgentStatus.Ok, "je ne peux pas", null, null, CliTerminal.Succeeded, 0).Evidence);

        // Claude Code absent, relevé des serveurs indisponible : aucun processus lancé.
        Assert.Equal(ExecutionEvidence.NotStarted, AgentRunResult.Fail(AgentStatus.NotInstalled, "x").Evidence);
        Assert.Equal(ExecutionEvidence.NotStarted, AgentRunResult.Fail(AgentStatus.NoServerList, "x").Evidence);

        // Processus tué : pas de code de sortie, donc rien n'est prouvé.
        Assert.Equal(ExecutionEvidence.StartedOutcomeUnknown,
            AgentRunResult.Fail(AgentStatus.TimedOut, "x").Evidence);
    }

    /// <summary>Le reçu `init` est relevé par le parseur : c'est lui qui sépare « le CLI
    /// n'a jamais annoncé de session » de « on n'a pas vu la suite ». Rouge sans le
    /// correctif : <c>SawInit</c> n'existait pas.</summary>
    [Fact]
    public void Le_recu_init_est_releve_par_le_parseur()
    {
        var attendus = new HashSet<string>(StringComparer.Ordinal) { Outil, "StructuredOutput" };

        var avecInit = ClaudeCodeAgent.ReadStream(
            """{"type":"system","subtype":"init","tools":[],"mcp_servers":[]}""", attendus);
        var sansInit = ClaudeCodeAgent.ReadStream(
            """{"type":"result","subtype":"success","result":"fait"}""", attendus);

        Assert.True(avecInit.SawInit);
        Assert.False(sansInit.SawInit);
    }
}
