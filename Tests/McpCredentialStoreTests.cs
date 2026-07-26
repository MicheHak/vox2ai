// Tests du magasin de jetons MCP (lot 19, §10.5).
// Comme CredentialStoreTests : dossier temporaire à chaque test — écrire dans
// %APPDATA%\VoxLocal détruirait les vrais jetons de qui lance la suite.
using System.IO;
using VoxLocal.Services;
using Xunit;

namespace VoxLocal.Tests;

public class McpCredentialStoreTests : IDisposable
{
    private readonly string _dir;
    private readonly Logger _log = new();

    public McpCredentialStoreTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort */ }
    }

    private McpCredentialStore NewStore() => new(_log, _dir);
    private string FilePath => Path.Combine(_dir, "mcp-credentials.dat");

    [Fact]
    public void SansFichierAucunJeton()
    {
        var store = NewStore();
        Assert.Null(store.TryLoad("linear"));
        Assert.Empty(store.KnownServers());
    }

    /// <summary>Le point qui distingue ce magasin de CredentialStore : plusieurs
    /// entrées, indexées par nom de serveur (§10.5).</summary>
    [Fact]
    public void AllerRetourMultiServeurs()
    {
        var store = NewStore();
        Assert.True(store.Save("linear", "lin_api_EXEMPLE_0123456789"));
        Assert.True(store.Save("interne", "tok_EXEMPLE_abcdef"));

        // Relu par une AUTRE instance : c'est le disque qui est testé, pas un cache.
        var reread = NewStore();
        Assert.Equal("lin_api_EXEMPLE_0123456789", reread.TryLoad("linear"));
        Assert.Equal("tok_EXEMPLE_abcdef", reread.TryLoad("interne"));
        Assert.Equal(2, reread.KnownServers().Count);

        // Retirer l'un ne touche pas l'autre.
        reread.Remove("linear");
        Assert.Null(NewStore().TryLoad("linear"));
        Assert.Equal("tok_EXEMPLE_abcdef", NewStore().TryLoad("interne"));
    }

    [Fact]
    public void LeFichierSurDisqueNEstPasLisible()
    {
        NewStore().Save("linear", "lin_api_SECRET_à_ne_pas_retrouver");
        var raw = File.ReadAllText(FilePath);
        Assert.DoesNotContain("SECRET", raw);
        Assert.DoesNotContain("linear", raw);
    }

    /// <summary>
    /// §10.5 — le défaut trouvé en relecture : un fichier PRÉSENT mais illisible (autre
    /// compte Windows, sauvegarde restaurée) donnait zéro jeton en lecture, et
    /// l'enregistrement suivant écrivait par-dessus. Les jetons des autres serveurs
    /// disparaissaient sans un mot. Ils doivent être mis de côté en .bak.
    /// </summary>
    [Fact]
    public void UnFichierIllisibleEstConserveEnBakAvantReecriture()
    {
        File.WriteAllText(FilePath, "ceci n'est ni du base64 ni un blob DPAPI");

        var store = NewStore();
        Assert.Null(store.TryLoad("linear"));            // illisible ⇒ aucun jeton
        Assert.True(store.Save("linear", "tok_EXEMPLE")); // ré-écriture autorisée…

        Assert.True(File.Exists(FilePath + ".bak"));      // …mais l'ancien est conservé
        Assert.Equal("tok_EXEMPLE", NewStore().TryLoad("linear"));
    }

    [Fact]
    public void EffacerRetireToutEtLeFichier()
    {
        var store = NewStore();
        store.Save("a", "tok_a");
        store.Save("b", "tok_b");
        store.Clear();

        Assert.False(File.Exists(FilePath));
        Assert.Empty(NewStore().KnownServers());
    }

    /// <summary>Retirer le dernier jeton supprime le fichier plutôt que de laisser un
    /// blob chiffré vide — rien à déchiffrer, rien à expliquer.</summary>
    [Fact]
    public void RetirerLeDernierJetonSupprimeLeFichier()
    {
        var store = NewStore();
        store.Save("seul", "tok");
        store.Remove("seul");
        Assert.False(File.Exists(FilePath));
    }
}
