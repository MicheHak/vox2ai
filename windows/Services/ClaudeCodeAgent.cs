// Services/ClaudeCodeAgent.cs — délégation des actions au CLI Claude Code (§7.14, lot 19).
// Ne connaît NI WPF NI les bulles : lance un processus, vérifie son reçu, rend du texte.
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using VoxLocal.Resources;

namespace VoxLocal.Services;

/// <summary>Issue d'un appel à l'agent. <see cref="AgentStatus.Blocked"/> est le seul
/// statut qui ne vienne pas du réseau : c'est un contrôle de sécurité qui a refusé de
/// continuer (§7.14.4, règles 5 et 6).</summary>
public enum AgentStatus
{
    Ok,
    NotInstalled,   // Claude Code introuvable sur la machine
    Blocked,        // reçu init ou garde d'invocation : outil inattendu
    TimedOut,
    Unreadable,     // sortie vide ou illisible
    Failed,
    Cancelled,      // l'utilisateur a renoncé — ne JAMAIS réessayer là-dessus
    NoServerList,   // §7.14.7, piège 14 : `claude mcp list` indisponible

    /// <summary>L'agent a répondu normalement, mais l'outil confirmé a échoué ou n'a
    /// jamais été appelé — donc L'OPÉRATION N'A PAS EU LIEU (§7.14.9). Distinct de
    /// <see cref="Failed"/> : rien n'est cassé côté VoxLocal, et refaire le même appel
    /// à l'identique ne servirait à rien.</summary>
    ToolFailed,

    /// <summary>§7.14.9, révision AST-06 — l'agent a répondu, mais l'issue de l'outil
    /// confirmé est INDÉTERMINÉE : au moins un appel est resté <see cref="ToolOutcome.Pending"/>
    /// (aucun <c>tool_result</c> lu). Ni « exécutée », ni « non exécutée » : l'effet a pu
    /// avoir lieu, donc JAMAIS de rejeu automatique.</summary>
    ToolUnknown,
}

/// <summary>§7.14.9 (révision audit Astra, constat AST-06) — l'issue d'UN appel d'outil.
/// Trois états, sans défaut optimiste : <see cref="Pending"/> est l'état initial, et il
/// veut dire « on ne sait pas », jamais « ça a marché ». C'est tout le défaut corrigé :
/// un <c>tool_use</c> émis puis un texte final, sans aucun <c>tool_result</c> — flux
/// tronqué, processus tué, plafond de sortie atteint — passait pour un succès parce que
/// l'ancien booléen <c>Failed</c> naissait à <c>false</c>.</summary>
public enum ToolOutcome
{
    /// <summary>Appel émis, aucun résultat rattaché. INDÉTERMINÉ.</summary>
    Pending,

    /// <summary>Un <c>tool_result</c> portant l'identifiant exact est arrivé sans
    /// <c>is_error</c> : l'effet est ACQUIS.</summary>
    Succeeded,

    /// <summary>Un <c>tool_result</c> portant l'identifiant exact est arrivé avec
    /// <c>is_error: true</c>.</summary>
    Failed,
}

/// <summary>Le verdict terminal du CLI lui-même (§7.14.9, contrat 4) — distinct de
/// l'issue des outils : un outil peut réussir puis le CLI se terminer en erreur, et
/// l'effet reste ACQUIS. Lecture TOLÉRANTE d'un champ absent (même précédent que le reçu
/// <c>init</c> sans tableau <c>tools</c> : un format futur ne doit pas rendre la
/// fonctionnalité inutilisable) — seul un signal d'erreur EXPLICITE dégrade.</summary>
public enum CliTerminal
{
    /// <summary>Aucun événement <c>result</c> lu : flux tronqué, processus tué.</summary>
    Absent,

    /// <summary>Événement <c>result</c> présent mais muet sur son issue (<c>subtype</c>
    /// absent ou d'un autre type) : toléré, le verdict vient alors des outils.</summary>
    Unknown,

    /// <summary>Sous-type <c>success</c>, sans <c>is_error</c>.</summary>
    Succeeded,

    /// <summary><c>is_error: true</c>, ou un sous-type autre que <c>success</c>.</summary>
    Failed,
}

/// <summary>Un appel d'outil RÉELLEMENT passé par le modèle, relevé dans le flux
/// <c>stream-json</c>. Sert à trois choses (§7.14.4 règle 6, §7.14.5, §7.14.9) : refuser
/// un appel qui a invoqué autre chose que prévu, comparer les arguments réellement
/// envoyés à ceux que l'utilisateur a confirmés, et porter l'issue de l'opération.</summary>
/// <param name="Id">L'identifiant du <c>tool_use</c>, qui seul relie l'appel à son
/// <c>tool_result</c>. Vide quand le flux n'en portait pas : un tel appel ne peut JAMAIS
/// être résolu, il reste donc <see cref="ToolOutcome.Pending"/> — indéterminé, ce qui est
/// exactement la vérité.</param>
/// <param name="Outcome">L'issue. Aucun défaut optimiste (§7.14.9, contrat 1).</param>
public sealed record AgentToolCall(
    string Id, string Name, string ArgumentsJson,
    ToolOutcome Outcome = ToolOutcome.Pending);

/// <summary>§7.14.9, contrat « le droit de retenter » (révision audit Astra, constat
/// AST-03) — LA PREUVE D'EXÉCUTION, distincte du statut de la conversation.
///
/// Le défaut corrigé : le repli autonome de l'appel 2 s'armait sur un ÉCHEC DE
/// CONVERSATION (délai dépassé, flux illisible, volume dépassé). Or un CLI tué après que
/// l'outil a créé un objet chez le tiers rend exactement le même statut qu'un CLI qui n'a
/// jamais rien lancé : le second appel créait un DEUXIÈME objet. « Zéro appel observé
/// dans un flux tronqué » n'est pas une preuve de non-exécution — on n'a pas vu, ce n'est
/// pas qu'il ne s'est rien passé.</summary>
public enum ExecutionEvidence
{
    /// <summary>PREUVE que rien n'a été lancé chez le tiers : le processus n'a pas été
    /// lancé du tout, ou il est allé jusqu'à sa propre fin (code de sortie lu) sans
    /// jamais annoncer de session ni émettre le moindre appel d'outil.</summary>
    NotStarted,

    /// <summary>Quelque chose a pu partir : appel d'outil émis sans résultat lu, ou flux
    /// interrompu (délai, mort du processus, volume dépassé) après le démarrage. Ni
    /// « exécuté », ni « non exécuté » : JAMAIS de rejeu automatique.</summary>
    StartedOutcomeUnknown,

    /// <summary>Au moins un appel d'outil a rendu un résultat sans erreur : effet
    /// ACQUIS chez le tiers.</summary>
    CompletedSucceeded,

    /// <summary>Des appels ont été émis et TOUS ont rendu une erreur : l'opération a été
    /// tentée et n'a pas eu lieu.</summary>
    CompletedFailed,
}

