// Services/CredentialStore.cs — clés API chiffrées sur disque, une par prestataire
// (§10.4, §7.18.7 ; lot 17 pour la version d'origine, plan 27 pour le multi-prestataires).
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace VoxLocal.Services;

/// <summary>
/// %APPDATA%\VoxLocal\credentials.dat — clé API du prestataire historique (Anthropic),
/// chiffrée par DPAPI, portée <see cref="DataProtectionScope.CurrentUser"/> ; un fichier
/// SÉPARÉ par prestataire supplémentaire (§7.18.7).
///
/// Fichier SÉPARÉ de settings.json, délibérément (§10.4) : settings.json est en clair
/// et doit le rester (on demande régulièrement à l'utilisateur de le lire ou de
/// l'envoyer pour diagnostic). Une clé « sk-ant-… » est facturée sur son compte : elle
/// n'a rien à faire dans un fichier destiné à être partagé.
///
/// Portée CurrentUser : la clé ne se déchiffre QUE sous le compte Windows qui l'a
/// saisie, sur cette machine. Copier credentials.dat ailleurs ne donne rien — c'est
/// le comportement voulu, mais il faut le dire dans l'UI, sinon la première
/// restauration de sauvegarde passera pour une panne.
///
/// La clé ne doit JAMAIS être journalisée, ni apparaître dans un message d'erreur
/// (§13). Les seules traces admises ici : « présente / absente / illisible », et
/// l'identifiant du prestataire, qui n'est pas un secret.
/// </summary>
public sealed class CredentialStore
{
    /// <summary>§7.18.7 — le prestataire historique. Lui, et tout appel qui ne nomme
    /// AUCUN prestataire, gardent `credentials.dat` et son entropie d'origine : aucune
    /// migration, aucun renommage, un retour à une version antérieure doit retrouver sa
    /// clé exactement là où il l'a laissée. La constante est ALIASÉE sur celle du
    /// prestataire pour que les deux ne puissent pas diverger.</summary>
    public const string DefaultProviderId = AnthropicApiProvider.ProviderId;

    /// <summary>Entropie supplémentaire : lie le blob à VoxLocal. Sans elle, tout
    /// programme tournant sous le même compte peut déchiffrer le fichier avec un
    /// simple Unprotect. Ce n'est pas un secret (elle est dans le binaire) — c'est
    /// une barrière contre le déchiffrement accidentel, pas contre un attaquant qui
    /// a déjà le compte. Celle du prestataire historique est INCHANGÉE (§7.18.7) :
    /// la modifier rendrait illisibles toutes les clés déjà enregistrées.</summary>
    private static readonly byte[] AnthropicEntropy = Encoding.UTF8.GetBytes("VoxLocal.ClaudeApiKey.v1");

    private readonly Logger _log;
    private readonly string _dir;
    private readonly object _gate = new();

    /// <param name="directory">Dossier de stockage. Null = %APPDATA%\VoxLocal (production).
    /// Paramétrable UNIQUEMENT pour les tests : sans ça, une suite de tests écraserait la
    /// vraie clé API de l'utilisateur qui lance la compilation.</param>
    public CredentialStore(Logger log, string? directory = null)
    {
        _log = log;
        _dir = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VoxLocal");
        Directory.CreateDirectory(_dir);
    }

    /// <summary>Test bon marché pour l'UI et pour décider d'afficher le bouton IA :
    /// ne déchiffre pas, regarde seulement si le fichier existe.</summary>
    public bool HasKey() => HasKey(DefaultProviderId);

    /// <inheritdoc cref="HasKey()"/>
    public bool HasKey(string providerId) => File.Exists(PathFor(providerId));

    /// <summary>Rend la clé en clair, ou null si absente/illisible. Ne journalise
    /// jamais son contenu, jamais sa longueur exacte.</summary>
    public string? Load() => Load(DefaultProviderId);

    /// <inheritdoc cref="Load()"/>
    public string? Load(string providerId)
    {
        var path = PathFor(providerId);
        lock (_gate)
        {
            if (!File.Exists(path)) return null;
            try
            {
                var blob = Convert.FromBase64String(File.ReadAllText(path).Trim());
                var clear = ProtectedData.Unprotect(blob, EntropyFor(providerId), DataProtectionScope.CurrentUser);
                var key = Encoding.UTF8.GetString(clear).Trim();
                Array.Clear(clear);
                return key.Length == 0 ? null : key;
            }
            catch (Exception ex)
            {
                // Profil Windows différent, fichier copié d'une autre machine, ou
                // corruption : traité comme « pas de clé ». Surtout PAS de détail
                // exploitable dans le journal.
                _log.Warn($"{Path.GetFileName(path)} illisible ({ex.GetType().Name}) — clé API considérée absente.");
                return null;
            }
        }
    }

