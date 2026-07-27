// Services/ClaudeCodeAgent.cs — délégation des actions au CLI Claude Code (§7.14, lot 19).
// Ne connaît NI WPF NI les bulles : lance un processus, vérifie son reçu, rend du texte.
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace VoxLocal.Services;

/// <summary>Issue d'un appel à l'agent. <see cref="AgentStatus.Blocked"/> est le seul
/// statut qui ne vient pas du réseau : c'est le reçu <c>init</c> qui a refusé de
/// continuer (§7.14.4, règle 4).</summary>
public enum AgentStatus
{
    Ok,
    NotInstalled,   // Claude Code introuvable sur la machine
    Blocked,        // le reçu init exposait un outil non attendu — rien n'a été envoyé
    TimedOut,
    Unreadable,     // sortie vide ou illisible
    Failed,
}

public sealed record AgentRunResult(AgentStatus Status, string Text, string? Message = null)
{
    public bool IsOk => Status == AgentStatus.Ok;

    public static AgentRunResult Fail(AgentStatus status, string message)
        => new(status, "", message);
}

/// <summary>Un serveur tel que le rend <c>claude mcp list</c> (§7.14.3). <see cref="Hint"/>
/// est la manœuvre exacte à faire — dans Claude Code, jamais dans VoxLocal.</summary>
public sealed record McpServerStatus(string Name, string State, bool IsUsable, string? Hint);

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
    private static readonly string[] DeniedTools =
    [
        "Bash", "BashOutput", "KillShell", "PowerShell",
        "Write", "Edit", "MultiEdit", "NotebookEdit", "Read", "Glob", "Grep",
        "WebFetch", "WebSearch",
        "Task", "Agent", "TaskOutput", "TaskStop", "SendMessage",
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

    /// <summary>Dernier relevé de <c>claude mcp list</c>. Sert à REFUSER nommément les
    /// serveurs dont on n'utilise aucun outil — sans quoi leurs outils restent exposés
    /// (voir <see cref="RunAsync"/>).</summary>
    private IReadOnlyList<McpServerStatus> _knownServers = Array.Empty<McpServerStatus>();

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
                _log.Info(_executable is null
                    ? "Actions : Claude Code introuvable (ni PATH, ni npm global)."
                    : "Actions : Claude Code détecté.");   // §13 : jamais le chemin complet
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
        var candidates = new List<string>();

        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (appData.Length > 0)
        {
            candidates.Add(Path.Combine(appData, "npm", "claude.cmd"));
            candidates.Add(Path.Combine(appData, "npm", "claude.exe"));
        }

        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
        {
            var trimmed = dir.Trim();
            if (trimmed.Length == 0) continue;
            candidates.Add(Path.Combine(trimmed, "claude.cmd"));
            candidates.Add(Path.Combine(trimmed, "claude.exe"));
        }

        foreach (var candidate in candidates)
        {
            try { if (File.Exists(candidate)) return candidate; }
            catch { /* chemin PATH invalide : on continue */ }
        }
        return null;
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

        var (exit, stdout, _) = await RunProcessAsync(["mcp", "list"], null,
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

            bool usable = state.Contains("Connected", StringComparison.OrdinalIgnoreCase);
            servers.Add(new McpServerStatus(name, Normalize(state), usable, Hint(state, name)));
        }

        _log.Info($"Actions : {servers.Count} serveur(s) vu(s) par Claude Code, " +
                  $"{servers.Count(s => s.IsUsable)} utilisable(s). (code {exit})");
        lock (_gate) _knownServers = servers;
        return servers;

        static string Normalize(string state)
            => state.Contains("Connected", StringComparison.OrdinalIgnoreCase) ? "Connecté"
             : state.Contains("Needs authentication", StringComparison.OrdinalIgnoreCase) ? "Authentification requise"
             : state.Contains("Pending approval", StringComparison.OrdinalIgnoreCase) ? "En attente d'approbation"
             : state.Contains("Failed", StringComparison.OrdinalIgnoreCase) ? "Échec de connexion"
             : state;

        // §7.14.7, piège 9 : rien de tout cela ne se répare depuis VoxLocal — il faut une
        // session INTERACTIVE de Claude Code. La commande exacte, guillemets compris,
        // évite d'avoir à deviner comment citer un nom qui contient un espace.
        static string? Hint(string state, string name)
            => state.Contains("Needs authentication", StringComparison.OrdinalIgnoreCase)
                ? $"Ouvrez un terminal et lancez :  claude mcp login \"{name}\""
             : state.Contains("Pending approval", StringComparison.OrdinalIgnoreCase)
                ? "Lancez « claude » dans un terminal, puis approuvez ce serveur quand il vous le demande."
             : state.Contains("Connected", StringComparison.OrdinalIgnoreCase) ? null
             : "Vérifiez ce serveur dans Claude Code.";
    }

    /// <summary>
    /// Un appel à l'agent. <paramref name="allowedMcpTools"/> ne contient QUE des outils
    /// MCP : <see cref="SchemaLoader"/> y est ajouté ici, et rien d'autre ne peut s'y
    /// glisser (§7.14.4, règle 3).
    /// </summary>
    public async Task<AgentRunResult> RunAsync(
        string prompt,
        IReadOnlyCollection<string> allowedMcpTools,
        int timeoutSeconds,
        CancellationToken ct,
        string? sessionId = null,
        bool resume = false)
    {
        if (Executable is null)
            return AgentRunResult.Fail(AgentStatus.NotInstalled,
                "Claude Code n'est pas installé sur cette machine.");

        var allowed = allowedMcpTools.Where(IsAllowableMcpTool).Distinct(StringComparer.Ordinal).ToList();

        // LES SERVEURS INUTILISÉS SONT REFUSÉS NOMMÉMENT. Mesuré (Annexe D 92) : la
        // denylist des outils intégrés ne touche pas les serveurs MCP, et un serveur
        // stdio charge ses outils D'EMBLÉE — trois outils de `keyword-planner` restaient
        // donc dans `init.tools`, que le reçu voyait comme inattendus. Résultat : TOUS
        // les appels étaient abandonnés.
        //
        // Un serveur qui fournit un outil autorisé n'est évidemment PAS refusé : un
        // refus l'emporte sur une autorisation, ce serait s'interdire soi-même.
        var usedServers = allowed.Select(ServerTokenOfTool)
                                 .Where(t => t is not null)
                                 .ToHashSet(StringComparer.Ordinal)!;
        if (_knownServers.Count == 0)
            await ListServersAsync(ct).ConfigureAwait(false);   // besoin du relevé pour nommer les refus
        var deniedServers = _knownServers
            .Select(s => ServerToken(s.Name))
            .Where(t => !usedServers.Contains(t))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var args = new List<string> { "-p", "--output-format", "stream-json", "--verbose" };

        args.Add("--allowedTools");
        args.Add(SchemaLoader);
        args.AddRange(allowed);

        args.Add("--disallowedTools");
        args.AddRange(DeniedTools);
        args.AddRange(deniedServers);

        if (sessionId is not null)
        {
            args.Add(resume ? "--resume" : "--session-id");
            args.Add(sessionId);
        }

        var expected = new HashSet<string>(allowed, StringComparer.Ordinal) { SchemaLoader };
        var started = DateTime.UtcNow;

        // §13 : le NOMBRE d'outils autorisés, jamais leurs noms complets, jamais le
        // prompt, jamais le résultat.
        _log.Info($"Actions : appel à l'agent ({allowed.Count} outil(s) autorisé(s), " +
                  $"{deniedServers.Count} serveur(s) refusé(s)" +
                  (resume ? ", reprise de session)." : ")."));

        try
        {
            var (exit, stdout, stderr) = await RunProcessAsync(
                args, prompt, TimeSpan.FromSeconds(Math.Clamp(timeoutSeconds, 20, 600)), ct)
                .ConfigureAwait(false);

            double elapsed = (DateTime.UtcNow - started).TotalSeconds;
            var parsed = ReadStream(stdout, expected);

            if (parsed.Blocked is not null)
            {
                _log.Warn($"Actions : appel ABANDONNÉ — le reçu init exposait {parsed.Blocked}. " +
                          "Rien n'a été envoyé (§7.14.4).");
                return AgentRunResult.Fail(AgentStatus.Blocked,
                    "Action annulée par sécurité : l'agent exposait des outils inattendus.");
            }

            if (parsed.Text.Length > 0)
            {
                _log.Info($"Actions : appel terminé en {elapsed:F1} s " +
                          $"({parsed.Turns} tour(s), {parsed.Text.Length} caractères rendus).");
                return new AgentRunResult(AgentStatus.Ok, parsed.Text, null);
            }

            _log.Warn($"Actions : sortie inexploitable (code {exit}, {elapsed:F1} s, " +
                      $"{stderr.Length} caractère(s) sur la sortie d'erreur).");
            return AgentRunResult.Fail(AgentStatus.Unreadable, "Réponse inattendue de l'agent.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            _log.Warn("Actions : délai dépassé, processus arrêté.");
            return AgentRunResult.Fail(AgentStatus.TimedOut, "L'agent n'a pas répondu dans le délai imparti.");
        }
        catch (OperationCanceledException)
        {
            return AgentRunResult.Fail(AgentStatus.Failed, "Action annulée.");
        }
        catch (Exception ex)
        {
            _log.Error("Actions : échec inattendu de l'appel à l'agent", ex);
            return AgentRunResult.Fail(AgentStatus.Failed, "Action impossible — voir le journal.");
        }
    }

    private sealed record StreamResult(string Text, int Turns, string? Blocked);

    /// <summary>
    /// §7.14.4, règle 4 — LE contrôle qui survit à une mise à jour du CLI. La première
    /// ligne de <c>stream-json</c> est l'événement <c>init</c>, qui déclare les outils
    /// réellement exposés. S'il en contient un que nous n'attendons pas — outil ajouté
    /// par une version future, <c>permissions.allow</c> dans les réglages personnels de
    /// l'utilisateur — on abandonne AVANT le premier jeton.
    /// </summary>
    private static StreamResult ReadStream(string stdout, HashSet<string> expected)
    {
        var text = new StringBuilder();
        int turns = 0;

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
                var unexpected = VerifyReceipt(root, expected);
                if (unexpected is not null) return new StreamResult("", 0, unexpected);
            }
            else if (type == "result")
            {
                if (root.TryGetProperty("num_turns", out var t) && t.ValueKind == JsonValueKind.Number)
                    turns = t.GetInt32();
                var result = Str(root, "result");
                if (result is { Length: > 0 }) text.Append(result);
            }
        }

        return new StreamResult(text.ToString().Trim(), turns, null);

        static string? Str(JsonElement e, string name)
            => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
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
    private async Task<(int Exit, string Stdout, string Stderr)> RunProcessAsync(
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

        // Écrire en UTF-8 sans BOM : un BOM en tête de prompt se retrouverait dans
        // l'instruction elle-même.
        await using (var input = new StreamWriter(proc.StandardInput.BaseStream, new UTF8Encoding(false)))
        {
            if (stdin is not null) await input.WriteAsync(stdin.AsMemory(), ct).ConfigureAwait(false);
        }

        var outTask = proc.StandardOutput.ReadToEndAsync(ct);
        var errTask = proc.StandardError.ReadToEndAsync(ct);

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(timeout);

        try
        {
            await proc.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // L'arbre entier : cmd.exe → node → le CLI. Tuer le seul cmd.exe laisserait
            // un agent en cours d'exécution, avec ses outils.
            try { proc.Kill(entireProcessTree: true); } catch { /* déjà mort */ }
            throw;
        }

        return (proc.ExitCode,
                await outTask.ConfigureAwait(false),
                await errTask.ConfigureAwait(false));
    }
}
