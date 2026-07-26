// Services/McpActionService.cs — actions dictées via le connector MCP (§7.14, lot 19).
// Ne connaît NI WPF NI les bulles. Étape 1 : registre + test de connexion.
using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Beta.Messages;
using VoxLocal.Models;

namespace VoxLocal.Services;

/// <summary>Issue d'un test de connexion (§7.14.3). Les statuts du plan CONTENU
/// (le serveur tiers a refusé) sont distincts de ceux du plan TRANSPORT (l'appel à
/// l'API Claude a échoué) — les confondre enverrait l'utilisateur corriger la mauvaise
/// clé.</summary>
public enum McpTestStatus
{
    Ok,
    NoApiKey,          // pas de clé API Claude (Paramètres → IA)
    NoToken,           // pas de jeton pour ce serveur (Paramètres → Actions)
    ApiKeyRejected,    // 401 de l'API Claude
    ServerRejected,    // le SERVEUR MCP a refusé — HTTP 200, l'échec est dans le corps
    RateLimited,
    Refused,
    Offline,
    TimedOut,
    Unreadable,
    Failed,
}

public sealed record McpToolInfo(string Name, string? Description);

/// <summary><see cref="Message"/> est prêt à être affiché tel quel, en français.</summary>
public sealed record McpTestResult(
    McpTestStatus Status,
    IReadOnlyList<McpToolInfo> Tools,
    string? Message = null)
{
    public bool IsOk => Status == McpTestStatus.Ok;

    public static McpTestResult Fail(McpTestStatus status, string message)
        => new(status, Array.Empty<McpToolInfo>(), message);
}

/// <summary>
/// §7.14.2 — VoxLocal ne parle JAMAIS directement à un serveur MCP. Les serveurs sont
/// déclarés dans la requête à l'API Claude et c'est Anthropic qui établit la connexion :
/// les résultats d'outils (un ticket, un e-mail, du texte écrit par un tiers) ne
/// touchent jamais cette machine, donc ne peuvent pas s'injecter dans notre boucle.
/// </summary>
public sealed class McpActionService
{
    /// <summary>En-tête beta du connector (§7.14.2). « …-04-04 » est déprécié.</summary>
    private const string ConnectorBeta = "mcp-client-2025-11-20";

    /// <summary>§7.14.3 — le test ne demande qu'une chose : nommer les outils. Le prompt
    /// interdit explicitement d'en appeler un, MAIS ce n'est pas ce qui garantit
    /// l'absence d'effet de bord : l'allowlist vide de la requête le fait, côté serveur.
    /// La consigne n'est là que pour éviter une réponse bavarde.</summary>
    private const string TestSystemPrompt = """
        Tu inspectes les outils mis à disposition par un serveur externe.

        Rends la liste EXACTE des outils auxquels tu as accès pour ce serveur : leur nom
        technique tel qu'il t'est présenté, et une description d'une ligne en français.

        N'appelle aucun outil. N'invente aucun nom : si tu ne vois aucun outil, rends une
        liste vide.
        """;

    private const string TestSchemaJson = """
        {
          "type": "object",
          "properties": {
            "tools": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "name": { "type": "string", "description": "Nom technique de l'outil." },
                  "description": { "type": "string", "description": "Une ligne, en français." }
                },
                "required": ["name"],
                "additionalProperties": false
              }
            }
          },
          "required": ["tools"],
          "additionalProperties": false
        }
        """;

    private readonly Logger _log;
    private readonly SettingsService _settings;
    private readonly CredentialStore _credentials;
    private readonly McpCredentialStore _tokens;

    private readonly object _clientGate = new();
    private AnthropicClient? _client;
    private string? _clientKey;

    public McpActionService(Logger log, SettingsService settings,
        CredentialStore credentials, McpCredentialStore tokens)
    {
        _log = log;
        _settings = settings;
        _credentials = credentials;
        _tokens = tokens;
    }