    /// <summary>Chiffre et écrit la clé. Une chaîne vide efface le fichier.</summary>
    public bool Save(string? apiKey) => Save(DefaultProviderId, apiKey);

    /// <inheritdoc cref="Save(string?)"/>
    public bool Save(string providerId, string? apiKey)
    {
        var path = PathFor(providerId);
        lock (_gate)
        {
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                ClearLocked(providerId, path);
                return true;
            }

            try
            {
                var clear = Encoding.UTF8.GetBytes(apiKey.Trim());
                var blob = ProtectedData.Protect(clear, EntropyFor(providerId), DataProtectionScope.CurrentUser);
                Array.Clear(clear);

                // Écriture atomique, même schéma que SettingsService (§10.1) :
                // File.Replace échoue si la destination n'existe pas → File.Move
                // à la première écriture.
                var tmp = path + ".tmp";
                File.WriteAllText(tmp, Convert.ToBase64String(blob));
                if (File.Exists(path))
                    File.Replace(tmp, path, destinationBackupFileName: null);
                else
                    File.Move(tmp, path);

                _log.Info($"Clé API enregistrée (prestataire {providerId}, chiffrée, portée utilisateur).");
                return true;
            }
            catch (Exception ex)
            {
                _log.Error($"Échec d'écriture de {Path.GetFileName(path)}", ex);
                return false;
            }
        }
    }

    public void Clear() => Clear(DefaultProviderId);

    /// <inheritdoc cref="Clear()"/>
    public void Clear(string providerId)
    {
        var path = PathFor(providerId);
        lock (_gate) ClearLocked(providerId, path);
    }

    private void ClearLocked(string providerId, string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
                _log.Info($"Clé API effacée (prestataire {providerId}).");
            }
        }
        catch (Exception ex)
        {
            _log.Error($"Échec de suppression de {Path.GetFileName(path)}", ex);
        }
    }

    /// <summary>§7.18.7 — le fichier du prestataire. Le prestataire historique garde
    /// `credentials.dat` ; les autres prennent `credentials-{id}.dat`.</summary>
    private string PathFor(string providerId) => Path.Combine(
        _dir,
        Verifie(providerId) == DefaultProviderId ? "credentials.dat" : $"credentials-{providerId}.dat");

    /// <summary>§7.18.7 — entropie par prestataire : deux prestataires ne peuvent pas
    /// se relire l'un l'autre, même si l'on renomme leurs fichiers.</summary>
    private static byte[] EntropyFor(string providerId) => providerId == DefaultProviderId
        ? AnthropicEntropy
        : Encoding.UTF8.GetBytes($"VoxLocal.{providerId}.ApiKey.v1");

    /// <summary>L'identifiant devient un NOM DE FICHIER : il est borné à
    /// `[a-z0-9-]{1,32}` (§7.18.7), ce qui interdit d'un coup les séparateurs de
    /// chemin, les caractères réservés de Windows et les identifiants à rallonge. Le
    /// message ne répète JAMAIS la valeur reçue : un appelant qui inverse ses arguments
    /// passerait une clé API ici, et elle finirait dans une trace d'exception (§13).</summary>
    private static string Verifie(string providerId)
    {
        ArgumentNullException.ThrowIfNull(providerId);
        if (!EstIdentifiantValide(providerId))
            throw new ArgumentException(
                "Identifiant de prestataire invalide (motif attendu : [a-z0-9-], 1 à 32 caractères).",
                nameof(providerId));
        return providerId;
    }

    private static bool EstIdentifiantValide(string providerId)
    {
        if (providerId.Length is 0 or > 32) return false;
        foreach (var c in providerId)
            if (c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '-'))
                return false;
        return true;
    }

    /// <summary>Masque pour l'affichage : « sk-ant-…7f2a ». Ne rend jamais assez de
    /// caractères pour reconstituer la clé, mais assez pour reconnaître laquelle.</summary>
    public static string Mask(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return "";
        key = key.Trim();
        return key.Length <= 12 ? new string('•', key.Length) : $"{key[..7]}…{key[^4..]}";
    }
}
