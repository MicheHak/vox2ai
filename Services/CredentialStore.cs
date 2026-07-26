// Services/CredentialStore.cs — clé API Claude chiffrée sur disque (§10.4, lot 17).
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace VoxLocal.Services;

/// <summary>
/// %APPDATA%\VoxLocal\credentials.dat — clé API Anthropic chiffrée par DPAPI,
/// portée <see cref="DataProtectionScope.CurrentUser"/>.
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
/// (§13). Les seules traces admises ici : « présente / absente / illisible ».
/// </summary>
public sealed class CredentialStore
{
    /// <summary>Entropie supplémentaire : lie le blob à VoxLocal. Sans elle, tout
    /// programme tournant sous le même compte peut déchiffrer le fichier avec un
    /// simple Unprotect. Ce n'est pas un secret (elle est dans le binaire) — c'est
    /// une barrière contre le déchiffrement accidentel, pas contre un attaquant qui
    /// a déjà le compte.</summary>
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("VoxLocal.ClaudeApiKey.v1");

    private readonly Logger _log;
    private readonly string _path;
    private readonly object _gate = new();

    /// <param name="directory">Dossier de stockage. Null = %APPDATA%\VoxLocal (production).
    /// Paramétrable UNIQUEMENT pour les tests : sans ça, une suite de tests écraserait la
    /// vraie clé API de l'utilisateur qui lance la compilation.</param>
    public CredentialStore(Logger log, string? directory = null)
    {
        _log = log;
        var dir = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VoxLocal");
        Directory.CreateDirectory(dir);
        _path = Path.Combine(dir, "credentials.dat");
    }

    /// <summary>Test bon marché pour l'UI et pour décider d'afficher le bouton IA :
    /// ne déchiffre pas, regarde seulement si le fichier existe.</summary>
    public bool HasKey => File.Exists(_path);

    /// <summary>Rend la clé en clair, ou null si absente/illisible. Ne journalise
    /// jamais son contenu, jamais sa longueur exacte.</summary>
    public string? Load()
    {
        lock (_gate)
        {
            if (!File.Exists(_path)) return null;
            try
            {
                var blob = Convert.FromBase64String(File.ReadAllText(_path).Trim());
                var clear = ProtectedData.Unprotect(blob, Entropy, DataProtectionScope.CurrentUser);
                var key = Encoding.UTF8.GetString(clear).Trim();
                Array.Clear(clear);
                return key.Length == 0 ? null : key;
            }
            catch (Exception ex)
            {
                // Profil Windows différent, fichier copié d'une autre machine, ou
                // corruption : traité comme « pas de clé ». Surtout PAS de détail
                // exploitable dans le journal.
                _log.Warn($"credentials.dat illisible ({ex.GetType().Name}) — clé API considérée absente.");
                return null;
            }
        }
    }

    /// <summary>Chiffre et écrit la clé. Une chaîne vide efface le fichier.</summary>
    public bool Save(string? apiKey)
    {
        lock (_gate)
        {
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                ClearLocked();
                return true;
            }

            try
            {
                var clear = Encoding.UTF8.GetBytes(apiKey.Trim());
                var blob = ProtectedData.Protect(clear, Entropy, DataProtectionScope.CurrentUser);
                Array.Clear(clear);

                // Écriture atomique, même schéma que SettingsService (§10.1) :
                // File.Replace échoue si la destination n'existe pas → File.Move
                // à la première écriture.
                var tmp = _path + ".tmp";
                File.WriteAllText(tmp, Convert.ToBase64String(blob));
                if (File.Exists(_path))
                    File.Replace(tmp, _path, destinationBackupFileName: null);
                else
                    File.Move(tmp, _path);

                _log.Info("Clé API Claude enregistrée (chiffrée, portée utilisateur).");
                return true;
            }
            catch (Exception ex)
            {
                _log.Error("Échec d'écriture de credentials.dat", ex);
                return false;
            }
        }
    }

    public void Clear()
    {
        lock (_gate) ClearLocked();
    }

    private void ClearLocked()
    {
        try
        {
            if (File.Exists(_path))
            {
                File.Delete(_path);
                _log.Info("Clé API Claude effacée.");
            }
        }
        catch (Exception ex)
        {
            _log.Error("Échec de suppression de credentials.dat", ex);
        }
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