/// <param name="SessionStarted">Le reçu <c>init</c> a été lu : le CLI a annoncé une
/// session. Son ABSENCE, jointe à un code de sortie lu, est la seule preuve précise que
/// rien n'a démarré (§7.14.9, AST-03).</param>
/// <param name="Resumed">Cet appel demandait la reprise d'une session existante. Un fait
/// de L'APPEL, jamais une déduction du flux.</param>
public sealed record AgentRunResult(
    AgentStatus Status,
    string Text,
    string? Message = null,
    IReadOnlyList<AgentToolCall>? Calls = null,
    CliTerminal Terminal = CliTerminal.Absent,
    int? ExitCode = null,
    bool SessionStarted = false,
    bool Resumed = false)
{
    public bool IsOk => Status == AgentStatus.Ok;

    /// <summary>§7.14.9, AST-03 — la preuve d'exécution. Fonction PURE, donc testée : c'est
    /// elle, et non un statut d'échec, qui décide d'un second envoi chez le tiers.
    ///
    /// L'ordre des questions est celui de la prudence : un effet acquis prime sur tout ;
    /// un appel sans résultat lu reste indéterminé ; des appels tous en erreur sont une
    /// tentative qui a échoué. Sans aucun appel observé, on ne conclut « rien n'a eu
    /// lieu » QUE si le CLI est allé jusqu'à sa propre fin — un code de sortie lu — sans
    /// annoncer de session, ou s'il n'a jamais été lancé. Tout le reste (délai dépassé,
    /// processus tué, volume dépassé, échec inattendu) reste INDÉTERMINÉ.</summary>
    public ExecutionEvidence Evidence
    {
        get
        {
            if (ToolCalls.Any(c => c.Outcome == ToolOutcome.Succeeded))
                return ExecutionEvidence.CompletedSucceeded;
            if (ToolCalls.Any(c => c.Outcome == ToolOutcome.Pending))
                return ExecutionEvidence.StartedOutcomeUnknown;
            if (ToolCalls.Count > 0) return ExecutionEvidence.CompletedFailed;

            // Aucun processus lancé : les deux refus qui précèdent l'exécution.
            if (Status is AgentStatus.NotInstalled or AgentStatus.NoServerList)
                return ExecutionEvidence.NotStarted;

            // Le CLI a rendu son code de sortie : le flux est COMPLET, pas tronqué. Sans
            // reçu `init` rien n'a commencé ; avec un événement terminal lu, la session a
            // vécu et n'a appelé aucun outil — dans les deux cas, aucun effet.
            if (ExitCode is not null && (!SessionStarted || Terminal != CliTerminal.Absent))
                return ExecutionEvidence.NotStarted;

            return ExecutionEvidence.StartedOutcomeUnknown;
        }
    }

    /// <summary>§7.14.9, AST-03 — la SEULE preuve qui rouvre une reprise autonome : la
    /// session à reprendre était absente AVANT le moindre lancement. Signature vécue
    /// (Annexe D 96) : un <c>--resume</c> sur session inconnue rend un flux sans reçu
    /// <c>init</c>, sans texte et sans appel, et le CLI s'arrête de lui-même.
    ///
    /// Le code de sortie non nul ne fait pas partie du test : il n'a pas été relevé lors
    /// de l'observation d'origine, et inventer sa valeur rendrait la preuve fausse. Ce
    /// qui est exigé, c'est que le processus soit allé à sa propre fin (<c>ExitCode</c>
    /// renseigné) — un délai dépassé, une annulation ou un volume dépassé ne le sont
    /// jamais.</summary>
    public bool IsResumeMissing => Resumed && !SessionStarted && ExitCode is not null
                                   && Terminal == CliTerminal.Absent
                                   && ToolCalls.Count == 0 && Text.Length == 0;

    /// <summary>Au moins un appel d'outil a réussi ou reste indéterminé : quelque chose a
    /// pu se produire chez le tiers (§7.14.9, contrat 5).</summary>
    public bool HasEffectAtRisk => ToolCalls.Any(c => c.Outcome != ToolOutcome.Failed);

    /// <summary>§7.14.9, contrat 5 — les trois statuts qui FERMENT la proposition : l'issue
    /// est tranchée (exécutée, non exécutée, indéterminée) et aucune reprise n'est offerte.
    /// Tout autre statut ramène la bulle sur le bouton « Exécuter », c'est-à-dire propose
    /// de rejouer l'opération — ce qui doit rester impossible dès qu'un effet est acquis
    /// ou indéterminé.</summary>
    public bool ClosesProposal => Status is AgentStatus.Ok or AgentStatus.ToolFailed
                                            or AgentStatus.ToolUnknown;

    public IReadOnlyList<AgentToolCall> ToolCalls => Calls ?? Array.Empty<AgentToolCall>();

    public static AgentRunResult Fail(AgentStatus status, string message)
        => new(status, "", message);
}

/// <summary>
/// Les paramètres d'UN appel. Un enregistrement plutôt que huit arguments positionnels :
/// <see cref="KnownMcpTools"/> et <see cref="DiscoveryServer"/> sont arrivés à l'audit du
/// 27/07 et se seraient glissés au mauvais rang une fois sur deux.
/// </summary>
/// <param name="AllowedMcpTools">Outils MCP autorisés CE TOUR (§7.14.4, règle 4).</param>
/// <param name="KnownMcpTools">Tout le cache de découverte. Ce qui n'est pas autorisé y
/// est refusé NOMMÉMENT (§7.14.4, règle 2 bis) : c'est ce qui ferme la barrière, le reçu
/// `init` ne voyant pas les outils MCP (Annexe D 94).</param>
/// <param name="DiscoveryServer">Serveur exempté du refus par serveur. Renseigné pour le
/// SEUL appel de découverte : refuser sa cible était le défaut d'Annexe D 93.</param>
/// <param name="JsonSchema">Schéma de sortie structurée (§7.14.7, piège 13 : le drapeau
/// ajoute `StructuredOutput` au reçu).</param>
/// <param name="Model">Alias de modèle (`sonnet`, `opus`, `fable`) ou nom complet. Sans
/// lui, le CLI emploie le modèle de session — Opus, mesuré 3× plus lent à travail égal
/// (Annexe D 102).</param>
/// <param name="Effort">low | medium | high | xhigh | max.</param>
public sealed record AgentCall(
    string Prompt,
    IReadOnlyCollection<string> AllowedMcpTools,
    int TimeoutSeconds,
    IReadOnlyCollection<string>? KnownMcpTools = null,
    string? SessionId = null,
    bool Resume = false,
    string? JsonSchema = null,
    string? DiscoveryServer = null,
    string? Model = null,
    string? Effort = null);

/// <summary>§7.14.3 — l'état d'un serveur, réduit aux quatre cas que <c>claude mcp list</c>
/// écrit et que VoxLocal sait nommer. Un ÉTAT et non une phrase (§18, Annexe D 206) : le
/// libellé se résout à l'affichage, dans la langue de l'interface — l'onglet Actions ne
/// reconnaît plus un état en comparant du français.</summary>
public enum McpServerState
{
    Connected,
    NeedsAuthentication,
    PendingApproval,
    Failed,

    /// <summary>Un état que le CLI écrit et que VoxLocal ne connaît pas : rendu TEL QUEL
    /// (<see cref="McpServerStatus.RawState"/>), jamais masqué (§7.14.3).</summary>
    Other,
}

/// <summary>Un serveur tel que le rend <c>claude mcp list</c> (§7.14.3). <see cref="HintKey"/>
/// nomme la manœuvre exacte à faire — dans Claude Code, jamais dans VoxLocal.</summary>
/// <param name="RawState">L'état écrit par le CLI, affiché seulement pour
/// <see cref="McpServerState.Other"/>.</param>
public sealed record McpServerStatus(string Name, McpServerState State, string RawState)
{
    public bool IsUsable => State == McpServerState.Connected;

    /// <summary>La clé du libellé de l'état, ou <c>null</c> pour un état inconnu.</summary>
    public string? StateKey => State switch
    {
        McpServerState.Connected => "Agent_ServerState_Connected",
        McpServerState.NeedsAuthentication => "Agent_ServerState_NeedsAuthentication",
        McpServerState.PendingApproval => "Agent_ServerState_PendingApproval",
        McpServerState.Failed => "Agent_ServerState_Failed",
        _ => null,
    };

    /// <summary>§7.14.7, piège 9 : rien de tout cela ne se répare depuis VoxLocal — il faut
    /// une session INTERACTIVE de Claude Code. La clé de la consigne (trou <c>{0}</c> = le
    /// nom, guillemets compris : on n'a pas à deviner comment citer un nom à espace), ou
    /// <c>null</c> pour un serveur connecté.</summary>
    public string? HintKey => State switch
    {
        McpServerState.Connected => null,
        McpServerState.NeedsAuthentication => "Agent_ServerHint_Login_Format",
        McpServerState.PendingApproval => "Agent_ServerHint_Approve",
        _ => "Agent_ServerHint_Check",
    };

