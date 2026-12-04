// Tests/McpPipeLineTests.cs — les bornes de VOLUME du tube MCP (§2.5, Annexe D 160),
// tâche [E2] du plan 25 (§3.4, point 1).
//
// Pourquoi ces tests existent : `ReadLineRawAsync` lisait octet par octet dans une liste
// sans plafond, et le jeton qu'elle reçoit ne tombe qu'à l'ARRÊT du serveur. Un processus
// local du même utilisateur pouvait ouvrir les quatre instances de serveur, n'envoyer
// jamais de `\n`, faire croître quatre tampons indéfiniment et priver les vrais ponts de
// toute acceptation. Deux bornes gelées par la spec : 64 Ko par ligne, 10 s d'inactivité
// de lecture ; le dépassement de l'une ou l'autre vaut fin de flux (retour null, connexion
// fermée SANS réponse). Aucun tube réel n'est ouvert ici : la lecture est exercée sur des
// `MemoryStream` (et, pour l'inactivité, sur un flux qui ne rend jamais un octet).
using System.IO;
using System.Text;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class McpPipeLineTests
{
    private static MemoryStream Stream(string content) => new(Encoding.UTF8.GetBytes(content));

    private static Task<string?> ReadTool(Stream feed) =>
        McpPipeServer.ReadLineRawAsync(feed, McpPipeServer.ReadIdleTimeout, CancellationToken.None);

    /// <summary>Le cas nominal : une requête `dictate` (~100 octets), terminateur CRLF, et
    /// des octets APRÈS le `\n` — le protocole est d'une ligne par connexion, la suite du
    /// flux ne sert plus qu'à détecter la déconnexion. Le `\r` ne doit jamais entrer dans
    /// la ligne (sinon le JSON se déserialise encore, mais la ligne n'est plus la ligne).</summary>
    [Fact]
    public async Task Une_ligne_nominale_est_lue_intacte_et_le_retour_chariot_filtre()
    {
        const string request = "{\"op\":\"dictate\",\"reason\":\"question\",\"timeoutMs\":120000}";

        string? line = await ReadTool(Stream(request + "\r\n" + "octets ignorés"));

        Assert.Equal(request, line);
    }

    /// <summary>La lecture se fait désormais par blocs de 4 Ko : une ligne plus longue
    /// qu'un bloc doit être recollée sans perte ni doublon d'octet.</summary>
    [Fact]
    public async Task Une_ligne_plus_longue_qu_un_bloc_est_recollee_sans_perte()
    {
        string longLine = new('a', 10_000);

        string? line = await ReadTool(Stream(longLine + "\n"));

        Assert.Equal(longLine, line);
    }

    /// <summary>La borne est un PLAFOND, pas une interdiction : exactement 64 Ko suivis du
    /// terminateur restent une ligne valide. Garde-fou contre un décalage d'un octet qui
    /// couperait une ligne légitime.</summary>
    [Fact]
    public async Task Exactement_64_Ko_suivis_du_terminateur_restent_une_ligne_valide()
    {
        string stack = new('a', McpPipeServer.MaxLineBytes);

        string? line = await ReadTool(Stream(stack + "\n"));

        Assert.Equal(McpPipeServer.MaxLineBytes, line?.Length);
    }

    /// <summary>Le déni de service du §3.4 : un client qui n'envoie jamais de `\n`. Sans le
    /// plafond, la lecture accumulait tout et rendait la ligne entière en fin de flux —
    /// ce test tombait rouge sur l'`Assert.Null`.</summary>
    [Fact]
    public async Task Au_dela_de_64_Ko_sans_terminateur_la_lecture_rend_null()
    {
        string tooLong = new('a', McpPipeServer.MaxLineBytes + 1);

        string? line = await ReadTool(Stream(tooLong));

        Assert.Null(line);
    }

    /// <summary>L'autre moitié du déni de service : la connexion ouverte et MUETTE. Sans le
    /// délai d'inactivité, la lecture n'aurait jamais rendu la main (le jeton qu'elle reçoit
    /// ne tombe qu'à l'arrêt du serveur) — d'où l'attente bornée avant l'assertion, pour
    /// échouer plutôt que suspendre la suite.</summary>
    [Fact]
    public async Task Un_flux_muet_rend_null_au_bout_du_delai_d_inactivite()
    {
        using var mute = new MuteStream();

        var read = McpPipeServer.ReadLineRawAsync(
            mute, TimeSpan.FromMilliseconds(200), CancellationToken.None);

        Assert.Same(read, await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(5))));
        Assert.Null(await read);
    }

    /// <summary>Un dépassement de borne vaut fin de flux (null), mais l'ARRÊT DU SERVEUR
    /// reste une annulation qui remonte : la boucle d'acceptation s'appuie dessus pour
    /// sortir (`catch (OperationCanceledException) { break; }`).</summary>
    [Fact]
    public async Task L_arret_du_serveur_remonte_en_annulation_et_ne_rend_pas_null()
    {
        using var stopped = new CancellationTokenSource();
        stopped.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            McpPipeServer.ReadLineRawAsync(Stream("peu importe\n"), McpPipeServer.ReadIdleTimeout, stopped.Token));
    }

    /// <summary>Un flux ouvert qui ne rend JAMAIS un octet : le client hostile du §3.4.</summary>
    private sealed class MuteStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => 0;
        public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
            return 0;   // jamais atteint : Task.Delay lève à l'annulation
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
