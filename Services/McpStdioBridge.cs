// Services/McpStdioBridge.cs — pont JSON-RPC MCP sur stdio (lot 14, §7 du plan).
//
// ┌─ RÈGLE ABSOLUE (piège n°1) ─────────────────────────────────────────────┐
// │ RIEN d'autre que du JSON-RPC valide ne sort sur stdout. Un seul octet    │
// │ parasite corrompt le protocole. Tous les logs partent sur stderr.        │
// └──────────────────────────────────────────────────────────────────────────┘
//
// Transport (spec MCP 2025-11-25, transports/stdio) : une ligne JSON UTF-8 par
// message, \n terminateur, aucun retour à la ligne à l'intérieur d'un message.
//
// Ce process ne charge AUCUN moteur : pour tools/call, il relaie la demande à
// l'instance tray via le named pipe (étape 5). initialize/tools/list/ping sont
// traités localement (aucun micro requis).
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace VoxLocal.Services;

public static class McpStdioBridge
{
    // Version du protocole récupérée sur modelcontextprotocol.io (non devinée, cf.
    // journal §D-1). Renvoyée à défaut de version demandée par le client.
    private const string DefaultProtocolVersion = "2025-11-25";

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly SemaphoreSlim StdoutGate = new(1, 1);

    // La description EST le prompt qui décide si l'agent appelle l'outil (piège n°5).
    private const string AskUserDescription =
        "Pose une question à l'utilisateur et attend sa réponse ORALE (dictée au micro). " +
        "À utiliser pour TOUTE question, choix ou demande de précision : l'utilisateur " +
        "n'écrit pas au clavier et ne lit pas forcément le terminal. Le texte renvoyé est " +
        "sa réponse transcrite. Formule une question courte, une seule idée à la fois.";

    public static async Task<int> RunAsync()
    {
        LogErr("Pont MCP (--mcp-stdio) démarré.");

        Stream stdin, stdout;
        try
        {
            stdin = Console.OpenStandardInput();
            stdout = Console.OpenStandardOutput();
        }
        catch (Exception ex)
        {
            LogErr("Ouverture de stdin/stdout impossible : " + ex.Message);
            return 1;
        }

        // detectEncodingFromByteOrderMarks: un client conforme n'envoie pas de BOM
        // (la spec impose de l'UTF-8 nu), mais on absorbe un éventuel BOM plutôt
        // que de rejeter le premier message.
        using var reader = new StreamReader(stdin, Utf8, detectEncodingFromByteOrderMarks: true);

        while (true)
        {
            string? line;
            try
            {
                line = await reader.ReadLineAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                LogErr("Lecture de stdin échouée : " + ex.Message);
                break;
            }

            if (line is null) break;                       // EOF : le client a fermé stdin
            line = line.TrimStart((char)0xFEFF);           // BOM résiduel éventuel
            if (line.Trim().Length == 0) continue;

            string? response = await HandleMessageAsync(line).ConfigureAwait(false);
            if (response is not null)
                await WriteMessageAsync(stdout, response).ConfigureAwait(false);
        }

        LogErr("Pont MCP terminé (EOF sur stdin).");
        return 0;
    }