    /// <summary>L'état écrit par le CLI → sa catégorie. Fonction PURE ; l'ordre des
    /// questions est celui d'avant la localisation (« Connected » d'abord).</summary>
    public static McpServerState Classify(string rawState)
        => rawState.Contains("Connected", StringComparison.OrdinalIgnoreCase) ? McpServerState.Connected
         : rawState.Contains("Needs authentication", StringComparison.OrdinalIgnoreCase) ? McpServerState.NeedsAuthentication
         : rawState.Contains("Pending approval", StringComparison.OrdinalIgnoreCase) ? McpServerState.PendingApproval
         : rawState.Contains("Failed", StringComparison.OrdinalIgnoreCase) ? McpServerState.Failed
         : McpServerState.Other;
}

/// <summary>
/// §7.14.1 (décision D1′) — VoxLocal ne parle ni à un serveur MCP, ni à l'API Claude pour
/// agir : il lance le CLI Claude Code, qui porte déjà les connecteurs autorisés dans le
/// compte de l'utilisateur. VoxLocal ne détient donc AUCUN identifiant de service tiers.
///
/// En contrepartie, un processus capable d'écrire sur cette machine est lancé (§7.14.2,
/// point 4). Toute la sécurité tient dans <see cref="DeniedTools"/> et dans la
/// vérification du reçu <c>init</c> — voir <see cref="VerifyReceipt"/>.
/// </summary>
public sealed class ClaudeCodeAgent
{
    /// <summary>Le SEUL outil intégré autorisé (§7.14.4, règle 2). Sans lui, aucun outil
    /// de connecteur n'est atteignable : leurs schémas sont chargés à la demande
    /// (§7.14.3). Il ne lit que des définitions — aucun effet de bord, et il ne donne le
    /// droit d'appeler personne.</summary>
    public const string SchemaLoader = "ToolSearch";

    /// <summary>
    /// §7.14.4, règle 1 — LA barrière. Mesuré (Annexe D 89) : <c>--allowedTools</c> ne
    /// retire rien, il pré-approuve ; seul <c>--disallowedTools</c> fait disparaître un
    /// outil de <c>init.tools</c>.
    ///
    /// « Tout sauf ToolSearch » veut dire TOUT (Annexe D 90) : Artifact publie une page
    /// sur le web, Cron* programme une exécution future, Workflow/Task/SendMessage
    /// délèguent à d'autres agents, RemoteTrigger et PushNotification sortent de la
    /// machine. Une liste limitée au disque laisserait tout cela ouvert.
    ///
    /// Cette liste est forcément incomplète — une version future du CLI ajoutera des
    /// outils. C'est pourquoi elle ne suffit pas : <see cref="VerifyReceipt"/> refuse
    /// l'appel si <c>init</c> expose autre chose que ce qui est attendu.
    /// </summary>
    /// <remarks>NE JAMAIS y ajouter <c>StructuredOutput</c> : c'est le CLI qui l'expose
    /// quand on passe <c>--json-schema</c>, et le refuser casserait la sortie structurée
    /// de l'appel 1 (§7.14.7, piège 13).</remarks>
    private static readonly string[] DeniedTools =
    [
        "Bash", "BashOutput", "KillShell", "PowerShell",
        "Write", "Edit", "MultiEdit", "NotebookEdit", "Read", "Glob", "Grep",
        "WebFetch", "WebSearch",
        "Task", "Agent", "TaskOutput", "TaskStop", "SendMessage", "SendUserMessage",
        "Workflow", "Skill", "SlashCommand",
        "Artifact", "DesignSync",
        "CronCreate", "CronDelete", "CronList", "ScheduleWakeup",
        "RemoteTrigger", "PushNotification", "Monitor",
        "EnterWorktree", "ExitWorktree", "EnterPlanMode", "ExitPlanMode",
        "TodoWrite", "ReportFindings",
        "ListMcpResourcesTool", "ReadMcpResourceTool", "ReadMcpResourceDirTool",
        // §7.14.7, piège 8 : notre propre serveur (lot 14). `ask_user` ouvrirait une
        // bulle et attendrait une réponse pendant que la bulle appelante attend
        // l'action — interblocage garanti.
        "mcp__voxlocal",
    ];

    /// <summary>Un nom d'outil MCP légitime. Sert aussi de garde d'assainissement des
    /// réglages : ce qui n'y répond pas ne peut pas entrer dans une allowlist, donc ne
    /// peut pas traverser <c>cmd.exe</c> avec un caractère de contrôle.</summary>
    private static readonly Regex McpToolPattern =
        new(@"^mcp__[A-Za-z0-9_.-]+__[A-Za-z0-9_.-]+$", RegexOptions.Compiled);

    public static bool IsAllowableMcpTool(string? name)
        => name is not null
           && McpToolPattern.IsMatch(name)
           && !name.StartsWith("mcp__voxlocal__", StringComparison.Ordinal);

    /// <summary>Nom de serveur → jeton de serveur. Claude Code normalise espaces et
    /// points en tirets bas : « claude.ai Linear » → « mcp__claude_ai_Linear ». C'est
    /// aussi la forme qu'accepte <c>--disallowedTools</c> pour refuser un serveur
    /// entier.</summary>
    public static string ServerToken(string server)
    {
        var sb = new StringBuilder("mcp__");
        foreach (var c in server)
            sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_');
        return sb.ToString();
    }

    /// <summary>Nom de serveur → préfixe de ses outils (« mcp__claude_ai_Linear__ »).</summary>
    public static string ToolPrefix(string server) => ServerToken(server) + "__";

    /// <summary>Outil → jeton de son serveur. « mcp__claude_ai_Linear__save_issue » →
    /// « mcp__claude_ai_Linear ».</summary>
    private static string? ServerTokenOfTool(string tool)
    {
        const string head = "mcp__";
        if (!tool.StartsWith(head, StringComparison.Ordinal)) return null;
        int sep = tool.IndexOf("__", head.Length, StringComparison.Ordinal);
        return sep < 0 ? null : tool[..sep];
    }

    private readonly Logger _log;
    private readonly object _gate = new();
    private string? _executable;
    private bool _searched;
    private bool? _loggedFound;   // dernier verdict journalisé — évite la ligne en double

    /// <summary>Dernier relevé de <c>claude mcp list</c>. Sert à REFUSER nommément les
    /// serveurs dont on n'utilise aucun outil — sans quoi leurs outils restent exposés
    /// (voir <see cref="RunAsync"/>).</summary>
    private IReadOnlyList<McpServerStatus> _knownServers = Array.Empty<McpServerStatus>();

    /// <summary>Registre des arbres de processus agents en cours d'exécution, clé = PID (C5,
    /// §7.14.4). Statique : l'agent est recréé au besoin, mais un arrêt de VoxLocal doit
    /// pouvoir tuer TOUT ce qui tourne. Alimenté par <see cref="RunProcessAsync"/>, vidé par
    /// <see cref="KillLiveProcesses"/> depuis <c>App.TeardownOnce</c>.</summary>
    internal static readonly ConcurrentDictionary<int, Process> LiveProcesses = new();

    /// <summary>Plafond de VOLUME de la sortie du CLI (§7.14.4, Annexe D 161) : 16 Mo
    /// CUMULÉS sur stdout + stderr, pas 16 Mo par flux. Le backstop du §7.14.4 bornait la
    /// durée (240 s, arbre tué) et rien ne bornait ce qui s'accumulait pendant ce temps.
    /// Compté en CARACTÈRES décodés : c'est la chaîne .NET qui pèse en mémoire, pas les
    /// octets du tube — et le flux <c>stream-json</c> est quasi intégralement ASCII, où les
    /// deux coïncident.</summary>
    internal const int MaxOutputChars = 16 * 1024 * 1024;

    public ClaudeCodeAgent(Logger log) => _log = log;