    /// <summary>
    /// §7.14.1 : sans activation, sans clé API et sans serveur configuré, la
    /// fonctionnalité est INVISIBLE — pas désactivée, invisible.
    ///
    /// Les BULLES en font partie (§0 du plan, défaut appliqué) : la confirmation d'une
    /// action n'a aucune autre surface possible — une fenêtre WS_EX_NOACTIVATE ne prend
    /// jamais le focus clavier (§7.9.3). Sans elles, une action ne pourrait pas être
    /// confirmée, donc ne doit pas pouvoir être lancée.
    /// </summary>
    /// <remarks>Un serveur sans jeton utilisable ne compte pas : le critère est « au
    /// moins un serveur exploitable », pas « au moins un serveur déclaré » — sinon le
    /// bouton « Agir » apparaîtrait pour échouer au premier clic.</remarks>
    public bool IsAvailable
    {
        get
        {
            var actions = _settings.Current.Actions;
            if (!actions.Enabled || !_settings.Current.Bubble.Enabled || !_credentials.HasKey)
                return false;
            var withToken = _tokens.KnownServers();
            return actions.Servers.Any(s => withToken.Contains(s.Name));
        }
    }

    public void InvalidateClient()
    {
        lock (_clientGate)
        {
            _client = null;
            _clientKey = null;
        }
    }