    private static async Task<string?> HandleMessageAsync(string line)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(line);
        }
        catch (JsonException)
        {
            return ErrorEnvelope(null, -32700, "Parse error");
        }

        using (doc)
        {
            var root = doc.RootElement;
            string method = root.TryGetProperty("method", out var m) && m.ValueKind == JsonValueKind.String
                ? m.GetString()!
                : "";
            JsonElement? id = root.TryGetProperty("id", out var idEl) && idEl.ValueKind != JsonValueKind.Null
                ? idEl.Clone()
                : null;

            switch (method)
            {
                case "initialize":
                    return HandleInitialize(id, root);

                case "notifications/initialized":
                case "notifications/cancelled":
                    return null;   // notifications : aucune réponse

                case "ping":
                    return ResultEnvelope(id, new JsonObject());

                case "tools/list":
                    return HandleToolsList(id);

                case "tools/call":
                    return await HandleToolsCallAsync(id, root).ConfigureAwait(false);

                default:
                    if (id is null) return null;   // notification inconnue : ignorée
                    return ErrorEnvelope(id, -32601, $"Method not found: {method}");
            }
        }
    }

    private static string HandleInitialize(JsonElement? id, JsonElement root)
    {
        // Négociation : on renvoie la version demandée par le client si elle est
        // une chaîne non vide (compatibilité maximale), sinon la nôtre (§D-1).
        string negotiated = DefaultProtocolVersion;
        if (root.TryGetProperty("params", out var p) &&
            p.TryGetProperty("protocolVersion", out var pv) &&
            pv.ValueKind == JsonValueKind.String &&
            !string.IsNullOrEmpty(pv.GetString()))
        {
            negotiated = pv.GetString()!;
        }

        var result = new JsonObject
        {
            ["protocolVersion"] = negotiated,
            ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
            ["serverInfo"] = new JsonObject { ["name"] = "voxlocal", ["version"] = "1.0.0" },
        };
        return ResultEnvelope(id, result);
    }

    private static string HandleToolsList(JsonElement? id)
    {
        var tool = new JsonObject
        {
            ["name"] = "ask_user",
            ["description"] = AskUserDescription,
            ["inputSchema"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["question"] = new JsonObject
                    {
                        ["type"] = "string",
                        ["description"] = "La question, formulée pour être comprise à l'oral : courte, une seule idée.",
                    },
                },
                ["required"] = new JsonArray("question"),
            },
        };
        return ResultEnvelope(id, new JsonObject { ["tools"] = new JsonArray(tool) });
    }

    // Étape 4 : câblage réel du pipe reporté à l'étape 5. On renvoie un résultat
    // d'ERREUR APPLICATIVE (isError), pas une erreur JSON-RPC : l'agent doit
    // pouvoir se rabattre sur du texte, jamais planter.
    private static Task<string?> HandleToolsCallAsync(JsonElement? id, JsonElement root)
    {
        var result = ToolTextResult("VoxLocal : outil pas encore câblé (étape 5).", isError: true);
        return Task.FromResult<string?>(ResultEnvelope(id, result));
    }

    // ─── Construction des enveloppes JSON-RPC ────────────────────────────────

    private static JsonObject ToolTextResult(string text, bool isError)
    {
        var result = new JsonObject
        {
            ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }),
        };
        if (isError) result["isError"] = true;
        return result;
    }

    private static string ResultEnvelope(JsonElement? id, JsonNode? result)
        => Envelope(id, o => o["result"] = result);

    private static string ErrorEnvelope(JsonElement? id, int code, string message)
        => Envelope(id, o => o["error"] = new JsonObject { ["code"] = code, ["message"] = message });

    private static string Envelope(JsonElement? id, Action<JsonObject> fill)
    {
        var resp = new JsonObject { ["jsonrpc"] = "2.0" };
        // id renvoyé tel quel (nombre ou chaîne) ; null explicite pour une erreur
        // de parsing (JSON-RPC 2.0).
        resp["id"] = id.HasValue ? JsonNode.Parse(id.Value.GetRawText()) : null;
        fill(resp);
        return resp.ToJsonString();   // compact : aucun retour à la ligne littéral
    }

    private static async Task WriteMessageAsync(Stream stdout, string json)
    {
        byte[] bytes = Utf8.GetBytes(json);
        await StdoutGate.WaitAsync().ConfigureAwait(false);
        try
        {
            await stdout.WriteAsync(bytes).ConfigureAwait(false);
            stdout.WriteByte((byte)'\n');
            await stdout.FlushAsync().ConfigureAwait(false);
        }
        finally
        {
            StdoutGate.Release();
        }
    }

    private static void LogErr(string message)
    {
        // stderr uniquement — jamais stdout (piège n°1). La spec autorise
        // explicitement du texte libre sur stderr pour le log.
        try { Console.Error.WriteLine($"[voxlocal-mcp] {message}"); } catch { /* stderr indisponible */ }
    }
}