    /// <summary>
    /// §7.14.7, piège 6 — <c>claude</c> n'est PAS un exécutable : npm l'installe en
    /// <c>%APPDATA%\npm\claude.cmd</c>. Un <c>ProcessStartInfo</c> avec
    /// <c>UseShellExecute = false</c> sur « claude » échouerait par « fichier
    /// introuvable », diagnostic qui enverrait l'utilisateur chercher la mauvaise chose.
    /// </summary>
    public string? Executable
    {
        get
        {
            lock (_gate)
            {
                if (_searched) return _executable;
                _searched = true;
                _executable = Locate();
                // Journalisé seulement quand le VERDICT change : `Rescan()` suivi de deux
                // lectures écrivait deux fois la même ligne à chaque ouverture de la
                // fenêtre, et le journal laissait croire à deux sondes distinctes.
                bool found = _executable is not null;
                if (_loggedFound != found)
                {
                    _loggedFound = found;
                    _log.Info(found
                        ? "Actions : Claude Code détecté."   // §13 : jamais le chemin complet
                        : "Actions : Claude Code introuvable (ni PATH, ni npm global).");
                }
                return _executable;
            }
        }
    }

    public bool IsInstalled => Executable is not null;

    /// <summary>Force une nouvelle recherche — l'utilisateur peut installer Claude Code
    /// sans redémarrer VoxLocal.</summary>
    public void Rescan()
    {
        lock (_gate) { _searched = false; _executable = null; }
    }

    private static string? Locate()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var path = Environment.GetEnvironmentVariable("PATH");