    /// <summary>
    /// §7.14.3 — « Tester la connexion » : rend les outils exposés par le serveur.
    ///
    /// SANS EFFET DE BORD PAR CONSTRUCTION : l'allowlist envoyée est VIDE
    /// (`default_config.enabled = false`, aucun `configs`), donc aucun outil n'est
    /// appelable — c'est le serveur qui l'empêche, pas la bonne volonté du modèle.
    /// Ne lève jamais : toute erreur revient en <see cref="McpTestResult"/> affichable.
    /// </summary>
    public async Task<McpTestResult> TestConnectionAsync(McpServerConfig server, CancellationToken ct)
    {
        if (server is null || server.Name.Length == 0 || server.Url.Length == 0)
            return McpTestResult.Fail(McpTestStatus.Failed, "Renseignez d'abord un nom et une URL.");
        if (!server.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return McpTestResult.Fail(McpTestStatus.Failed,
                "L'adresse doit commencer par https:// — les serveurs locaux ne sont pas joignables (§7.14.2).");

        var apiKey = _credentials.Load();
        if (apiKey is null)
            return McpTestResult.Fail(McpTestStatus.NoApiKey,
                "Aucune clé API Claude — renseignez-la dans Paramètres → IA.");

        var token = _tokens.TryLoad(server.Name);
        if (token is null)
            return McpTestResult.Fail(McpTestStatus.NoToken,
                $"Aucun jeton enregistré pour « {server.Name} ».");

        var model = _settings.Current.Actions.Model;
        var started = DateTime.UtcNow;
        // §13 : le nom DÉCLARÉ du serveur et le modèle. Jamais l'URL (un serveur
        // auto-hébergé porte une identité d'organisation), jamais le jeton.
        _log.Info($"Actions : test de connexion (serveur {server.Name}, modèle {model}).");

        try
        {
            var response = await GetClient(apiKey).Beta.Messages.Create(new MessageCreateParams
            {
                Model = model,
                MaxTokens = 2048,
                Betas = [ConnectorBeta],
                // Les deux moitiés vont ENSEMBLE (§7.14.2) : un serveur déclaré sans
                // toolset correspondant est une erreur de validation.
                McpServers =
                [
                    new BetaRequestMcpServerUrlDefinition
                    {
                        Name = server.Name,
                        Url = server.Url,
                        AuthorizationToken = token,
                    },
                ],
                Tools =
                [
                    new BetaMcpToolset
                    {
                        McpServerName = server.Name,
                        // Les définitions DOIVENT être chargées pour que le modèle
                        // puisse les nommer (§7.14.3, correction du 26/07 : une
                        // allowlist vide les masque — mesuré à 467 tokens d'entrée,
                        // soit un prompt nu). Le type du défaut est
                        // BetaMcpToolDefaultConfig, celui des entrées par outil
                        // BetaMcpToolConfig — le compilateur tranche.
                        DefaultConfig = new BetaMcpToolDefaultConfig { Enabled = true },
                    },
                ],
                // LE garde-fou du test : l'API interdit toute émission d'appel d'outil.
                // Plus fort que l'allowlist vide, qui laissait le modèle demander pour
                // se faire refuser — ici il ne peut même pas demander.
                ToolChoice = new BetaToolChoiceNone(),
                OutputConfig = new BetaOutputConfig
                {
                    Format = new BetaJsonOutputFormat { Schema = ParseSchema() },
                },
                System = TestSystemPrompt,
                Messages =
                [
                    new()
                    {
                        Role = Role.User,
                        Content = $"Liste les outils du serveur « {server.Name} ».",
                    },
                ],
            }, ct).ConfigureAwait(false);

            double elapsed = (DateTime.UtcNow - started).TotalSeconds;

            // §7.12.4 : le refus se teste AVANT de lire le contenu.
            if (response.StopReason == "refusal")
                return McpTestResult.Fail(McpTestStatus.Refused, "Le modèle a refusé cette demande.");

            // LE PIÈGE CENTRAL DU LOT (§7.14.3) : un échec d'authentification du serveur
            // MCP n'est PAS une exception. L'appel à l'API Claude réussit (HTTP 200) et
            // l'échec vit dans un bloc de résultat d'outil en erreur.
            if (TryFindServerError(response, out var serverError))
            {
                _log.Warn($"Actions : le serveur {server.Name} a refusé la connexion " +
                          $"({serverError}) — hors API Claude.");
                return McpTestResult.Fail(McpTestStatus.ServerRejected,
                    $"Le service « {server.Name} » a refusé la connexion. Vérifiez l'adresse et le jeton.");
            }

            var raw = ExtractText(response);
            if (!TryReadTools(raw, out var tools))
            {
                _log.Warn($"Actions : réponse illisible au test (stop_reason={response.StopReason}).");
                return McpTestResult.Fail(McpTestStatus.Unreadable, "Réponse inattendue du service.");
            }

            var usage = response.Usage;
            _log.Info($"Actions : test terminé en {elapsed:F1} s — {tools.Count} outil(s) exposé(s) " +
                      $"par {server.Name}, {usage?.InputTokens ?? 0} tokens entrée / {usage?.OutputTokens ?? 0} sortie.");

            // Diagnostic d'un résultat vide, en une ligne : le NOMBRE DE TOKENS D'ENTRÉE
            // dit si les définitions d'outils étaient dans le contexte (quelques
            // centaines = prompt nu, donc rien n'a été chargé ; quelques milliers =
            // chargées, et c'est ailleurs qu'il faut chercher).
            if (tools.Count == 0)
                _log.Info($"Actions : aucun outil rapporté (stop_reason={response.StopReason}, " +
                          $"{response.Content.Count} bloc(s) de contenu). " +
                          "Moins de ~1000 tokens d'entrée = définitions absentes du contexte.");

            return tools.Count == 0
                ? new McpTestResult(McpTestStatus.Ok, tools,
                    $"Connexion établie, mais « {server.Name} » n'expose aucun outil visible.")
                : new McpTestResult(McpTestStatus.Ok, tools,
                    $"Connexion établie — {tools.Count} outil(s) exposé(s).");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Le seul appelant est le bouton « Tester la connexion », dont le jeton
            // d'annulation n'est déclenché QUE par le délai : dire « annulé » enverrait
            // l'utilisateur chercher ce qu'il a bien pu interrompre.
            return McpTestResult.Fail(McpTestStatus.TimedOut,
                $"Le service « {server.Name} » n'a pas répondu dans le délai imparti.");
        }
        catch (Exception ex)
        {
            return Classify(ex, server.Name);
        }
    }

    /// <summary>
    /// §7.14.3 — inspecte les blocs de résultat d'outil MCP. `is_error` est une branche
    /// d'échec à part entière : sans cette lecture, un jeton expiré donnerait un test
    /// « réussi » avec zéro outil, et l'utilisateur chercherait le problème ailleurs.
    /// </summary>
    private static bool TryFindServerError(BetaMessage response, out string detail)
    {
        detail = "";
        foreach (var block in response.Content)
        {
            if (!block.TryPickMcpToolResult(out var result) || result is null) continue;
            if (result.IsError != true) continue;
            detail = result.ToolUseID ?? "résultat d'outil en erreur";
            return true;
        }
        return false;
    }

    private static string ExtractText(BetaMessage response)
    {
        var parts = new List<string>();
        foreach (var block in response.Content)
        {
            if (block.TryPickText(out var text) && text is not null)
                parts.Add(text.Text);
        }
        return string.Join("\n", parts).Trim();
    }

    private static bool TryReadTools(string raw, out IReadOnlyList<McpToolInfo> tools)
    {
        tools = Array.Empty<McpToolInfo>();
        if (string.IsNullOrWhiteSpace(raw)) return false;

        try
        {
            using var doc = JsonDocument.Parse(raw);
            if (!doc.RootElement.TryGetProperty("tools", out var array) ||
                array.ValueKind != JsonValueKind.Array)
                return false;

            var list = new List<McpToolInfo>();
            foreach (var item in array.EnumerateArray())
            {
                if (!item.TryGetProperty("name", out var name)) continue;
                var value = name.GetString();
                if (string.IsNullOrWhiteSpace(value)) continue;
                string? description = item.TryGetProperty("description", out var d) ? d.GetString() : null;
                list.Add(new McpToolInfo(value.Trim(), description));
            }
            tools = list;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>Erreurs du plan TRANSPORT (l'appel à l'API Claude lui-même). Le plan
    /// CONTENU — le serveur tiers a refusé — ne passe jamais par ici (§7.14.3).</summary>
    private McpTestResult Classify(Exception ex, string serverName)
    {
        switch (ex)
        {
            case AnthropicUnauthorizedException:
                _log.Warn("Actions : clé API Claude refusée (401).");
                return McpTestResult.Fail(McpTestStatus.ApiKeyRejected,
                    "Clé API Claude refusée — vérifiez-la dans Paramètres → IA.");

            case AnthropicRateLimitException:
                return McpTestResult.Fail(McpTestStatus.RateLimited,
                    "Limite d'appels atteinte — réessayez dans un instant.");

            case AnthropicIOException:
                return McpTestResult.Fail(McpTestStatus.Offline,
                    "Pas de connexion — les actions nécessitent Internet.");

            case TaskCanceledException:
            case TimeoutException:
                return McpTestResult.Fail(McpTestStatus.TimedOut,
                    $"Le service « {serverName} » n'a pas répondu à temps.");

            case AnthropicApiException api:
                _log.Warn($"Actions : test échoué ({api.GetType().Name}).");
                return McpTestResult.Fail(McpTestStatus.Failed, "Test impossible — voir le journal.");

            default:
                _log.Error("Actions : échec inattendu du test de connexion", ex);
                return McpTestResult.Fail(McpTestStatus.Failed, "Test impossible — voir le journal.");
        }
    }

    /// <summary>Client DISTINCT de celui du §7.12, avec <c>MaxRetries = 0</c> (R3) :
    /// une reprise après délai rejouerait une requête dont les outils ont peut-être déjà
    /// tourné, donc dupliquerait l'effet de bord. Inutile ici, indispensable dès
    /// l'écriture — un seul client évite d'avoir à s'en souvenir.</summary>
    private AnthropicClient GetClient(string apiKey)
    {
        lock (_clientGate)
        {
            if (_client is not null && _clientKey == apiKey) return _client;
            _clientKey = apiKey;
            _client = new AnthropicClient
            {
                ApiKey = apiKey,
                Timeout = TimeSpan.FromSeconds(Math.Clamp(_settings.Current.Actions.TimeoutSeconds, 10, 300)),
                MaxRetries = 0,
            };
            return _client;
        }
    }

    private static Dictionary<string, JsonElement> ParseSchema()
        => JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(TestSchemaJson)!;
}
