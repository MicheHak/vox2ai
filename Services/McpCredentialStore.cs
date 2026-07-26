// Services/McpCredentialStore.cs — jetons des serveurs MCP, chiffrés (§10.5, lot 19).
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace VoxLocal.Services;

/// <summary>
/// %APPDATA%\VoxLocal\mcp-credentials.dat — un JSON { "serveur": "jeton" } chiffré
/// d'un bloc par DPAPI, portée <see cref="DataProtectionScope.CurrentUser"/>.
///
/// JUMEAU ASSUMÉ de <see cref="CredentialStore"/> (§10.5), pas une refonte. credentials.dat
/// est un blob base64 nu, sans enveloppe ni version : le rendre multi-entrées imposerait
/// de migrer un fichier chiffré DÉJÀ EN PRODUCTION, dont l'échec coûte la clé API
/// facturée de l'utilisateur. Trente lignes dupliquées valent mieux que cette migration.
///
/// Entropie DISTINCTE : deux secrets de nature différente ne partagent pas leur liaison.
/// Les deux fichiers sont indépendants — effacer l'un ne touche pas l'autre.
/// </summary>
public sealed class McpCredentialStore
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("VoxLocal.McpTokens.v1");

    private readonly Logger _log;
    private readonly string _path;
    private readonly object _gate = new();

    /// <param name="directory">Null = %APPDATA%\VoxLocal (production). Paramétrable
    /// UNIQUEMENT pour les tests, comme <see cref="CredentialStore"/>.</param>
    public McpCredentialStore(Logger log, string? directory = null)
    {
        _log = log;
        var dir = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VoxLocal");
        Directory.CreateDirectory(dir);
        _path = Path.Combine(dir, "mcp-credentials.dat");
    }

    /// <summary>
    /// §10.5 : rend le jeton du serveur, ou null. DÉCHIFFRE RÉELLEMENT — contrairement à
    /// <see cref="CredentialStore.HasKey"/>, qui teste l'existence du fichier et ment donc
    /// quand il est illisible (autre compte Windows, sauvegarde restaurée). Une action ne
    /// peut pas se contenter de « le fichier est là ».
    /// </summary>
    public string? TryLoad(string serverName)
    {
        if (string.IsNullOrWhiteSpace(serverName)) return null;
        lock (_gate)
        {
            var all = LoadAllLocked(out _);
            return all is not null && all.TryGetValue(serverName, out var token) &&
                   !string.IsNullOrWhiteSpace(token)
                ? token
                : null;
        }
    }

    /// <summary>Noms de serveurs pour lesquels un jeton est enregistré ET lisible.</summary>
    public IReadOnlySet<string> KnownServers()
    {
        lock (_gate)
        {
            var all = LoadAllLocked(out _);
            return all is null
                ? new HashSet<string>(StringComparer.Ordinal)
                : new HashSet<string>(
                    all.Where(p => !string.IsNullOrWhiteSpace(p.Value)).Select(p => p.Key),
                    StringComparer.Ordinal);
        }
    }

    /// <summary>Enregistre (ou remplace) le jeton d'un serveur. Un jeton vide le retire.</summary>
    public bool Save(string serverName, string? token)
    {
        if (string.IsNullOrWhiteSpace(serverName)) return false;
        lock (_gate)
        {
            var all = LoadAllLocked(out bool corrupt);

            // Fichier présent mais indéchiffrable (autre compte Windows, sauvegarde
            // restaurée, antivirus qui verrouille) : écrire par-dessus détruirait
            // SILENCIEUSEMENT les jetons des autres serveurs. On le met de côté d'abord
            // — même doctrine que settings.json corrompu (§10.1) : le blob reste
            // récupérable si l'utilisateur revient sous le bon profil.
            if (corrupt) BackupCorruptLocked();

            all ??= new Dictionary<string, string>(StringComparer.Ordinal);
            if (string.IsNullOrWhiteSpace(token))
                all.Remove(serverName);
            else
                all[serverName] = token.Trim();

            bool ok = SaveAllLocked(all);
            if (ok)
            {
                // §13 : le NOM du serveur (déclaré par l'utilisateur, pas son URL) et
                // l'opération. Jamais le jeton, jamais sa longueur.
                _log.Info(string.IsNullOrWhiteSpace(token)
                    ? $"Jeton MCP retiré (serveur {serverName})."
                    : $"Jeton MCP enregistré (serveur {serverName}, chiffré, portée utilisateur).");
            }
            return ok;
        }
    }

    /// <summary>Retire le jeton d'un serveur (suppression du serveur dans les réglages).</summary>
    public void Remove(string serverName) => Save(serverName, null);

    /// <summary>Efface TOUS les jetons — bouton d'effacement global des réglages.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            try
            {
                if (File.Exists(_path))
                {
                    File.Delete(_path);
                    _log.Info("Tous les jetons MCP ont été effacés.");
                }
            }
            catch (Exception ex)
            {
                _log.Error("Échec de suppression de mcp-credentials.dat", ex);
            }
        }
    }

    /// <param name="corrupt">Vrai si le fichier EXISTE mais n'a pas pu être lu. À ne pas
    /// confondre avec « absent » : les deux donnent zéro jeton en lecture, mais seul le
    /// premier interdit d'écrire par-dessus sans précaution (voir <see cref="Save"/>).</param>
    private Dictionary<string, string>? LoadAllLocked(out bool corrupt)
    {
        corrupt = false;
        if (!File.Exists(_path)) return null;
        try
        {
            var blob = Convert.FromBase64String(File.ReadAllText(_path).Trim());
            var clear = ProtectedData.Unprotect(blob, Entropy, DataProtectionScope.CurrentUser);
            var json = Encoding.UTF8.GetString(clear);
            Array.Clear(clear);
            return JsonSerializer.Deserialize<Dictionary<string, string>>(json);
        }
        catch (Exception ex)
        {
            // Profil Windows différent, fichier copié d'ailleurs, corruption : traité
            // comme « aucun jeton ». Aucun détail exploitable dans le journal (§13).
            corrupt = true;
            _log.Warn($"mcp-credentials.dat illisible ({ex.GetType().Name}) — jetons MCP considérés absents.");
            return null;
        }
    }

    /// <summary>Met de côté un fichier illisible avant de le remplacer (§10.1).</summary>
    private void BackupCorruptLocked()
    {
        try
        {
            var bak = _path + ".bak";
            if (File.Exists(bak)) File.Delete(bak);
            File.Move(_path, bak);
            _log.Warn("mcp-credentials.dat illisible — conservé en .bak avant réécriture.");
        }
        catch (Exception ex)
        {
            _log.Error("Échec de mise de côté de mcp-credentials.dat", ex);
        }
    }

    private bool SaveAllLocked(Dictionary<string, string> all)
    {
        try
        {
            if (all.Count == 0)
            {
                if (File.Exists(_path)) File.Delete(_path);
                return true;
            }

            var clear = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(all));
            var blob = ProtectedData.Protect(clear, Entropy, DataProtectionScope.CurrentUser);
            Array.Clear(clear);

            // Écriture atomique, même schéma que §10.1 : File.Replace échoue si la
            // destination n'existe pas → File.Move à la première écriture.
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, Convert.ToBase64String(blob));
            if (File.Exists(_path))
                File.Replace(tmp, _path, destinationBackupFileName: null);
            else
                File.Move(tmp, _path);
            return true;
        }
        catch (Exception ex)
        {
            _log.Error("Échec d'écriture de mcp-credentials.dat", ex);
            return false;
        }
    }

    /// <summary>Masque d'affichage, identique au §10.4 : assez pour reconnaître le jeton,
    /// jamais assez pour le reconstituer.</summary>
    public static string Mask(string token) => CredentialStore.Mask(token);
}