        foreach (var candidate in LocateCandidates(appData, path))
        {
            try { if (File.Exists(candidate)) return candidate; }
            catch { /* chemin PATH invalide : on continue */ }
        }
        return null;
    }

    /// <summary>
    /// §7.14.7, piège 6 — chemins candidats de l'exécutable <c>claude</c>, dans l'ordre
    /// d'essai : d'abord l'installation npm globale (<c>%APPDATA%\npm\claude.{cmd,exe}</c>,
    /// où npm pose le CLI), puis chaque entrée du PATH. À chaque emplacement, <c>.cmd</c>
    /// AVANT <c>.exe</c> : npm installe un shim <c>.cmd</c> (piège 6), c'est lui qu'on veut
    /// trouver en premier. Une entrée de PATH vide (chaîne, ou n'apparaissant qu'après un
    /// <c>Trim</c>) est ignorée ; un <c>appData</c> vide ou nul n'ajoute aucun candidat npm.
    ///
    /// Fonction PURE (modèle exact de <see cref="Logger.CandidatePaths"/>) : elle seule
    /// décide OÙ chercher, et un bouton « ⚡ Agir » invisible est une panne totale
    /// silencieuse (le mode de l'Annexe D 93). Le seul contact disque — <see
    /// cref="File.Exists"/> — reste chez <see cref="Locate"/>.
    /// </summary>
    internal static IReadOnlyList<string> LocateCandidates(string? appData, string? path)
    {
        var candidates = new List<string>();

        if (!string.IsNullOrEmpty(appData))
        {
            candidates.Add(Path.Combine(appData, "npm", "claude.cmd"));
            candidates.Add(Path.Combine(appData, "npm", "claude.exe"));
        }

        foreach (var dir in (path ?? "").Split(';'))
        {
            var trimmed = dir.Trim();
            if (trimmed.Length == 0) continue;
            candidates.Add(Path.Combine(trimmed, "claude.cmd"));
            candidates.Add(Path.Combine(trimmed, "claude.exe"));
        }

        return candidates;
    }

    /// <summary>§7.14.4, règle 5 — répertoire de travail fixe et VIDE : ni CLAUDE.md, ni
    /// .claude/, ni serveur MCP de projet, ni fichier à lire. Jamais celui de
    /// l'utilisateur, jamais celui de VoxLocal.</summary>
    public static string WorkingDirectory
    {
        get
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "VoxLocalData", "agent");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    /// <summary>
    /// §7.14.3 — les serveurs visibles par Claude Code, seule source de vérité (la page
    /// « Connecteurs » de claude.ai en diffère réellement : GitHub y figure et n'est pas
    /// ici). N'appelle aucun modèle : c'est une sous-commande locale.
    /// </summary>
    public async Task<IReadOnlyList<McpServerStatus>> ListServersAsync(CancellationToken ct)
    {
        if (Executable is null) return Array.Empty<McpServerStatus>();

        // Le dépassement de volume (§7.14.4) n'a pas besoin d'être nommé ici : il rend un
        // `stdout` VIDE, donc zéro serveur relevé, que la garde du piège 14 ci-dessous
        // traite déjà comme « relevé indisponible » — jamais comme « rien à refuser ».
        var (exit, stdout, _, _) = await RunProcessAsync(["mcp", "list"], null,
            TimeSpan.FromSeconds(45), ct).ConfigureAwait(false);

        var servers = new List<McpServerStatus>();
        foreach (var line in stdout.Split('\n'))
        {
            var text = line.Trim();
            // Format : « nom: url - ✔ Connected ». L'en-tête et les lignes vides sortent.
            int sep = text.LastIndexOf(" - ", StringComparison.Ordinal);
            int colon = text.IndexOf(": ", StringComparison.Ordinal);
            if (sep <= 0 || colon <= 0 || colon > sep) continue;

            var name = text[..colon].Trim();
            var state = text[(sep + 3)..].Trim();
            if (name.Length == 0) continue;

            // §7.14.7, piège 8 : notre propre serveur n'est jamais proposé. L'afficher
            // inviterait à l'autoriser, ce qui garantit un interblocage.
            if (name.Equals("voxlocal", StringComparison.OrdinalIgnoreCase)) continue;

            servers.Add(new McpServerStatus(name, McpServerStatus.Classify(state), state));
        }

        _log.Info($"Actions : {servers.Count} serveur(s) vu(s) par Claude Code, " +
                  $"{servers.Count(s => s.IsUsable)} utilisable(s). (code {exit})");

        // §7.14.7, piège 14 — un relevé VIDE n'écrase pas un relevé valable. Sans cette
        // garde, un `claude mcp list` en échec transformerait « je ne sais pas quoi
        // refuser » en « il n'y a rien à refuser », ce qui rouvre exactement la porte
        // fermée par l'Annexe D 92.
        if (servers.Count > 0)
            lock (_gate) _knownServers = servers;
        return servers;
    }

    /// <summary>
    /// Un appel à l'agent. <see cref="AgentCall.AllowedMcpTools"/> ne contient QUE des
    /// outils MCP : <see cref="SchemaLoader"/> est ajouté ici, et rien d'autre ne peut
    /// s'y glisser (§7.14.4, règle 3).
    /// </summary>
    public async Task<AgentRunResult> RunAsync(AgentCall call, CancellationToken ct)
    {
        // §7.14.9 (AST-03) — « cet appel demandait une reprise » est un fait de L'APPEL,
        // jamais une déduction du flux : posé ici, sur TOUS les chemins de sortie, pour
        // qu'aucun d'eux ne puisse l'oublier et faire passer un échec ordinaire pour la
        // preuve d'une session absente.
        var run = await RunCoreAsync(call, ct).ConfigureAwait(false);
        return run.Resumed == call.Resume ? run : run with { Resumed = call.Resume };
    }

    private async Task<AgentRunResult> RunCoreAsync(AgentCall call, CancellationToken ct)
    {
        // §18, Annexe D 206 : les messages rendus remontent TELS QUELS jusqu'à la bulle et
        // aux Paramètres (ActionService les compare et les compose) — ils sont donc résolus
        // ici, dans la langue de l'interface. Les journaux, eux, restent en français.
        if (Executable is null)
            return AgentRunResult.Fail(AgentStatus.NotInstalled, Loc.T("Agent_NotInstalled"));

        // §7.14.7, piège 14 — le relevé est un point de défaillance unique : sans lui,
        // plus rien n'est refusé et le reçu abandonne TOUS les appels (Annexe D 92 par
        // un autre chemin). Un relevé indisponible est donc un échec NOMMÉ, jamais un
        // relevé vide qu'on traiterait comme « rien à refuser ».
        if (_knownServers.Count == 0)
            await ListServersAsync(ct).ConfigureAwait(false);
        if (_knownServers.Count == 0)
        {
            _log.Warn("Actions : relevé des serveurs indisponible — appel refusé (§7.14.7, piège 14).");
            return AgentRunResult.Fail(AgentStatus.NoServerList, Loc.T("Agent_ServerListUnavailable"));
        }

        var plan = BuildInvocation(call, _knownServers.Select(s => s.Name).ToList());
        var started = DateTime.UtcNow;

        // §13 : le NOMBRE d'outils, jamais leurs noms complets, jamais le prompt, jamais
        // le résultat, jamais les arguments.
        _log.Info($"Actions : appel à l'agent ({plan.AllowedCount} outil(s) autorisé(s), " +
                  $"{plan.DeniedServerCount} serveur(s) et {plan.DeniedToolCount} outil(s) refusé(s)" +
                  (call.Resume ? ", reprise de session)." : ")."));

        try
        {
            var (exit, stdout, stderr, overflowed) = await RunProcessAsync(
                plan.Args, call.Prompt, TimeSpan.FromSeconds(Math.Clamp(call.TimeoutSeconds, 20, 600)), ct)
                .ConfigureAwait(false);

            // §7.14.4 (Annexe D 161) : plafond de volume franchi — l'arbre a déjà été tué
            // par le chemin non nominal. Échec EXPLICITE, jamais une troncature silencieuse :
            // un flux amputé rendrait un compte rendu d'apparence complète, la faute même
            // que nomme le §7.14.9 (« du texte rendu n'est pas l'opération a eu lieu »).
            if (overflowed)
            {
                _log.Warn("Actions : sortie de l'agent trop volumineuse (plafond " +
                          $"{MaxOutputChars / (1024 * 1024)} Mo cumulés) — arbre tué (§7.14.4).");
                return AgentRunResult.Fail(AgentStatus.Unreadable, Loc.T("Agent_OutputTooLarge"));
            }

            double elapsed = (DateTime.UtcNow - started).TotalSeconds;
            var parsed = ReadStream(stdout, plan.Expected);

            if (parsed.Blocked is not null)
            {
                _log.Warn($"Actions : appel ABANDONNÉ — {parsed.Blocked} (§7.14.4).");
                // §7.14.7, piège 16 : le libellé dépend du contrôle qui a déclenché — la
                // garde d'invocation (règle 6) est *a posteriori*, elle ne peut pas
                // promettre l'annulation que le reçu `init` (règle 5), lui, garantit.
                return AgentRunResult.Fail(AgentStatus.Blocked, BlockedMessage(parsed.BlockedBy));
            }

            if (parsed.IgnoredResults > 0)
                _log.Warn($"Actions : {parsed.IgnoredResults} résultat(s) d'outil écarté(s) " +
                          "— identifiant inconnu ou appel déjà résolu (§7.14.9).");

            var status = TerminalStatus(parsed.Terminal, exit, parsed.Text.Length > 0);

            if (status == AgentStatus.Ok)
            {
                _log.Info($"Actions : appel terminé en {elapsed:F1} s " +
                          $"({parsed.Turns} tour(s), {parsed.Calls.Count} appel(s) d'outil, " +
                          $"{parsed.Text.Length} caractères rendus).");
                return new AgentRunResult(AgentStatus.Ok, parsed.Text, null, parsed.Calls,
                                          parsed.Terminal, exit, parsed.SawInit);
            }

            // §7.14.9, contrat 5 — le CLI a échoué, mais on GARDE le texte, les appels ET
            // le reçu `init` : un outil qui a réussi avant l'erreur du CLI est un effet
            // ACQUIS, et le transformer en « rien n'a eu lieu » est exactement ce qui
            // autoriserait un rejeu (AST-03). `Evidence` le lit dans `Calls`, et la
            // présence du reçu est ce qui sépare « rien n'a démarré » de « on n'a pas vu ».
            _log.Warn($"Actions : terminaison anormale (terminal {parsed.Terminal}, code {exit}, " +
                      $"{elapsed:F1} s, {parsed.Calls.Count} appel(s) d'outil, " +
                      $"{stderr.Length} caractère(s) sur la sortie d'erreur).");
            // « Réponse inattendue de l'agent. » : la phrase qu'ActionService rend déjà, même clé.
            return new AgentRunResult(status, parsed.Text,
                                      Loc.T(status == AgentStatus.Unreadable
                                          ? "Actions_ReponseInattendue"
                                          : "Agent_EndedWithError"),
                                      parsed.Calls, parsed.Terminal, exit, parsed.SawInit);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            _log.Warn("Actions : délai dépassé, processus arrêté.");
            return AgentRunResult.Fail(AgentStatus.TimedOut, Loc.T("Agent_TimedOut"));
        }
        catch (OperationCanceledException)
        {
            return AgentRunResult.Fail(AgentStatus.Cancelled, Loc.T("Agent_Cancelled"));
        }
        catch (Exception ex)
        {
            _log.Error("Actions : échec inattendu de l'appel à l'agent", ex);
            return AgentRunResult.Fail(AgentStatus.Failed, Loc.T("Agent_Failed"));
        }
    }

    /// <summary>Outil que le CLI ajoute LUI-MÊME dès qu'on passe <c>--json-schema</c>
    /// (§7.14.7, piège 13). Attendu par le reçu à cette seule condition — inconditionnel,
    /// on perdrait la détection d'un ajout futur.</summary>
    public const string StructuredOutputTool = "StructuredOutput";

    /// <summary>La ligne de commande d'un appel, et ce que son reçu a le droit de
    /// contenir. Les comptages servent le journal (§13 : des nombres, jamais des noms).</summary>
    public sealed record AgentInvocation(
        IReadOnlyList<string> Args, HashSet<string> Expected,
        int AllowedCount, int DeniedServerCount, int DeniedToolCount);

    /// <summary>
    /// Toute la barrière du §7.14.4, en une fonction PURE — c'est délibéré. Ce calcul a
    /// mis la fonctionnalité entière à terre deux fois de suite (Annexe D 92 puis 93) sans
    /// qu'aucun test ne puisse s'y accrocher, parce qu'il vivait au milieu d'un lancement
    /// de processus. Il est désormais vérifiable sans micro, sans réseau et sans CLI.
    /// </summary>
    /// <param name="serverNames">Le relevé de <c>claude mcp list</c>, tel quel.</param>
    public static AgentInvocation BuildInvocation(AgentCall call, IReadOnlyList<string> serverNames)
    {
        var allowed = call.AllowedMcpTools.Where(IsAllowableMcpTool)
                          .Distinct(StringComparer.Ordinal).ToList();
        var allowedSet = new HashSet<string>(allowed, StringComparer.Ordinal);

        // LES SERVEURS INUTILISÉS SONT REFUSÉS NOMMÉMENT. Mesuré (Annexe D 92) : la
        // denylist des outils intégrés ne touche pas les serveurs MCP, et un serveur
        // stdio charge ses outils D'EMBLÉE — trois outils de `keyword-planner` restaient
        // donc dans `init.tools`, que le reçu voyait comme inattendus. Résultat : TOUS
        // les appels étaient abandonnés.
        //
        // Un serveur qui fournit un outil autorisé n'est évidemment PAS refusé : un
        // refus l'emporte sur une autorisation, ce serait s'interdire soi-même. Le
        // serveur CIBLE D'UNE DÉCOUVERTE est exempté pour la même raison : son allowlist
        // est vide par construction, et le refuser refusait la découverte elle-même
        // (Annexe D 93 — c'est ce qui rendait tout le lot inopérant).
        var usedServers = allowed.Select(ServerTokenOfTool)
                                 .Where(t => t is not null)
                                 .ToHashSet(StringComparer.Ordinal)!;
        if (call.DiscoveryServer is { Length: > 0 } target)
            usedServers.Add(ServerToken(target));

        var deniedServers = serverNames
            .Select(ServerToken)
            .Where(t => !usedServers.Contains(t))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var deniedServerSet = new HashSet<string>(deniedServers, StringComparer.Ordinal);

        // §7.14.4, règle 2 bis — LA barrière côté MCP. Le reçu `init` ne voit pas les
        // outils MCP (Annexe D 94) : sans ce refus nominal, un `permissions.allow` dans
        // les réglages personnels de l'utilisateur rendrait appelable un outil que nous
        // n'avons pas autorisé, sans que rien ne le détecte. Mesuré (Annexe D 95) : le
        // refus nominal l'emporte, et l'outil disparaît jusque de `ToolSearch`.
        //
        // Inutile de nommer un outil dont le serveur est DÉJÀ refusé en bloc — la ligne
        // de commande n'y gagnerait que de la longueur.
        var deniedTools = (call.KnownMcpTools ?? Array.Empty<string>())
            .Where(IsAllowableMcpTool)
            .Where(t => !allowedSet.Contains(t))
            .Where(t => ServerTokenOfTool(t) is not { } srv || !deniedServerSet.Contains(srv))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var args = new List<string> { "-p", "--output-format", "stream-json", "--verbose" };

        // §7.14.8 — le modèle est LE facteur de latence (Annexe D 102) : 107 s en Opus
        // par défaut contre 36 s en sonnet/low, à travail et résultat identiques. Les
        // valeurs sont bornées par Sanitize, donc rien d'arbitraire n'atteint la ligne
        // de commande.
        if (call.Model is { Length: > 0 } model) { args.Add("--model"); args.Add(model); }
        if (call.Effort is { Length: > 0 } effort) { args.Add("--effort"); args.Add(effort); }

        // §7.14.7, piège 8 (périmé en v1.7) : la sortie structurée EST garantie par le
        // CLI. Corollaire piège 13 : le drapeau ajoute `StructuredOutput` au reçu.
        if (call.JsonSchema is { Length: > 0 } schema)
        {
            args.Add("--json-schema");
            args.Add(schema);
        }

        args.Add("--allowedTools");
        args.Add(SchemaLoader);
        args.AddRange(allowed);

        args.Add("--disallowedTools");
        args.AddRange(DeniedTools);
        args.AddRange(deniedServers);
        args.AddRange(deniedTools);

        if (call.SessionId is not null)
        {
            args.Add(call.Resume ? "--resume" : "--session-id");
            args.Add(call.SessionId);
        }

        // Ce que le reçu `init` a le droit de contenir : les outils INTÉGRÉS attendus,
        // plus les outils MCP autorisés au cas où une version future les y listerait.
        var expected = new HashSet<string>(allowed, StringComparer.Ordinal) { SchemaLoader };
        if (call.JsonSchema is { Length: > 0 }) expected.Add(StructuredOutputTool);

        return new AgentInvocation(args, expected, allowed.Count, deniedServers.Count, deniedTools.Count);
    }

    /// <summary>Lequel des deux contrôles du §7.14.4 a abandonné l'appel — le message rendu
    /// à l'utilisateur en dépend (§7.14.7, piège 16, Annexe D 153). Le reçu `init` (règle 5)
    /// agit AVANT le premier jeton : « annulée » reste vrai. La garde d'invocation (règle 6)
    /// relit le flux APRÈS la fin du processus : *a posteriori*, l'effet est potentiellement
    /// acquis.</summary>
    public enum BlockOrigin { None, Receipt, Invocation }

    /// <summary>Ce qu'un flux `stream-json` a produit. PUBLIC parce que testable : ce
    /// parseur porte desormais le verdict de succes ou d'echec d'une operation reelle
    /// (§7.14.9), et la garde d'invocation (§7.14.4, regle 6). <see cref="BlockedBy"/> dit
    /// LEQUEL des deux contrôles a abandonné, quand <see cref="Blocked"/> est renseigné.</summary>
    /// <param name="Terminal">Le verdict terminal du CLI (§7.14.9, contrat 4) : un texte
    /// final non vide ne vaut plus <see cref="AgentStatus.Ok"/> à lui seul.</param>
    /// <param name="IgnoredResults">Nombre de <c>tool_result</c> écartés — identifiant
    /// inconnu, ou appel déjà résolu (§7.14.9, contrat 3). On rend un NOMBRE, jamais les
    /// identifiants : le journal de VoxLocal ne porte que des comptes (§13), et
    /// <see cref="ReadStream"/> reste une fonction pure sans journal.</param>
    /// <param name="SawInit">Le reçu <c>init</c> a été lu : le CLI a ANNONCÉ une session
    /// (§7.14.9, AST-03). Son absence est la moitié de la seule preuve qu'une reprise n'a
    /// rien lancé — l'autre moitié étant que le processus soit allé à sa propre fin.</param>
    public sealed record StreamResult(
        string Text, int Turns, string? Blocked, IReadOnlyList<AgentToolCall> Calls,
        BlockOrigin BlockedBy = BlockOrigin.None,
        CliTerminal Terminal = CliTerminal.Absent,
        int IgnoredResults = 0,
        bool SawInit = false);

    /// <summary>§7.14.4 règles 5/6, §7.14.7 piège 16 — le message d'abandon rendu à
    /// l'utilisateur dépend du contrôle qui a déclenché. Le reçu `init` (règle 5, préventif)
    /// garde « annulée » : il agit avant le premier jeton, rien n'a eu lieu. La garde
    /// d'invocation (règle 6, *a posteriori*) relit le flux après la fin du processus :
    /// l'effet est potentiellement acquis, et le message le DIT plutôt que d'affirmer une
    /// annulation qu'on n'a pas obtenue (Annexe D 103, prise en défaut sur son propre
    /// terrain — Annexe D 153). Le nom de l'outil, lui, ne part qu'au journal (§13).
    /// Fonction pure : testée sans CLI.</summary>
    internal static string BlockedMessage(BlockOrigin origin) => Loc.T(origin switch
    {
        BlockOrigin.Invocation => "Agent_Blocked_Invocation",
        _ => "Agent_Blocked_Receipt",
    });

    /// <summary>
    /// §7.14.9, contrat 4 (révision AST-06) — « du texte rendu » ne vaut plus
    /// <see cref="AgentStatus.Ok"/> à lui seul : le statut terminal du CLI et son code de
    /// sortie sont retenus. Fonction PURE, testée sans CLI — c'est elle qui décide, pas
    /// l'appel de processus (doctrine <c>BuildInvocation</c>, Annexe D 92-93).
    ///
    /// Un code de sortie non nul ou un terminal en erreur donne
    /// <see cref="AgentStatus.Failed"/> ; le texte et les appels sont CONSERVÉS par
    /// l'appelant (contrat 5). Un terminal muet (<see cref="CliTerminal.Unknown"/>) est
    /// toléré : le verdict vient alors des issues d'outils.
    /// </summary>
    internal static AgentStatus TerminalStatus(CliTerminal terminal, int exitCode, bool hasText)
    {
        if (terminal == CliTerminal.Failed || exitCode != 0) return AgentStatus.Failed;
        // Sans texte final, il n'y a rien à rendre à l'utilisateur — y compris quand le
        // flux s'est arrêté avant son événement `result` (terminal absent).
        return hasText ? AgentStatus.Ok : AgentStatus.Unreadable;
    }

    /// <summary>
    /// Deux contrôles en une passe (§7.14.4, règles 5 et 6) :
    ///
    /// — le REÇU : la première ligne de <c>stream-json</c> est l'événement <c>init</c>,
    ///   qui déclare les outils exposés. Un outil INTÉGRÉ ajouté par une version future
    ///   du CLI y est détecté avant le premier jeton. Le reçu ne dit RIEN des outils MCP :
    ///   leurs schémas sont différés et n'entrent jamais dans <c>init.tools</c>
    ///   (Annexe D 94) — ne jamais lui refaire porter cette promesse ;
    ///
    /// — la GARDE D'INVOCATION : ce que le modèle a réellement appelé. C'est elle qui
    ///   couvre le MCP, et le seul filet de l'appel de découverte.
    /// </summary>
    public static StreamResult ReadStream(string stdout, HashSet<string> expected)
    {
        var text = new StringBuilder();
        var calls = new List<AgentToolCall>();
        // §7.14.9 — l'identifiant d'appel relie un `tool_use` à son `tool_result`, seul
        // endroit où l'issue d'une opération est dite STRUCTURELLEMENT (`is_error`).
        //
        // Contrat 3 (révision AST-06), IDENTIFIANTS DUPLIQUÉS : le PREMIER `tool_use` qui
        // porte un identifiant le possède. Un second appel réutilisant le même identifiant
        // n'est pas indexé — il reste donc `Pending`, c'est-à-dire indéterminé, jamais
        // « réussi » par ricochet du résultat de son homonyme. RÉSULTATS HORS ORDRE : le
        // rattachement se fait par identifiant, jamais par rang, donc un résultat qui
        // arrive après d'autres appels retrouve le sien. Un second résultat pour un appel
        // DÉJÀ résolu ne rétrograde rien : le premier fait foi, le suivant est compté
        // dans `ignores`.
        var byId = new Dictionary<string, int>(StringComparer.Ordinal);
        int turns = 0;
        int ignores = 0;
        var terminal = CliTerminal.Absent;
        bool sawInit = false;

        foreach (var line in stdout.Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed[0] != '{') continue;

            JsonElement root;
            try
            {
                using var doc = JsonDocument.Parse(trimmed);
                root = doc.RootElement.Clone();
            }
            catch (JsonException) { continue; }

            var type = Str(root, "type");
            if (type == "system" && Str(root, "subtype") == "init")
            {
                // §7.14.9 (AST-03) : relevé AVANT le contrôle du reçu. Le CLI a annoncé sa
                // session, c'est un fait — même si nous refusons ensuite de continuer.
                sawInit = true;
                var unexpected = VerifyReceipt(root, expected);
                if (unexpected is not null)
                    return new StreamResult("", 0,
                        $"le reçu init exposait « {unexpected} »", Array.Empty<AgentToolCall>(),
                        BlockOrigin.Receipt, SawInit: true);
            }
            else if (type == "assistant")
            {
                // §7.14.4, règle 6 — la GARDE D'INVOCATION. Le reçu `init` ne voit pas
                // les outils MCP (Annexe D 94) ; ce que le modèle a réellement APPELÉ,
                // lui, est nommé dans le flux. C'est le seul contrôle qui couvre l'appel
                // de découverte, dont l'allowlist ne peut pas être close.
                foreach (var call in ToolUses(root))
                {
                    if (!expected.Contains(call.Name))
                        return new StreamResult("", 0,
                            $"l'agent a appelé « {call.Name} », hors de l'allowlist du tour",
                            Array.Empty<AgentToolCall>(), BlockOrigin.Invocation);
                    if (call.Id.Length > 0) byId.TryAdd(call.Id, calls.Count);
                    calls.Add(call);
                }
            }
            else if (type == "user")
            {
                // §7.14.9 — le verdict de chaque appel. Sans lui, « le CLI a rendu du
                // texte » se confondait avec « l'opération a eu lieu » (Annexe D 103).
                foreach (var (id, failure) in ToolResults(root))
                {
                    // Identifiant inconnu : ÉCARTÉ. Jamais appliqué au dernier appel vu —
                    // c'est ce raccourci qui ferait passer l'échec d'un outil pour celui
                    // d'un autre (§7.14.9, contrat 2).
                    if (!byId.TryGetValue(id, out int i) || calls[i].Outcome != ToolOutcome.Pending)
                    {
                        ignores++;
                        continue;
                    }
                    calls[i] = calls[i] with
                    {
                        Outcome = failure ? ToolOutcome.Failed : ToolOutcome.Succeeded,
                    };
                }
            }
            else if (type == "result")
            {
                // Bornes numériques (§7.14.9, contrat 6) : `GetInt32` JETTE sur un nombre
                // qui ne tient pas dans un entier 32 bits, et `num_turns` vient d'un
                // processus tiers. Un compte illisible ou négatif vaut 0 — c'est un
                // chiffre de journal, il ne décide de rien.
                turns = root.TryGetProperty("num_turns", out var t) &&
                        t.ValueKind == JsonValueKind.Number && t.TryGetInt32(out int n) && n > 0
                    ? n : 0;
                terminal = ReadTerminal(root);
                var result = Str(root, "result");
                if (result is { Length: > 0 }) text.Append(result);
            }
        }

        return new StreamResult(text.ToString().Trim(), turns, null, calls,
                                BlockOrigin.None, terminal, ignores, sawInit);

        static string? Str(JsonElement e, string name)
            => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        // §7.14.9, contrat 6 — VALIDER LA FORME AVANT DE LIRE. `TryGetProperty` n'est pas
        // un « try » : il JETTE une `InvalidOperationException` sur un élément qui n'est
        // pas un objet. Un `{"type":"assistant","message":"..."}` — flux d'une version
        // future, ou simple ligne mal formée d'un tiers — faisait donc remonter une
        // exception de tout `ReadStream`, et l'appel entier se perdait en « échec
        // inattendu ». Un champ d'un autre type n'est pas une valeur par défaut : c'est
        // une forme inattendue, et on l'ignore sans rien conclure.
        static IEnumerable<JsonElement> Blocks(JsonElement root)
        {
            if (!root.TryGetProperty("message", out var message) ||
                message.ValueKind != JsonValueKind.Object ||
                !message.TryGetProperty("content", out var content) ||
                content.ValueKind != JsonValueKind.Array)
                yield break;
            foreach (var block in content.EnumerateArray())
                if (block.ValueKind == JsonValueKind.Object) yield return block;
        }

        static IEnumerable<AgentToolCall> ToolUses(JsonElement root)
        {
            foreach (var block in Blocks(root))
            {
                if (Str(block, "type") != "tool_use") continue;
                var name = Str(block, "name");
                if (name is null) continue;
                var arguments = block.TryGetProperty("input", out var input)
                    ? input.GetRawText() : "{}";
                // Un `tool_use` sans identifiant lisible ne pourra jamais être rattaché :
                // il naît et reste `Pending` (§7.14.9, contrat 1).
                yield return new AgentToolCall(Str(block, "id") ?? "", name, arguments);
            }
        }

        // Le verdict terminal du CLI. Seul un signal d'erreur EXPLICITE dégrade : un
        // `result` muet reste `Unknown`, parce qu'un format futur ne doit pas faire passer
        // un succès pour un échec (même précédent que le reçu `init` sans `tools`).
        static CliTerminal ReadTerminal(JsonElement root)
        {
            if (root.TryGetProperty("is_error", out var e) && e.ValueKind == JsonValueKind.True)
                return CliTerminal.Failed;
            return Str(root, "subtype") switch
            {
                "success" => CliTerminal.Succeeded,
                null => CliTerminal.Unknown,
                _ => CliTerminal.Failed,
            };
        }

        static IEnumerable<(string Id, bool Failed)> ToolResults(JsonElement root)
        {
            foreach (var block in Blocks(root))
            {
                if (Str(block, "type") != "tool_result") continue;
                if (Str(block, "tool_use_id") is not { } id) continue;
                bool failure = block.TryGetProperty("is_error", out var e)
                             && e.ValueKind == JsonValueKind.True;
                yield return (id, failure);
            }
        }
    }

    /// <summary>Rend le premier outil inattendu, ou <c>null</c> si le reçu est conforme.
    /// Un <c>init</c> sans tableau <c>tools</c> est traité comme conforme : il vient
    /// d'une version dont le format a changé, et bloquer là-dessus rendrait la
    /// fonctionnalité inutilisable sans rien protéger — la denylist reste en place.</summary>
    private static string? VerifyReceipt(JsonElement init, HashSet<string> expected)
    {
        if (!init.TryGetProperty("tools", out var tools) || tools.ValueKind != JsonValueKind.Array)
            return null;

        foreach (var tool in tools.EnumerateArray())
        {
            if (tool.ValueKind != JsonValueKind.String) continue;
            var name = tool.GetString();
            if (name is null || expected.Contains(name)) continue;
            return name;
        }
        return null;
    }

    /// <summary>
    /// Lance le CLI. Le prompt part par l'ENTRÉE STANDARD et jamais en argument : une
    /// instruction dictée peut contenir n'importe quel caractère, et un <c>.cmd</c>
    /// s'exécute nécessairement via <c>cmd.exe</c>, qui réinterprète <c>&amp;</c>,
    /// <c>|</c>, <c>^</c>… Les arguments restants sont des drapeaux et des noms d'outils
    /// validés par <see cref="McpToolPattern"/> — aucun caractère à réinterpréter.
    /// </summary>
    private async Task<(int Exit, string Stdout, string Stderr, bool Overflow)> RunProcessAsync(
        IReadOnlyList<string> args, string? stdin, TimeSpan timeout, CancellationToken ct)
    {
        var exe = Executable!;
        bool viaCmd = exe.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase)
                   || exe.EndsWith(".bat", StringComparison.OrdinalIgnoreCase);

        var psi = new ProcessStartInfo
        {
            FileName = viaCmd ? Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe" : exe,
            WorkingDirectory = WorkingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = new UTF8Encoding(false),
            StandardErrorEncoding = new UTF8Encoding(false),
        };

        if (viaCmd)
        {
            psi.ArgumentList.Add("/c");
            psi.ArgumentList.Add(exe);
        }
        foreach (var a in args) psi.ArgumentList.Add(a);

        using var proc = new Process { StartInfo = psi };
        proc.Start();

        // C5 (audit 29/07, §7.14.4) : inscrire l'arbre au registre des processus vivants dès
        // qu'il tourne. Fermer la bulle dans la seconde qui suit « Exécuter », ou quitter
        // VoxLocal pendant une action de 10-112 s, doit tuer cmd→node→CLI et ses connecteurs
        // MCP — jamais les laisser orphelins. `TeardownOnce` vide ce registre.
        int id = proc.Id;
        LiveProcesses[id] = proc;
        // Le chemin NOMINAL ne tue jamais : le CLI doit finir de vider stdout pour que
        // `ReadStream` y voie le `result` (régression notée au §7.14.4). Le drapeau n'est
        // posé qu'une fois stdout ET stderr entièrement lus ; il n'y a plus rien à perdre.
        bool nominal = false;
        try
        {
            // Écrire en UTF-8 sans BOM : un BOM en tête de prompt se retrouverait dans
            // l'instruction elle-même.
            await using (var input = new StreamWriter(proc.StandardInput.BaseStream, new UTF8Encoding(false)))
            {
                if (stdin is not null) await input.WriteAsync(stdin.AsMemory(), ct).ConfigureAwait(false);
            }

            // §7.14.4 (Annexe D 161) : lecture BORNÉE en volume, sur un budget partagé par
            // les deux flux — `ReadToEndAsync` avalait sans plafond pendant toute la durée
            // autorisée.
            var budget = new OutputBudget(MaxOutputChars);
            var outTask = ReadBoundedAsync(proc.StandardOutput, budget, ct);
            var errTask = ReadBoundedAsync(proc.StandardError, budget, ct);

            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(timeout);

            // Attendre les LECTURES avant la sortie du processus : au-delà du plafond, le
            // tube n'est plus vidé et le CLI se bloquerait à l'écriture jusqu'à l'échéance —
            // l'échec serait rendu 240 s trop tard. Les lectures, elles, ont déjà la main.
            await Task.WhenAll(outTask, errTask).WaitAsync(deadline.Token).ConfigureAwait(false);

            var (stdout, overflowedOut) = await outTask.ConfigureAwait(false);
            var (stderr, overflowedErr) = await errTask.ConfigureAwait(false);
            // Sortie sans toucher à `ExitCode` : le processus n'a PAS fini, le lire lèverait.
            // `nominal` reste faux, donc la finally tue l'arbre (comme sur l'échéance).
            if (overflowedOut || overflowedErr) return (-1, string.Empty, string.Empty, true);

            await proc.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
            nominal = true;   // stdout intégralement lu : le chemin nominal ne tue pas
            return (proc.ExitCode, stdout, stderr, false);
        }
        finally
        {
            LiveProcesses.TryRemove(id, out _);
            // Sortie par exception ou annulation (WriteAsync, ReadToEndAsync ou
            // WaitForExitAsync annulés par `ct` ou par l'échéance) : l'arbre ENTIER,
            // cmd.exe → node → CLI. Tuer le seul cmd.exe laisserait un agent en cours,
            // avec ses outils. `throw` implicite : la finally ne mange pas l'exception,
            // et l'appelant distingue toujours délai (TimedOut) et annulation (Cancelled).
            if (!nominal) TryKillTree(proc);
        }
    }

    /// <summary>Budget de lecture PARTAGÉ par stdout et stderr : le plafond du §7.14.4 est
    /// cumulé sur les deux flux, jamais appliqué à chacun — un CLI bavard peut l'être sur
    /// l'un comme sur l'autre, et c'est la somme qui pèse en mémoire. <c>Interlocked</c> :
    /// les deux lectures avancent en parallèle.</summary>
    internal sealed class OutputBudget
    {
        private int _remaining;

        public OutputBudget(int maxChars) => _remaining = maxChars;

        /// <summary>Retire <paramref name="compte"/> caractères ; rend <c>false</c> dès que
        /// le plafond est franchi — et le reste pour les DEUX flux, le compteur ne remontant
        /// jamais.</summary>
        public bool TryConsume(int count) => Interlocked.Add(ref _remaining, -count) >= 0;
    }

    /// <summary>Lit un flux de sortie du CLI en le bornant au budget partagé (§7.14.4,
    /// Annexe D 161). Ne lève JAMAIS pour cause de volume : elle rend un drapeau que
    /// l'appelant transforme en échec nommé — le §13 veut un message, pas un plantage. Sur
    /// dépassement, ce qui a déjà été lu est ABANDONNÉ (aucune chaîne de 16 Mo n'est
    /// matérialisée, et une sortie tronquée ne doit jamais être analysée comme complète,
    /// §7.14.9) et le flux cesse d'être vidé : l'appelant tue l'arbre. Lecture PAR BLOCS,
    /// testable sur un <c>MemoryStream</c> sans lancer le moindre processus.</summary>
    internal static async Task<(string Text, bool Overflowed)> ReadBoundedAsync(
        TextReader reader, OutputBudget budget, CancellationToken ct)
    {
        var block = new char[8192];
        var accumulated = new StringBuilder();
        while (true)
        {
            int read = await reader.ReadAsync(block.AsMemory(), ct).ConfigureAwait(false);
            if (read == 0) return (accumulated.ToString(), false);
            if (!budget.TryConsume(read)) return (string.Empty, true);
            accumulated.Append(block, 0, read);
        }
    }

    /// <summary>Tue un arbre de processus (cmd → node → CLI) sans jamais lever : il peut être
    /// déjà mort, jamais démarré ou déjà disposé — <see cref="Process.HasExited"/> lève alors
    /// <see cref="InvalidOperationException"/>. Un démontage ne doit pas échouer sur un cadavre
    /// (« dégrader, pas mourir », §10.3).</summary>
    internal static void TryKillTree(Process proc)
    {
        try
        {
            if (!proc.HasExited) proc.Kill(entireProcessTree: true);
        }
        catch { /* déjà mort, jamais démarré ou disposé */ }
    }

    /// <summary>Tue tous les agents encore vivants et vide le registre. Appelé par
    /// <c>App.TeardownOnce</c> : quitter VoxLocal (menu, arrêt Windows, MAJ Velopack) ne doit
    /// jamais laisser un arbre cmd→node→CLI orphelin, connecteurs MCP compris (C5, §7.14.4).
    /// <see cref="ConcurrentDictionary{TKey,TValue}.Values"/> rend un instantané : sûr même si
    /// une action en cours retire sa propre entrée en même temps.</summary>
    internal static void KillLiveProcesses()
    {
        foreach (var proc in LiveProcesses.Values) TryKillTree(proc);
        LiveProcesses.Clear();
    }
}
