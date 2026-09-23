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
// Ce process ne charge AUCUN moteur. Pour tools/call, il relaie la demande à
// l'instance tray via le named pipe (McpPipeServer). initialize/tools/list/ping
// sont traités localement (aucun micro requis).
//
// Dispatch CONCURRENT : chaque message est traité sur sa propre tâche pour que
// notifications/cancelled puisse être reçu et traité pendant qu'un tools/call
// (dictée, potentiellement long) est en cours.
using System.Collections.Concurrent;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace VoxLocal.Services;

public static class McpStdioBridge
{
    // Version du protocole récupérée sur modelcontextprotocol.io (non devinée, cf.
    // journal §D-1). Renvoyée à défaut de version demandée par le client.
    private const string DefaultProtocolVersion = "2025-11-25";
    private const int PipeConnectTimeoutMs = 2000;
    private const int DictateTimeoutMs = 120_000;
    private const int PipeOperationTimeoutMs = 180_000;   // garde-fou : tray muet

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly SemaphoreSlim StdoutGate = new(1, 1);

    // tools/call en cours, indexés par la clé d'id JSON-RPC (texte brut) → permet
    // à notifications/cancelled d'annuler la dictée correspondante.
    private static readonly ConcurrentDictionary<string, CancellationTokenSource> Inflight = new();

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
            LogErr("Ouverture de stdin/stdout impossible : " + Logger.SafeDetail(ex));
            return 1;
        }

        // detectEncodingFromByteOrderMarks: un client conforme n'envoie pas de BOM
        // (la spec impose de l'UTF-8 nu), mais on l'absorbe plutôt que de rejeter
        // le premier message.
        using var reader = new StreamReader(stdin, Utf8, detectEncodingFromByteOrderMarks: true);
        var pending = new List<Task>();

        while (true)
        {
            string? line;
            try
            {
                line = await reader.ReadLineAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                LogErr("Lecture de stdin échouée : " + Logger.SafeDetail(ex));
                break;
            }

            if (line is null) break;                       // EOF : le client a fermé stdin
            line = line.TrimStart((char)0xFEFF);           // BOM résiduel éventuel
            if (line.Trim().Length == 0) continue;

            // Dispatch sans attendre : la boucle de lecture ne doit jamais se bloquer
            // sur un tools/call (sinon un cancel arrivé après ne serait pas lu).
            Task t = DispatchAsync(stdout, line);
            pending.Add(t);
            pending.RemoveAll(x => x.IsCompleted);
        }

        // EOF : annuler les dictées encore en cours, laisser les réponses se vider.
        foreach (var cts in Inflight.Values)
        {
            try { cts.Cancel(); } catch { /* déjà annulé */ }
        }
        try { await Task.WhenAll(pending).WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false); }
        catch { /* best effort */ }

        LogErr("Pont MCP terminé (EOF sur stdin).");
        return 0;
    }

    private static async Task DispatchAsync(Stream stdout, string line)
    {
        // Extraction synchrone (avant tout await) de ce dont on a besoin, puis on
        // libère le JsonDocument : plus rien ne dépend de lui pendant l'async.
        string method = "";
        JsonElement? id = null;
        string? idKey = null;
        string? clientProtocolVersion = null;
        string? toolName = null;
        string? question = null;
        string? cancelKey = null;
        bool parseError = false;

        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            method = root.TryGetProperty("method", out var m) && m.ValueKind == JsonValueKind.String
                ? m.GetString()! : "";
            if (root.TryGetProperty("id", out var idEl) && idEl.ValueKind != JsonValueKind.Null)
            {
                id = idEl.Clone();
                idKey = idEl.GetRawText();
            }
            if (root.TryGetProperty("params", out var p) && p.ValueKind == JsonValueKind.Object)
            {
                if (method == "initialize" &&
                    p.TryGetProperty("protocolVersion", out var pv) && pv.ValueKind == JsonValueKind.String)
                    clientProtocolVersion = pv.GetString();

                if (method == "tools/call")
                {
                    if (p.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String)
                        toolName = n.GetString();
                    if (p.TryGetProperty("arguments", out var a) && a.ValueKind == JsonValueKind.Object &&
                        a.TryGetProperty("question", out var q) && q.ValueKind == JsonValueKind.String)
                        question = q.GetString();
                }

                if (method == "notifications/cancelled" &&
                    p.TryGetProperty("requestId", out var rid) && rid.ValueKind != JsonValueKind.Null)
                    cancelKey = rid.GetRawText();
            }
        }
        catch (JsonException)
        {
            parseError = true;
        }

        if (parseError)
        {
            await WriteMessageAsync(stdout, ErrorEnvelope(null, -32700, "Parse error")).ConfigureAwait(false);
            return;
        }

        switch (method)
        {
            case "initialize":
                await WriteMessageAsync(stdout, HandleInitialize(id, clientProtocolVersion)).ConfigureAwait(false);
                return;

            case "notifications/initialized":
                return;   // notification : aucune réponse

            case "notifications/cancelled":
                if (cancelKey is not null && Inflight.TryGetValue(cancelKey, out var toCancel))
                {
                    LogErr($"Annulation reçue pour la requête {cancelKey}.");
                    try { toCancel.Cancel(); } catch { /* déjà terminée */ }
                }
                return;

            case "ping":
                await WriteMessageAsync(stdout, ResultEnvelope(id, new JsonObject())).ConfigureAwait(false);
                return;

            case "tools/list":
                await WriteMessageAsync(stdout, HandleToolsList(id)).ConfigureAwait(false);
                return;

            case "tools/call":
            {
                var cts = new CancellationTokenSource();
                if (idKey is not null) Inflight[idKey] = cts;   // enregistré avant tout await
                try
                {
                    string resp = await HandleToolsCallAsync(id, toolName, question, cts.Token).ConfigureAwait(false);
                    await WriteMessageAsync(stdout, resp).ConfigureAwait(false);
                }
                finally
                {
                    if (idKey is not null) Inflight.TryRemove(idKey, out _);
                    cts.Dispose();
                }
                return;
            }

            default:
                if (id is null) return;   // notification inconnue : ignorée
                await WriteMessageAsync(stdout, ErrorEnvelope(id, -32601, $"Method not found: {method}")).ConfigureAwait(false);
                return;
        }
    }

    private static string HandleInitialize(JsonElement? id, string? clientProtocolVersion)
    {
        // Négociation : on renvoie la version demandée par le client si elle est
        // une chaîne non vide (compatibilité maximale), sinon la nôtre (§D-1).
        string negotiated = string.IsNullOrEmpty(clientProtocolVersion)
            ? DefaultProtocolVersion
            : clientProtocolVersion!;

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

    // tools/call réel : relais vers l'instance tray via le named pipe. Toujours un
    // résultat d'outil (jamais une erreur JSON-RPC), avec isError pour que l'agent
    // puisse se rabattre sur du texte au lieu de planter (§7 du plan).
    private static async Task<string> HandleToolsCallAsync(
        JsonElement? id, string? toolName, string? question, CancellationToken ct)
    {
        if (!string.Equals(toolName, "ask_user", StringComparison.Ordinal))
            return ResultEnvelope(id, ToolTextResult($"Outil inconnu : « {toolName} ».", isError: true));
        if (string.IsNullOrWhiteSpace(question))
            return ResultEnvelope(id, ToolTextResult("Aucune question fournie à ask_user.", isError: true));

        using var opCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        opCts.CancelAfter(PipeOperationTimeoutMs);
        var opCt = opCts.Token;

        try
        {
            using var client = new NamedPipeClientStream(
                ".", McpPipeServer.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);

            try
            {
                await client.ConnectAsync(PipeConnectTimeoutMs, opCt).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                // TimeoutException / IOException : l'instance tray n'est pas lancée.
                return ResultEnvelope(id, ToolTextResult(
                    "VoxLocal n'est pas lancé. Pose ta question en texte à la place.", isError: true));
            }

            var reqObj = new JsonObject
            {
                ["op"] = "dictate",
                ["reason"] = question,
                ["timeoutMs"] = DictateTimeoutMs,
            };
            byte[] reqBytes = Utf8.GetBytes(reqObj.ToJsonString() + "\n");
            await client.WriteAsync(reqBytes, opCt).ConfigureAwait(false);
            await client.FlushAsync(opCt).ConfigureAwait(false);

            using var reader = new StreamReader(client, Utf8, detectEncodingFromByteOrderMarks: false);
            string? respLine = await reader.ReadLineAsync(opCt).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(respLine))
                return ResultEnvelope(id, ToolTextResult("VoxLocal : réponse vide.", isError: true));

            return MapPipeResponse(id, respLine!);
        }
        catch (OperationCanceledException)
        {
            if (ct.IsCancellationRequested)
                return ResultEnvelope(id, ToolTextResult("Question annulée par l'agent.", isError: true));
            return ResultEnvelope(id, ToolTextResult("VoxLocal ne répond pas (délai dépassé).", isError: true));
        }
        catch (Exception ex)
        {
            LogErr("tools/call : erreur de communication avec le pipe — " + Logger.SafeDetail(ex));
            return ResultEnvelope(id, ToolTextResult("VoxLocal : erreur de communication.", isError: true));
        }
    }

    private static string MapPipeResponse(JsonElement? id, string respLine)
    {
        try
        {
            using var doc = JsonDocument.Parse(respLine);
            var r = doc.RootElement;
            bool ok = r.TryGetProperty("ok", out var okEl) && okEl.ValueKind == JsonValueKind.True;

            if (ok)
            {
                string text = r.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String
                    ? t.GetString()! : "";
                return string.IsNullOrWhiteSpace(text)
                    ? ResultEnvelope(id, ToolTextResult("(réponse vide — rien n'a été dit)", isError: true))
                    : ResultEnvelope(id, ToolTextResult(text, isError: false));
            }

            string reason = r.TryGetProperty("reason", out var rs) && rs.ValueKind == JsonValueKind.String
                ? rs.GetString()! : "failed";
            string message = reason switch
            {
                "busy" => "L'utilisateur est déjà en train de dicter. Réessaie dans un instant.",
                "cancelled" => "L'utilisateur a annulé (Échap) — aucune réponse.",
                "timeout" => "Pas de réponse (délai de dictée dépassé).",
                "bad_request" => "Requête interne invalide.",
                _ => "VoxLocal : " + (r.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.String
                        ? e.GetString() : "échec inconnu"),
            };
            return ResultEnvelope(id, ToolTextResult(message, isError: true));
        }
        catch (JsonException)
        {
            return ResultEnvelope(id, ToolTextResult("VoxLocal : réponse illisible.", isError: true));
        }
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
