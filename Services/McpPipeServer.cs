// Services/McpPipeServer.cs — pont local entre le process MCP (VoxLocal.exe
// --mcp-stdio, un simple relais) et l'instance « tray » qui détient le micro et
// le moteur Parakeet (lot 14, §5 du plan). Le process MCP ne charge JAMAIS de
// moteur : il se contente d'ouvrir ce pipe et de transmettre la demande.
//
// Protocole PRIVÉ (pas du JSON-RPC, c'est interne) : une ligne JSON par message,
// UTF-8, \n terminateur.
//   → {"op":"dictate","reason":"<question>","timeoutMs":120000}
//   ← {"ok":true,"text":"<transcript>"}
//   ← {"ok":false,"reason":"busy"|"cancelled"|"timeout"|"failed"|"bad_request","error":"…"}
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using VoxLocal.Core;

namespace VoxLocal.Services;

/// <summary>
/// Serveur named pipe résident dans l'instance tray. Plusieurs instances de
/// serveur (plusieurs agents Claude Code ouverts en même temps). ACL restreinte
/// à l'utilisateur courant (piège n°6 : sinon tout process local peut allumer
/// le micro).
/// </summary>
public sealed class McpPipeServer : IDisposable
{
    // Nom par utilisateur : évite les collisions en session multi-utilisateur.
    public static string PipeName => $"voxlocal-mcp-{Environment.UserName}";
    private const int MaxServerInstances = 4;
    private const int DefaultTimeoutMs = 120_000;

    private readonly DictationBroker _broker;
    private readonly Logger _log;
    private readonly CancellationTokenSource _cts = new();
    private readonly List<Task> _loops = new();

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public McpPipeServer(DictationBroker broker, Logger log)
    {
        _broker = broker;
        _log = log;
    }

    public void Start()
    {
        for (int i = 0; i < MaxServerInstances; i++)
            _loops.Add(Task.Run(() => AcceptLoopAsync(_cts.Token)));
        _log.Info($"Serveur MCP démarré — pipe « {PipeName} », {MaxServerInstances} instances.");
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            NamedPipeServerStream? server = null;
            try
            {
                server = CreateSecuredServerStream();
                await server.WaitForConnectionAsync(ct).ConfigureAwait(false);
                await HandleConnectionAsync(server, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _log.Error("Serveur MCP : erreur dans la boucle d'acceptation", ex);
                // Éviter une boucle d'erreurs serrée si la création du pipe échoue.
                try { await Task.Delay(500, ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
            }
            finally
            {
                try { server?.Dispose(); } catch { /* déjà fermé */ }
            }
        }
    }

    private NamedPipeServerStream CreateSecuredServerStream()
    {
        // Piège n°6 : ACL restreinte à l'utilisateur courant. Sans ça, un pipe
        // ouvert = n'importe quel process local peut déclencher le micro.
        var security = new PipeSecurity();
        var self = WindowsIdentity.GetCurrent().User!;
        security.AddAccessRule(new PipeAccessRule(
            self,
            PipeAccessRights.ReadWrite | PipeAccessRights.CreateNewInstance,
            AccessControlType.Allow));

        return NamedPipeServerStreamAcl.Create(
            PipeName,
            PipeDirection.InOut,
            MaxServerInstances,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous,
            inBufferSize: 0,
            outBufferSize: 0,
            security);
    }

    private async Task HandleConnectionAsync(NamedPipeServerStream server, CancellationToken ct)
    {
        // Une requête / une réponse par connexion (le pont MCP ouvre une nouvelle
        // connexion par tools/call).
        var utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        using var reader = new StreamReader(server, utf8, detectEncodingFromByteOrderMarks: false,
            bufferSize: 1024, leaveOpen: true);
        using var writer = new StreamWriter(server, utf8, bufferSize: 1024, leaveOpen: true)
        {
            AutoFlush = false,
            NewLine = "\n",
        };

        string? line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(line)) return;

        string response;
        try
        {
            response = await ProcessRequestAsync(line, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.Error("Serveur MCP : traitement de la requête échoué", ex);
            response = Serialize(new PipeResponse { Ok = false, Reason = "failed", Error = "erreur interne" });
        }

        await writer.WriteLineAsync(response.AsMemory(), ct).ConfigureAwait(false);
        await writer.FlushAsync(ct).ConfigureAwait(false);
        try { server.WaitForPipeDrain(); } catch { /* client déjà parti */ }
    }

    private async Task<string> ProcessRequestAsync(string line, CancellationToken ct)
    {
        PipeRequest? req;
        try { req = JsonSerializer.Deserialize<PipeRequest>(line, JsonOpts); }
        catch (JsonException) { req = null; }

        if (req is null || !string.Equals(req.Op, "dictate", StringComparison.Ordinal))
            return Serialize(new PipeResponse { Ok = false, Reason = "bad_request" });

        var timeout = TimeSpan.FromMilliseconds(req.TimeoutMs > 0 ? req.TimeoutMs : DefaultTimeoutMs);
        var outcome = await _broker.DictateAsync(req.Reason ?? "", timeout, ct).ConfigureAwait(false);

        return outcome.Kind switch
        {
            DictationOutcomeKind.Ok        => Serialize(new PipeResponse { Ok = true, Text = outcome.Text ?? "" }),
            DictationOutcomeKind.Busy      => Serialize(new PipeResponse { Ok = false, Reason = "busy" }),
            DictationOutcomeKind.Cancelled => Serialize(new PipeResponse { Ok = false, Reason = "cancelled" }),
            DictationOutcomeKind.TimedOut  => Serialize(new PipeResponse { Ok = false, Reason = "timeout" }),
            _                              => Serialize(new PipeResponse { Ok = false, Reason = "failed", Error = outcome.Error }),
        };
    }

    private static string Serialize(PipeResponse r) => JsonSerializer.Serialize(r, JsonOpts);

    public void Dispose()
    {
        try { _cts.Cancel(); } catch { /* déjà annulé */ }
        try { Task.WaitAll(_loops.ToArray(), TimeSpan.FromSeconds(2)); } catch { /* best effort */ }
        _cts.Dispose();
    }

    private sealed class PipeRequest
    {
        [JsonPropertyName("op")] public string? Op { get; set; }
        [JsonPropertyName("reason")] public string? Reason { get; set; }
        [JsonPropertyName("timeoutMs")] public int TimeoutMs { get; set; }
    }

    private sealed class PipeResponse
    {
        [JsonPropertyName("ok")] public bool Ok { get; set; }
        [JsonPropertyName("text")] public string? Text { get; set; }
        [JsonPropertyName("reason")] public string? Reason { get; set; }
        [JsonPropertyName("error")] public string? Error { get; set; }
    }
}
