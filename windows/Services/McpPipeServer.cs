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

    // §2.5 (correction du plan 25 §3.4, Annexe D 160) : la ligne est bornée en VOLUME et en
    // INACTIVITÉ, pas seulement par la durée de vie du serveur. Une requête nominale pèse
    // ~100 octets — 64 Ko laissent un rapport de 600.
    internal const int MaxLineBytes = 64 * 1024;
    internal static readonly TimeSpan ReadIdleTimeout = TimeSpan.FromSeconds(10);
    private const int ReadBlockBytes = 4096;

    // §2.5 (révision audit Astra, AST-08 — contrat point 1) : le sens RETOUR est borné à son
    // tour. Même ordre de grandeur que l'inactivité de lecture : une réponse nominale pèse
    // quelques centaines d'octets, 10 s laissent tout le temps à un client qui lit vraiment.
    internal static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(10);

    private readonly DictationBroker _broker;
    private readonly Logger _log;
    private readonly CancellationTokenSource _cts = new();
    private readonly List<Task> _loops = new();

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>
    /// Une dictée demandée par un agent n'a pas pu démarrer (pas de micro, moteur absent…),
    /// avec sa cause, déjà dans la langue de l'interface. L'agent la reçoit dans sa réponse,
    /// l'humain devant l'écran ne la verrait nulle part : le badge ne dit que « Erreur »
    /// (§18.5, Annexe D 205). Levé sur un fil de travail : l'abonné marshale.
    /// </summary>
    public event Action<string>? DictationFailed;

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

    private static NamedPipeServerStream CreateSecuredServerStream()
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

    /// <summary>
    /// Issue de la phase de RÉPONSE d'une connexion (§2.5, révision AST-08). Elle est rendue
    /// pour que la borne d'émission soit vérifiable par un test : un journal ou un
    /// <c>Failed=false</c> ne prouvent pas qu'une écriture a eu lieu.
    /// </summary>
    internal enum SendOutcome
    {
        /// <summary>Rien à écrire : ligne vide, client déjà parti, ou dictée annulée.</summary>
        Nothing,
        /// <summary>Réponse écrite et vidée dans le tube dans le délai d'émission.</summary>
        Delivered,
        /// <summary>Client qui ne lit pas : borne d'émission atteinte, la boucle est libérée.</summary>
        TimedOut,
        /// <summary>Arrêt du serveur pendant l'émission.</summary>
        Aborted,
        /// <summary>Tube cassé (client parti en cours d'écriture).</summary>
        Broken,
    }

    private Task<SendOutcome> HandleConnectionAsync(Stream server, CancellationToken ct) =>
        HandleConnectionCoreAsync(server, ProcessRequestAsync, SendTimeout, _log, ct);

    /// <summary>
    /// Le cycle complet d'une connexion — lecture de la ligne, traitement, réponse bornée —,
    /// écrit sous une forme exerçable sans tube réel : le flux et le TRAITEMENT sont injectés
    /// (doctrine du dépôt : ce qui décide d'un effet est une fonction testée, jamais l'appel
    /// natif lui-même). La production passe toujours <see cref="ProcessRequestAsync"/> et
    /// <see cref="SendTimeout"/>.
    /// </summary>
    internal static async Task<SendOutcome> HandleConnectionCoreAsync(
        Stream server,
        Func<string, CancellationToken, Task<string>> process,
        TimeSpan sendTimeout,
        Logger log,
        CancellationToken ct)
    {
        // Une requête / une réponse par connexion (le pont MCP ouvre une nouvelle
        // connexion par tools/call). Lecture en octets bruts (pas de StreamReader)
        // pour pouvoir ensuite surveiller la déconnexion sur le même flux sans
        // conflit de buffer.
        string? line = await ReadLineRawAsync(server, ReadIdleTimeout, ct).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(line)) return SendOutcome.Nothing;

        // Annulation liée : soit l'arrêt du serveur (ct), soit la déconnexion du
        // client (l'agent a abandonné l'appel d'outil → couper le micro).
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var workTask = process(line!, linked.Token);
        var watchTask = WatchDisconnectAsync(server, linked.Token);

        var first = await Task.WhenAny(workTask, watchTask).ConfigureAwait(false);
        bool clientGone = first == watchTask;
        if (clientGone)
        {
            // Client parti avant la fin de la dictée → annuler (couper le micro).
            log.Info("Serveur MCP : client déconnecté pendant la dictée — annulation.");
            linked.Cancel();
        }

        string? response = null;
        try
        {
            // On attend toujours la fin effective (le micro est relâché ici),
            // même si le client est déjà parti.
            response = await workTask.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // dictée annulée (client parti ou serveur en arrêt) : rien à renvoyer
        }
        catch (Exception ex)
        {
            log.Error("Serveur MCP : traitement de la requête échoué", ex);
            response = Serialize(new PipeResponse { Ok = false, Reason = "failed", Error = "erreur interne" });
        }
        finally
        {
            linked.Cancel();                       // stoppe le watch s'il tourne encore
            // §2.5 contrat 4 : le guetteur LIT le tube, il doit avoir rendu la main avant la
            // suite. Cette attente est bornée elle aussi (contrat 1 : « l'écriture ET la fin de
            // connexion ») — un flux qui ignorerait l'annulation ne doit pas retenir la boucle,
            // la connexion est de toute façon refermée juste après.
            try { await watchTask.WaitAsync(sendTimeout, CancellationToken.None).ConfigureAwait(false); }
            catch { /* annulé, cassé, ou lecture qui ne rend pas la main : on referme */ }
        }

        if (clientGone || response is null) return SendOutcome.Nothing;   // client parti : ne pas écrire

        return await WriteResponseAsync(server, response, sendTimeout, log, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Écrit la réponse sous une borne d'émission (§2.5, révision AST-08 — contrats 1, 2 et 5).
    /// Le jeton est LIÉ à l'arrêt global et armé sur <paramref name="sendTimeout"/> : un client
    /// qui cesse de lire sans fermer ne peut plus immobiliser une boucle d'acceptation.
    /// <para>Aucun <c>WaitForPipeDrain()</c> : cette attente native et synchrone n'est pas
    /// annulable, et l'envelopper dans un <c>Task.Run(…).WaitAsync(délai)</c> ne libérerait que
    /// l'appelant — l'attente survivrait sur un worker, la fuite serait seulement déplacée.
    /// Ce qui est garanti devient « écrit et vidé dans le délai », non « lu par le client » :
    /// aucun effet de VoxLocal n'en dépend, la dictée a eu lieu et l'historique est déjà écrit
    /// quand la réponse part.</para>
    /// </summary>
    internal static async Task<SendOutcome> WriteResponseAsync(
        Stream stream, string response, TimeSpan sendTimeout, Logger log, CancellationToken ct)
    {
        byte[] bytes = Utf8NoBom.GetBytes(response + "\n");

        using var send = CancellationTokenSource.CreateLinkedTokenSource(ct);
        send.CancelAfter(sendTimeout);
        try
        {
            await stream.WriteAsync(bytes.AsMemory(), send.Token).ConfigureAwait(false);
            await stream.FlushAsync(send.Token).ConfigureAwait(false);
            return SendOutcome.Delivered;
        }
        catch (OperationCanceledException)
        {
            // §13 : des octets, jamais le texte transcrit.
            bool stop = ct.IsCancellationRequested;
            log.Warn($"Serveur MCP : réponse non délivrée ({(stop ? "arrêt du serveur" : "client qui ne lit pas")}) — {bytes.Length} octets abandonnés.");
            return stop ? SendOutcome.Aborted : SendOutcome.TimedOut;
        }
        catch (Exception ex)
        {
            log.Warn("Serveur MCP : réponse non délivrée (client parti) —", ex);
            return SendOutcome.Broken;
        }
    }

    /// <summary>
    /// Lit une ligne UTF-8 (jusqu'à \n) en octets bruts, PAR BLOCS et sous deux bornes
    /// (§2.5, correction du plan 25 §3.4 — Annexe D 160) : <see cref="MaxLineBytes"/> octets
    /// au plus, et <paramref name="idleTimeout"/> sans le moindre octet reçu. Le dépassement
    /// de l'une ou l'autre vaut fin de flux : retour null, la connexion est refermée SANS
    /// réponse — un client qui n'a pas terminé sa ligne n'a rien demandé. null aussi sur
    /// déconnexion immédiate.
    /// Le protocole est d'UNE ligne par connexion : les octets lus au-delà du \n sont
    /// ignorés — la suite du flux ne sert plus qu'à détecter la déconnexion.
    /// <paramref name="idleTimeout"/> est un paramètre pour rendre la borne testable : la
    /// production passe toujours <see cref="ReadIdleTimeout"/>.
    /// </summary>
    internal static async Task<string?> ReadLineRawAsync(Stream stream, TimeSpan idleTimeout, CancellationToken ct)
    {
        var buffer = new List<byte>(256);
        var block = new byte[ReadBlockBytes];

        // Un seul jeton lié, RÉ-ARMÉ avant chaque lecture : c'est bien un délai d'INACTIVITÉ
        // (un client lent a le droit de l'être, pas d'être muet), jamais un délai global.
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(ct);

        while (true)
        {
            int n;
            idle.CancelAfter(idleTimeout);
            try
            {
                n = await stream.ReadAsync(block.AsMemory(0, block.Length), idle.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                ct.ThrowIfCancellationRequested();   // arrêt du serveur : remonte comme avant
                return null;                         // muet trop longtemps : traité comme une fin de flux
            }

            if (n == 0)   // fin de flux
                return buffer.Count == 0 ? null : Utf8NoBom.GetString(buffer.ToArray());

            for (int i = 0; i < n; i++)
            {
                byte b = block[i];
                if (b == (byte)'\n')
                    return Utf8NoBom.GetString(buffer.ToArray());
                if (b == (byte)'\r') continue;
                if (buffer.Count == MaxLineBytes)   // 64 Ko sans terminateur : ligne abandonnée
                    return null;
                buffer.Add(b);
            }
        }
    }

    /// <summary>
    /// Se termine quand le client ferme sa connexion (lecture qui renvoie 0 ou
    /// pipe cassé). Le client ne devrait plus rien envoyer après sa requête : cette
    /// lecture ne sert qu'à détecter la déconnexion. Annulable (ct) pour être
    /// stoppée quand la dictée se termine normalement.
    /// </summary>
    private static async Task WatchDisconnectAsync(Stream server, CancellationToken ct)
    {
        var one = new byte[1];
        try
        {
            await server.ReadAsync(one.AsMemory(0, 1), ct).ConfigureAwait(false);
            // 0 octet = déconnexion ; tout octet inattendu → on considère aussi la
            // connexion comme terminée. Dans les deux cas, on rend la main.
        }
        catch (OperationCanceledException)
        {
            throw;   // la dictée a fini la première : arrêt normal du watch
        }
        catch
        {
            // pipe cassé = déconnexion : on rend la main sans erreur
        }
    }

    internal async Task<string> ProcessRequestAsync(string line, CancellationToken ct)
    {
        PipeRequest? req;
        try { req = JsonSerializer.Deserialize<PipeRequest>(line, JsonOpts); }
        catch (JsonException) { req = null; }

        if (req is null || !string.Equals(req.Op, "dictate", StringComparison.Ordinal))
            return Serialize(new PipeResponse { Ok = false, Reason = "bad_request" });

        var timeout = TimeSpan.FromMilliseconds(req.TimeoutMs > 0 ? req.TimeoutMs : DefaultTimeoutMs);
        var outcome = await _broker.DictateAsync(req.Reason ?? "", timeout, ct).ConfigureAwait(false);

        if (outcome.Kind == DictationOutcomeKind.Failed && outcome.Error is not null)
            DictationFailed?.Invoke(outcome.Error);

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
