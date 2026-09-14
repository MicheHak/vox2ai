// Services/ModelDownloader.cs — téléchargeur du modèle (§3.4).
// Trois cas d'usage (§3.4) : premier lancement, modèle absent ou corrompu, action
// explicite « Retélécharger le modèle » (§9.5).
// SharpZipLib décompresse le bzip2 (§2.2) ; System.Formats.Tar (natif .NET 8)
// extrait le tar ; la validation finale passe par §3.5 — appliquée AU STAGING.
//
// Révision (audit Astra, 11/09/2026 — constat AST-09a, §3.4) : toute l'installation
// vit sous une ÉCHÉANCE LIÉE (30 min) doublée d'une borne d'INACTIVITÉ de lecture
// (60 s). `HttpClient.Timeout` ne couvrait que les en-têtes en mode
// `ResponseHeadersRead` : un serveur qui répondait puis se taisait bloquait l'écran de
// premier lancement sans fin. L'extraction est une boucle d'entrées consultant le
// jeton — `Task.Run(action, ct)` n'interrompt pas un délégué déjà démarré. Et l'issue
// est rendue comme une CAUSE (annulation, délai, disque plein, archive invalide…),
// plus comme une exception dont l'UI devinait le libellé.
//
// Révision (audit Astra, 11/09/2026 — constat AST-09b, §3.4) : l'installation est
// TRANSACTIONNELLE. Le VAD était écrit dans le dossier ACTIF dès la première seconde
// et l'archive extraite par-dessus les fichiers en service : toute panne laissait une
// installation mi-ancienne mi-neuve, que §3.5 — qui valide par motif, et regardait la
// RACINE — déclarait complète. Désormais : un staging unique par tentative, le VAD et
// Parakeet dans le même ensemble candidat, validation DANS ce staging, bornes de
// taille et de nombre d'entrées, bascule par pointeur atomique, ancien ensemble
// conservé jusqu'au CHARGEMENT réussi (§3.4 point 6) et refus d'une seconde
// installation concurrente. Les empreintes : le code les vérifie, la table de
// référence attend un humain (§3.4 point 4) — jamais un hash inventé.
using System.Formats.Tar;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using ICSharpCode.SharpZipLib.BZip2;
using VoxLocal.Core;
using VoxLocal.Resources;

namespace VoxLocal.Services;

/// <summary>Cause d'arrêt d'une installation de modèle (§3.4, constats AST-09a et
/// AST-09b). Les causes que l'utilisateur doit pouvoir distinguer — annulation
/// volontaire, délai dépassé, disque plein, archive invalide, taille hors bornes,
/// empreinte fausse, installation déjà en cours — ont chacune leur valeur.</summary>
public enum ModelInstallIssue
{
    /// <summary>Installé et validé (§3.5).</summary>
    None,

    /// <summary>L'utilisateur a annulé (bouton, croix, fermeture de la fenêtre).</summary>
    Canceled,

    /// <summary>Échéance totale ou inactivité de lecture dépassée.</summary>
    TimedOut,

    /// <summary>Le disque n'a plus la place d'écrire l'archive ou le modèle.</summary>
    DiskFull,

    /// <summary>Archive illisible, tronquée, ou entrée hors du staging.</summary>
    InvalidArchive,

    /// <summary>Réseau injoignable, réponse HTTP en erreur, lecture interrompue.</summary>
    Network,

    /// <summary>Tout est arrivé, mais §3.5 ne trouve pas un ensemble complet.</summary>
    Incomplete,

    /// <summary>Taille téléchargée, taille extraite ou nombre d'entrées hors bornes
    /// (§3.4 point 3) : ce qui arrive n'est pas le modèle attendu.</summary>
    TooLarge,

    /// <summary>Une empreinte de référence est renseignée et ne concorde pas
    /// (§3.4 point 4).</summary>
    IntegrityFailed,

    /// <summary>Une installation tient déjà le verrou des mêmes destinations
    /// (§3.4 point 7).</summary>
    AlreadyRunning,

    /// <summary>Aucune des causes ci-dessus (repli : jamais un message inventé).</summary>
    Unknown,
}

/// <summary>Issue d'une installation : la cause ET le libellé exact montré à l'écran.
/// §13 : le libellé est fixe et français — jamais une URL ni un chemin utilisateur ;
/// le détail va au journal.</summary>
public sealed record ModelInstallResult(ModelInstallIssue Issue, string Message)
{
    public bool Succeeded => Issue == ModelInstallIssue.None;
}

/// <summary>Bornes de l'installation (§3.4 point 3, AST-09b), calées sur le modèle
/// réel de §3.1 : archive d'environ 460 Mo, 650 Mo décompressés, quelques dizaines
/// d'entrées. Elles sont larges — leur rôle est d'arrêter ce qui n'est PAS le modèle,
/// pas d'ajuster au kilo-octet près.</summary>
public sealed record ModelInstallLimits(
    long MaxDownloadBytes,
    long MaxArchiveBytes,
    long MaxExtractedBytes,
    int MaxEntries)
{
    public static ModelInstallLimits Default { get; } = new(
        MaxDownloadBytes: 64L * 1024 * 1024,        // le VAD : 2 Mo attendus
        MaxArchiveBytes: 1_610_612_736L,            // 1,5 Gio pour une archive de ~460 Mo
        MaxExtractedBytes: 3_221_225_472L,          // 3 Gio pour ~650 Mo décompressés
        MaxEntries: 512);
}

/// <summary>Empreintes du modèle (§3.4 point 4, AST-09b). Le code calcule et compare ;
/// la table de référence est <b>vide</b> tant qu'un humain n'a pas relevé les
/// empreintes officielles sur la source de §3.3. Inventer un hash serait une panne
/// silencieuse (même interdit qu'au §7.18.6 pour les identifiants de modèle), et
/// présenter l'EXISTENCE des fichiers comme une preuve d'intégrité serait le mensonge
/// d'à côté — c'est exactement ce que la validation par motif laissait croire.</summary>
public static class ModelIntegrity
{
    /// <summary>Chemin relatif au staging → empreinte SHA-256 (hexadécimal). Vide :
    /// à remplir par un humain, jamais par un agent sans accès à la source.</summary>
    public static IReadOnlyDictionary<string, string> ReferenceHashes { get; }
        = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>SHA-256 d'un fichier, en hexadécimal majuscule.</summary>
    public static string Sha256(string path)
    {
        using var flux = File.OpenRead(path);
        using var sha = SHA256.Create();
        return Convert.ToHexString(sha.ComputeHash(flux));
    }

    /// <summary>Premier chemin relatif dont l'empreinte manque ou diffère ; null si
    /// tout concorde. Une table vide ne prouve RIEN et rend donc null : l'appelant
    /// doit le journaliser comme « intégrité non vérifiée ».</summary>
    public static string? FirstMismatch(string setDir, IReadOnlyDictionary<string, string> expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        foreach (var (relatif, empreinte) in expected)
        {
            string complet = Path.Combine(setDir, relatif);
            if (!File.Exists(complet))
                return relatif;
            if (!string.Equals(Sha256(complet), empreinte.Trim(), StringComparison.OrdinalIgnoreCase))
                return relatif;
        }

        return null;
    }
}

/// <summary>Disposition des ensembles de modèle sur le disque (§3.4 points 1, 5, 6 et
/// 7 ; §3.5). Un ensemble versionné vit dans <c>set-&lt;guid&gt;\</c>, une tentative
/// dans <c>staging-&lt;guid&gt;\</c>, et <c>current.txt</c> — un simple nom de dossier,
/// écrit par remplacement atomique — désigne l'actif. Renommer les fichiers d'un
/// répertoire l'un après l'autre n'est pas atomique ; un pointeur l'est.</summary>
public static class ModelSetLayout
{
    public const string PointerFile = "current.txt";
    public const string PreviousPointerFile = "previous.txt";
    public const string SetPrefix = "set-";
    public const string StagingPrefix = "staging-";
    public const string LockFile = "install.lock";

    /// <summary>Pointeur désignant la racine elle-même : l'installation héritée
    /// d'avant ce contrat, dont les fichiers sont posés à plat.</summary>
    public const string LegacyPointer = ".";

    private static readonly string[] PointerOrder = [PointerFile, PreviousPointerFile];

    /// <summary>§3.5 : un dossier de tentative ou d'ensemble n'est jamais élu comme
    /// modèle par le balayage par motif — sans quoi un téléchargement à moitié fini
    /// remplacerait un modèle qui marche.</summary>
    public static bool IsReservedName(string name)
        => name.StartsWith(SetPrefix, StringComparison.OrdinalIgnoreCase)
        || name.StartsWith(StagingPrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>§3.4 point 7 : verrou exclusif des destinations. null = une
    /// installation tourne déjà (ou le dossier est inaccessible).</summary>
    public static FileStream? TryLock(string root)
    {
        try
        {
            return new FileStream(Path.Combine(root, LockFile), FileMode.OpenOrCreate,
                FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Dossier de tentative, neuf à chaque essai (§3.4 point 1).</summary>
    public static string CreateStaging(string root)
    {
        string dir = Path.Combine(root, StagingPrefix + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    /// <summary>Reprise du disque, à appeler SOUS le verrou : un plantage n'a pas pu
    /// nettoyer derrière lui, le point de reprise est donc le DÉBUT de la tentative
    /// suivante — un seul mécanisme, pas deux (§3.4, dernier alinéa).</summary>
    public static void RemoveStagings(string root, Logger? log)
    {
        if (!Directory.Exists(root)) return;

        foreach (var dir in Directory.EnumerateDirectories(root, StagingPrefix + "*"))
        {
            try
            {
                Directory.Delete(dir, recursive: true);
                log?.Info("Tentative d'installation abandonnée nettoyée (§3.4).");
            }
            catch (IOException) { /* une autre main la tient : on la laisse */ }
            catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>Bascule (§3.4 point 5) : le staging devient un ensemble versionné, le
    /// pointeur précédent est mémorisé AVANT que le nouveau soit écrit — quel que soit
    /// l'instant du plantage, <see cref="ResolveActive"/> trouve un ensemble complet.
    /// L'ancien ensemble n'est PAS supprimé : il vit jusqu'au chargement réussi.</summary>
    public static string Activate(string root, string staging, Logger? log)
    {
        string nom = Path.GetFileName(staging);
        string suffixe = nom.StartsWith(StagingPrefix, StringComparison.OrdinalIgnoreCase)
            ? nom[StagingPrefix.Length..]
            : Guid.NewGuid().ToString("N");
        string cible = Path.Combine(root, SetPrefix + suffixe);

        if (Directory.Exists(cible))
            Directory.Delete(cible, recursive: true);
        Directory.Move(staging, cible);

        WritePointer(root, PreviousPointerFile, ReadPointer(root, PointerFile) ?? LegacyPointer);
        WritePointer(root, PointerFile, Path.GetFileName(cible));
        log?.Info("§3.4 : nouvel ensemble de modèle activé ; l'ancien est conservé jusqu'au chargement.");
        return cible;
    }

    /// <summary>Ensemble actif (§3.5) : <c>current.txt</c>, puis <c>previous.txt</c> si
    /// le premier ne valide pas — c'est la récupération d'un plantage autour de la
    /// bascule —, puis la racine (installation héritée).</summary>
    public static string ResolveActive(string root, Func<string, ModelValidation> validate)
    {
        ArgumentNullException.ThrowIfNull(validate);
        if (!Directory.Exists(root)) return root;

        foreach (var fichier in PointerOrder)
        {
            string? cible = PointerTarget(root, ReadPointer(root, fichier));
            if (cible is not null && validate(cible).IsValid)
                return cible;
        }

        return root;
    }

    /// <summary>§3.4 point 6 : appelée à la fin d'un chargement. Réussi, le nouvel
    /// ensemble est confirmé ; refusé, on revient au précédent — des fichiers valides
    /// par motif ne prouvent pas qu'<c>OfflineRecognizer</c> les acceptera.</summary>
    public static bool AfterLoad(string root, bool loaded, Func<string, ModelValidation> validate, Logger? log)
        => loaded ? ConfirmLoaded(root, log) : RollbackToPrevious(root, validate, log);

    /// <summary>Confirmation : <c>previous.txt</c> retiré, ensembles versionnés
    /// orphelins purgés. Une installation héritée (pointeur « . ») n'est jamais
    /// purgée : supprimer des fichiers qu'on n'a pas posés n'est pas le rôle d'une
    /// bascule.</summary>
    public static bool ConfirmLoaded(string root, Logger? log)
    {
        if (!Directory.Exists(root)) return false;

        bool change = false;
        string precedent = Path.Combine(root, PreviousPointerFile);
        if (File.Exists(precedent))
        {
            try
            {
                File.Delete(precedent);
                change = true;
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        string? courant = ReadPointer(root, PointerFile);
        foreach (var dir in Directory.EnumerateDirectories(root, SetPrefix + "*"))
        {
            if (courant is not null
                && string.Equals(Path.GetFileName(dir), courant, StringComparison.OrdinalIgnoreCase))
                continue;

            try
            {
                Directory.Delete(dir, recursive: true);
                change = true;
                log?.Info("§3.4 : ensemble de modèle orphelin purgé après chargement.");
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        return change;
    }

    /// <summary>Retour arrière : le pointeur précédent redevient l'actif, à la seule
    /// condition qu'il désigne un ensemble qui valide. Sinon on ne touche à rien — le
    /// message d'erreur doit parler de ce qu'on vient d'installer.</summary>
    public static bool RollbackToPrevious(string root, Func<string, ModelValidation> validate, Logger? log)
    {
        ArgumentNullException.ThrowIfNull(validate);
        if (!Directory.Exists(root)) return false;

        string? precedent = ReadPointer(root, PreviousPointerFile);
        string? cible = PointerTarget(root, precedent);
        if (precedent is null || cible is null || !validate(cible).IsValid)
            return false;

        try
        {
            WritePointer(root, PointerFile, precedent);
            File.Delete(Path.Combine(root, PreviousPointerFile));
        }
        catch (IOException ex)
        {
            log?.Warn("Retour à l'ensemble de modèle précédent impossible", ex);
            return false;
        }
        catch (UnauthorizedAccessException ex)
        {
            log?.Warn("Retour à l'ensemble de modèle précédent impossible", ex);
            return false;
        }

        log?.Info("§3.4 : retour à l'ensemble de modèle précédent (le nouveau ne s'est pas chargé).");
        return true;
    }

    /// <summary>Lecture d'un pointeur. Un pointeur nomme un dossier SIMPLE — ni
    /// séparateur, ni « .. » — ou la racine (« . ») ; tout le reste est ignoré.</summary>
    public static string? ReadPointer(string root, string file)
    {
        try
        {
            string chemin = Path.Combine(root, file);
            if (!File.Exists(chemin)) return null;

            string valeur = File.ReadAllText(chemin).Trim();
            if (valeur.Length == 0) return null;
            if (string.Equals(valeur, LegacyPointer, StringComparison.Ordinal)) return valeur;
            if (valeur.Contains('/') || valeur.Contains('\\')) return null;
            if (valeur.Contains("..", StringComparison.Ordinal)) return null;
            return valeur.StartsWith(SetPrefix, StringComparison.OrdinalIgnoreCase) ? valeur : null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Dossier désigné par un pointeur, ou null s'il ne désigne plus rien.</summary>
    public static string? PointerTarget(string root, string? name)
    {
        if (name is null) return null;
        if (string.Equals(name, LegacyPointer, StringComparison.Ordinal)) return root;

        string chemin = Path.Combine(root, name);
        return Directory.Exists(chemin) ? chemin : null;
    }

    /// <summary>Écriture atomique : fichier temporaire, puis remplacement.
    /// <c>File.Replace</c> échoue si la destination n'existe pas (§10.1) — d'où le
    /// <c>File.Move</c> de la première écriture.</summary>
    private static void WritePointer(string root, string file, string value)
    {
        string cible = Path.Combine(root, file);
        string temporaire = cible + ".new";
        File.WriteAllText(temporaire, value);
        if (File.Exists(cible))
            File.Replace(temporaire, cible, destinationBackupFileName: null);
        else
            File.Move(temporaire, cible);
    }
}

/// <summary>État d'un téléchargement partiel conservé entre deux tentatives (§3.4,
/// révision plan 31) : les octets déjà reçus, la date de dernière écriture du partiel
/// et le valideur mémorisé avec lui (<c>ETag</c>, à défaut <c>Last-Modified</c>).</summary>
public sealed record PartialDownload(long Bytes, DateTimeOffset Written, string? Validator);

/// <summary>Cache de reprise d'un téléchargement coupé (§3.4, révision plan 31).
/// Il vit dans <c>models\.partial\</c>, <b>hors des stagings</b> : les <c>staging-*</c>
/// sont balayés au début de chaque tentative (<see cref="ModelSetLayout.RemoveStagings"/>,
/// la reprise du disque après un plantage), et y loger le partiel obligerait à faire une
/// exception dans ce balayage — c'est-à-dire à fragiliser le seul mécanisme qui garantit
/// qu'aucune installation mi-ancienne mi-neuve ne survit (AST-09b). Le cache de reprise
/// est un sujet DISTINCT de l'atomicité de la bascule : dossier distinct, et
/// <c>RemoveStagings</c> n'est pas modifiée d'une ligne.</summary>
public static class ModelPartialCache
{
    /// <summary>Nom du dossier — le point de tête le tient hors du balayage par motif
    /// de §3.5 comme des énumérations <c>set-*</c> / <c>staging-*</c>.</summary>
    public const string DirName = ".partial";

    /// <summary>§3.4 point 3 de la révision : au-delà, un partiel n'est plus un actif.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(7);

    public static string Dir(string root) => Path.Combine(root, DirName);

    /// <summary>Le partiel lui-même : les octets déjà reçus de l'archive visée.</summary>
    public static string FilePath(string root, string archive)
        => Path.Combine(Dir(root), archive + ".part");

    /// <summary>Le valideur mémorisé à côté du partiel. Un fichier à part : il ne doit
    /// jamais se retrouver au milieu des octets de l'archive.</summary>
    public static string ValidatorPath(string root, string archive)
        => Path.Combine(Dir(root), archive + ".validator");

    /// <summary>Lit l'état du partiel, ou null s'il n'y en a pas. Ne lève pas : un
    /// cache illisible n'est pas un actif, c'est une absence.</summary>
    public static PartialDownload? Read(string root, string archive)
    {
        try
        {
            var fichier = new FileInfo(FilePath(root, archive));
            if (!fichier.Exists || fichier.Length <= 0) return null;

            string? valideur = null;
            string chemin = ValidatorPath(root, archive);
            if (File.Exists(chemin))
            {
                var lu = File.ReadAllText(chemin).Trim();
                if (lu.Length > 0) valideur = lu;
            }

            return new PartialDownload(fichier.Length,
                new DateTimeOffset(fichier.LastWriteTimeUtc, TimeSpan.Zero), valideur);
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    /// <summary>Mémorise le valideur rendu par le serveur, à côté du partiel.</summary>
    public static void SaveValidator(string root, string archive, string? validator)
    {
        try
        {
            Directory.CreateDirectory(Dir(root));
            string chemin = ValidatorPath(root, archive);
            if (string.IsNullOrEmpty(validator))
            {
                if (File.Exists(chemin)) File.Delete(chemin);
                return;
            }

            File.WriteAllText(chemin, validator);
        }
        catch (IOException) { /* le cache est un confort, jamais une condition */ }
        catch (UnauthorizedAccessException) { }
    }

    /// <summary>Jette le partiel et son valideur : la tentative suivante repart
    /// entière. « Un partiel n'est pas un actif : dans le doute, on le jette. »</summary>
    public static void Remove(string root, string archive, Logger? log)
    {
        bool efface = false;
        foreach (var chemin in new[] { FilePath(root, archive), ValidatorPath(root, archive) })
        {
            try
            {
                if (File.Exists(chemin)) { File.Delete(chemin); efface = true; }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        if (efface) log?.Info("§3.4 : partiel de téléchargement jeté ; la tentative repart de zéro.");
    }

    /// <summary>Fonction PURE — tente-t-on la reprise ? Un partiel vide ou vieux de
    /// plus de <see cref="MaxAge"/> ne se reprend pas (§3.4 point 3 de la révision).
    /// Le valideur, lui, ne se compare qu'à la RÉPONSE : cf. <see cref="KeepPartial"/>.</summary>
    public static bool ShouldResume(PartialDownload? partial, DateTimeOffset now)
        => partial is not null
        && partial.Bytes > 0
        && now - partial.Written <= MaxAge;

    /// <summary>Fonction PURE — au vu de la réponse du serveur, garde-t-on le partiel ?
    /// Non si le valideur mémorisé n'est plus celui que le serveur annonce (l'archive a
    /// changé sous nos pieds), non s'il atteint ou dépasse la taille annoncée (à taille
    /// égale, une reprise se solderait en 416 : le partiel n'est plus un partiel).
    /// Refuser ici, c'est repartir de zéro — jamais additionner deux archives.</summary>
    public static bool KeepPartial(long partialBytes, string? memorized, string? received, long announcedTotal)
    {
        if (partialBytes <= 0) return false;
        if (announcedTotal > 0 && partialBytes >= announcedTotal) return false;
        if (!string.IsNullOrEmpty(memorized)
            && !string.Equals(memorized, received ?? string.Empty, StringComparison.Ordinal))
            return false;

        return true;
    }

    /// <summary>
    /// Ce qu'une réponse de serveur dit du PARTIEL (§3.4, révision du 14/09/2026).
    /// </summary>
    public enum VerdictDeReprise
    {
        /// <summary>206 et partiel compatible : on ajoute à la suite.</summary>
        Poursuivre = 0,

        /// <summary>La réponse PROUVE que le partiel est inutilisable : on le jette et on
        /// redemande l'archive entière.</summary>
        PartielCondamne = 1,

        /// <summary>Le serveur est momentanément indisponible : le partiel est CONSERVÉ,
        /// la tentative échoue sur sa cause existante, la suivante reprendra ici.</summary>
        IndisponibilitePassagere = 2,
    }

    /// <summary>
    /// Fonction PURE — que faire du partiel au vu de la réponse (§3.4, révision du
    /// 14/09/2026, §17.10) ?
    ///
    /// <para>Le défaut fermé ici (A06) : « tout ce qui n'est pas 206 » était traité comme
    /// la preuve que le partiel était périmé. Une réponse <b>503</b> suffisait donc à le
    /// supprimer, puis à relancer l'archive entière — à 95 %, un quart d'heure perdu pour
    /// une indisponibilité de quelques secondes, c'est-à-dire l'inverse exact de ce que la
    /// reprise apporte.</para>
    ///
    /// <para>Trois seules preuves condamnent un partiel : <b>416</b> (le serveur dit que la
    /// plage est impossible), un <b>valideur</b> différent de celui mémorisé (l'archive a
    /// changé sous nos pieds), et une taille partielle qui atteint ou dépasse la taille
    /// annoncée. Tout le reste — 5xx, 429, 408, et les autres 4xx — est une
    /// indisponibilité : on garde. L'expiration à sept jours reste le filet.</para>
    /// </summary>
    /// <param name="codeHttp">Le code de statut de la réponse à la requête <c>Range</c>.</param>
    /// <param name="partialBytes">La taille du partiel déjà sur le disque.</param>
    /// <param name="memorized">Le valideur mémorisé à côté du partiel.</param>
    /// <param name="received">Celui que la réponse annonce.</param>
    /// <param name="announcedTotal">La taille totale annoncée, ou −1 si inconnue.</param>
    public static VerdictDeReprise Verdict(
        int codeHttp, long partialBytes, string? memorized, string? received, long announcedTotal)
    {
        // 416 : le serveur refuse la plage — le partiel ne sert plus à rien.
        if (codeHttp == 416) return VerdictDeReprise.PartielCondamne;

        if (codeHttp == 206)
        {
            return KeepPartial(partialBytes, memorized, received, announcedTotal)
                ? VerdictDeReprise.Poursuivre
                : VerdictDeReprise.PartielCondamne;
        }

        // 2xx autre que 206 : le serveur a ignoré la reprise (200 est traité en amont, il
        // écrase le partiel avec ce corps-là). Les autres sont trop inattendus pour qu'on
        // conclue quoi que ce soit du partiel — on le garde.
        if (codeHttp is >= 200 and < 300) return VerdictDeReprise.IndisponibilitePassagere;

        // Tout le reste : indisponibilité. Le partiel n'y est pour rien.
        return VerdictDeReprise.IndisponibilitePassagere;
    }
}

/// <summary>Une borne de §3.4 point 3 a été franchie. Distincte d'une archive
/// invalide : ici les octets sont peut-être lisibles, ils sont simplement trop
/// nombreux pour être le modèle attendu.</summary>
internal sealed class ModelBoundExceededException : Exception
{
    public ModelBoundExceededException() { }

    public ModelBoundExceededException(string message) : base(message) { }

    public ModelBoundExceededException(string message, Exception innerException)
        : base(message, innerException) { }
}

public sealed class ModelDownloader
{
    private const string BaseUrl = "https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models";
    internal const string ParakeetArchive = "sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8.tar.bz2";
    private const string SileroFile = "silero_vad.onnx";

    /// <summary>§3.4 (AST-09a) : échéance de bout en bout — en-têtes, corps, écritures
    /// disque ET extraction. 650 Mo sur une ligne lente tiennent largement dedans.</summary>
    public static readonly TimeSpan DefaultOverallTimeout = TimeSpan.FromMinutes(30);

    /// <summary>§3.4 (AST-09a) : au-delà, une lecture qui n'a rien rendu est tenue pour
    /// morte. C'est elle qui ferme le cas « en-têtes immédiats, corps jamais fini ».</summary>
    public static readonly TimeSpan DefaultReadIdleTimeout = TimeSpan.FromSeconds(60);

    private readonly Logger _log;
    private readonly HttpMessageHandler? _transport;
    private readonly string? _modelsDir;
    private readonly Func<string, ModelValidation> _validate;
    private readonly TimeSpan _overallTimeout;
    private readonly TimeSpan _readIdleTimeout;
    private readonly ModelInstallLimits _limits;
    private readonly IReadOnlyDictionary<string, string> _hashes;

    public ModelDownloader(Logger log)
        : this(log, null, null, null, DefaultOverallTimeout, DefaultReadIdleTimeout)
    {
    }

    /// <summary>Constructeur de test : transport, dossier de destination, validation,
    /// délais, bornes et empreintes injectés. Aucun octet ne quitte la machine dans la
    /// suite de tests.</summary>
    internal ModelDownloader(
        Logger log,
        HttpMessageHandler? transport,
        string? modelsDir,
        Func<string, ModelValidation>? validate,
        TimeSpan overallTimeout,
        TimeSpan readIdleTimeout,
        ModelInstallLimits? limits = null,
        IReadOnlyDictionary<string, string>? hashes = null)
    {
        _log = log;
        _transport = transport;
        _modelsDir = modelsDir;
        // AST-09b : la validation porte sur le dossier QU'ON LUI DONNE. Le
        // `SpeechEngine.Validate()` global — celui qui regarde la racine — pouvait
        // rendre `IsValid` grâce à l'ANCIENNE installation, candidat incomplet compris.
        _validate = validate ?? SpeechEngine.Validate;
        _overallTimeout = overallTimeout;
        _readIdleTimeout = readIdleTimeout;
        _limits = limits ?? ModelInstallLimits.Default;
        _hashes = hashes ?? ModelIntegrity.ReferenceHashes;
    }

    /// <summary>Libellé affiché pour une cause (fonction PURE, §3.4). Les libellés sont
    /// distincts : c'est ce qui permet à l'utilisateur de savoir quoi faire.</summary>
    public static string Describe(ModelInstallIssue issue) => issue switch
    {
        ModelInstallIssue.None => Loc.T("Modele_Cause_None"),
        ModelInstallIssue.Canceled => Loc.T("Modele_Cause_Canceled"),
        ModelInstallIssue.TimedOut => Loc.T("Modele_Cause_TimedOut"),
        ModelInstallIssue.DiskFull => Loc.T("Modele_Cause_DiskFull"),
        ModelInstallIssue.InvalidArchive => Loc.T("Modele_Cause_InvalidArchive"),
        ModelInstallIssue.Network => Loc.T("Modele_Cause_Network"),
        ModelInstallIssue.Incomplete => Loc.T("Modele_Cause_Incomplete"),
        ModelInstallIssue.TooLarge => Loc.T("Modele_Cause_TooLarge"),
        ModelInstallIssue.IntegrityFailed => Loc.T("Modele_Cause_IntegrityFailed"),
        ModelInstallIssue.AlreadyRunning => Loc.T("Modele_Cause_AlreadyRunning"),
        _ => Loc.T("Modele_Cause_Inattendu"),
    };

    /// <summary>Classement de l'échec (fonction PURE, §3.4, AST-09a). L'annulation
    /// volontaire se distingue du délai par le jeton de l'APPELANT : les deux arrivent
    /// en <see cref="OperationCanceledException"/>, seule la source les sépare.</summary>
    public static ModelInstallIssue Classify(Exception error, bool userCanceled)
    {
        for (Exception? e = error; e is not null; e = e.InnerException)
        {
            switch (e)
            {
                case OperationCanceledException:
                    return userCanceled ? ModelInstallIssue.Canceled : ModelInstallIssue.TimedOut;
                case TimeoutException:
                    return ModelInstallIssue.TimedOut;
                case ModelBoundExceededException:
                    return ModelInstallIssue.TooLarge;
                case IOException io when IsDiskFull(io):
                    return ModelInstallIssue.DiskFull;
                case BZip2Exception:
                case InvalidDataException:
                case EndOfStreamException:
                case FormatException:
                    return ModelInstallIssue.InvalidArchive;
                case HttpRequestException:
                case IOException:
                    return ModelInstallIssue.Network;
                default:
                    break;
            }
        }

        return ModelInstallIssue.Unknown;
    }

    /// <summary>ERROR_DISK_FULL / ERROR_HANDLE_DISK_FULL tels que Windows les remonte
    /// dans le HResult d'une <see cref="IOException"/> d'écriture.</summary>
    private static bool IsDiskFull(IOException error)
        => error.HResult == unchecked((int)0x80070070)
        || error.HResult == unchecked((int)0x80070027);

    /// <summary>
    /// Télécharge, décompresse, valide puis ACTIVE le modèle (§3.4, AST-09b) :
    /// l'ensemble en service ne bouge pas tant que le candidat n'est pas complet.
    /// progressText reçoit la phase courante ; progressPercent la progression (0-100)
    /// ou -1 (indéterminée). Ne lève pas : l'issue est rendue comme une CAUSE, libellé
    /// compris. L'appelant doit avoir libéré le moteur (fichiers verrouillés sinon).
    /// </summary>
    public async Task<ModelInstallResult> DownloadAndInstallAsync(
        IProgress<string> progressText,
        IProgress<double> progressPercent,
        CancellationToken ct)
    {
        var modelsDir = _modelsDir ?? SpeechEngine.ModelsRoot;
        Directory.CreateDirectory(modelsDir);

        // §3.4 point 7 : une seule installation à la fois sur les mêmes destinations —
        // la fenêtre de §3.4 rouverte après une annulation ne doit pas en lancer deux.
        using var verrou = ModelSetLayout.TryLock(modelsDir);
        if (verrou is null)
        {
            _log.Info("Installation du modèle : une autre tentative tient déjà le verrou (§3.4).");
            return new ModelInstallResult(ModelInstallIssue.AlreadyRunning,
                Describe(ModelInstallIssue.AlreadyRunning));
        }

        // Reprise du disque : un plantage n'a pas pu nettoyer derrière lui.
        ModelSetLayout.RemoveStagings(modelsDir, _log);

        // L'échéance LIÉE couvre tout ce qui suit — en-têtes, corps, écritures et
        // extraction —, ce que `HttpClient.Timeout` ne faisait pas (AST-09a).
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(_overallTimeout);

        string staging = ModelSetLayout.CreateStaging(modelsDir);
        try
        {
            var issue = await InstallCoreAsync(modelsDir, staging, progressText, progressPercent, deadline.Token);
            if (issue == ModelInstallIssue.None)
            {
                ModelSetLayout.Activate(modelsDir, staging, _log);
                progressText.Report(Describe(ModelInstallIssue.None));
                progressPercent.Report(100);
            }

            return new ModelInstallResult(issue, Describe(issue));
        }
        catch (Exception ex)
        {
            var issue = Classify(ex, ct.IsCancellationRequested);
            if (issue == ModelInstallIssue.Canceled)
                _log.Info("Installation du modèle : annulée par l'utilisateur.");
            else
                _log.Error("Installation du modèle interrompue : " + issue, ex);
            return new ModelInstallResult(issue, Describe(issue));
        }
    }

    /// <summary>Le travail lui-même, DANS le staging et sous l'échéance liée. Rend None,
    /// Incomplete ou IntegrityFailed ; tout le reste sort en exception, classée par
    /// l'appelant.</summary>
    private async Task<ModelInstallIssue> InstallCoreAsync(
        string modelsDir,
        string staging,
        IProgress<string> progressText,
        IProgress<double> progressPercent,
        CancellationToken deadline)
    {
        using var http = _transport is null
            ? new HttpClient()
            : new HttpClient(_transport, disposeHandler: false);
        // AST-09a : le délai global d'HttpClient ne couvre pas la lecture du corps en
        // mode `ResponseHeadersRead`. L'échéance liée et la borne d'inactivité le
        // remplacent — et elles, elles couvrent aussi le disque et l'extraction.
        http.Timeout = Timeout.InfiniteTimeSpan;

        // 1. VAD (~640 Ko) — dans le MÊME ensemble candidat que Parakeet (AST-09b)
        progressText.Report(Loc.T("Modele_Progres_Vad"));
        progressPercent.Report(-1);
        long vad = await DownloadToFileAsync(http, $"{BaseUrl}/{SileroFile}",
            Path.Combine(staging, SileroFile), _limits.MaxDownloadBytes, null, deadline);
        _log.Info($"silero_vad.onnx téléchargé ({vad / 1024} Ko).");

        // 2. Archive Parakeet (~460 Mo), en flux avec progression
        progressText.Report(Loc.T("Modele_Progres_Parakeet"));
        var tmpArchive = Path.Combine(staging, ParakeetArchive + ".download");
        try
        {
            // §3.4 (révision plan 31) : reprenable, le partiel vivant HORS du staging.
            await DownloadArchiveAsync(http, $"{BaseUrl}/{ParakeetArchive}", modelsDir,
                tmpArchive, progressPercent, deadline);
            _log.Info("Archive Parakeet téléchargée.");

            // 3. Décompression bz2 + tar (plusieurs minutes : 650 Mo décompressés)
            progressText.Report(Loc.T("Modele_Progres_Decompression"));
            progressPercent.Report(-1);
            await Task.Run(() => ExtractArchive(tmpArchive, staging, _limits, deadline), deadline);
            _log.Info("Modèle décompressé.");
        }
        finally
        {
            try { if (File.Exists(tmpArchive)) File.Delete(tmpArchive); } catch { }
        }

        // 4. Empreintes (§3.4 point 4) : le code vérifie, l'humain fournit la table.
        if (_hashes.Count == 0)
        {
            _log.Info("Intégrité NON vérifiée : aucune empreinte de référence n'est renseignée (§3.4).");
        }
        else
        {
            var fautif = ModelIntegrity.FirstMismatch(staging, _hashes);
            if (fautif is not null)
            {
                _log.Error("Empreinte de référence non conforme après extraction : " + fautif);
                return ModelInstallIssue.IntegrityFailed;
            }

            _log.Info($"Intégrité vérifiée : {_hashes.Count} empreinte(s) conformes.");
        }

        // 5. Validation par motif (§3.5), DANS le staging et nulle part ailleurs
        var validation = _validate(staging);
        if (!validation.IsValid)
        {
            _log.Info("Ensemble candidat incomplet : " + string.Join(" ; ", validation.MissingFiles));
            return ModelInstallIssue.Incomplete;
        }

        return ModelInstallIssue.None;
    }

    /// <summary>Téléchargement borné vers un fichier (§3.4 point 3) : la taille
    /// annoncée comme la taille réellement reçue sont plafonnées, et chaque lecture
    /// passe par la borne d'inactivité d'AST-09a.</summary>
    private async Task<long> DownloadToFileAsync(
        HttpClient http,
        string url,
        string destination,
        long maxBytes,
        IProgress<double>? percent,
        CancellationToken deadline)
    {
        using var response = await WithIdleBoundAsync(
            token => http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token), deadline);
        response.EnsureSuccessStatusCode();

        long total = response.Content.Headers.ContentLength ?? -1;
        if (total > maxBytes)
            throw new ModelBoundExceededException("Taille annoncée hors bornes.");

        await using var source = await response.Content.ReadAsStreamAsync(deadline);
        await using var target = File.Create(destination);
        var buffer = new byte[1 << 16];
        long done = 0;
        int read;
        // Chaque lecture est bornée : un corps qui se tait expire au lieu
        // d'attendre l'échéance totale, et l'écran ne ment plus (AST-09a).
        while ((read = await WithIdleBoundAsync(
                   token => source.ReadAsync(buffer.AsMemory(), token).AsTask(), deadline)) > 0)
        {
            done += read;
            if (done > maxBytes)
                throw new ModelBoundExceededException("Corps reçu hors bornes.");

            await target.WriteAsync(buffer.AsMemory(0, read), deadline);
            if (total > 0)
                percent?.Report(done * 100.0 / total);
        }

        return done;
    }

    /// <summary>Téléchargement REPRENABLE de l'archive (§3.4, révision plan 31). Le
    /// partiel vit dans <c>models\.partial\</c> — hors des stagings, que
    /// <see cref="ModelSetLayout.RemoveStagings"/> balaye au début de chaque tentative
    /// (AST-09b) : c'est la décision structurante, et elle existe pour que ce contrat-là
    /// reste littéralement inchangé. Protocole : <c>Range: bytes=&lt;taille&gt;-</c> quand un
    /// partiel utilisable existe ; <b>206</b> ⇒ on ajoute à la suite ; <b>200</b> ⇒ le
    /// serveur ignore la reprise et on écrase le partiel ; valideur changé, partiel plus
    /// gros que l'annoncé ou plage impossible ⇒ le partiel est jeté et l'archive
    /// redemandée entière. Aucune borne n'est relâchée : les octets DÉJÀ présents comptent
    /// dans le plafond, sans quoi la reprise deviendrait la façon de le contourner.
    /// L'archive entière rejoint ENSUITE le staging, où le contrat transactionnel la
    /// reprend sans une ligne de changement.</summary>
    private async Task<long> DownloadArchiveAsync(
        HttpClient http,
        string url,
        string modelsDir,
        string destination,
        IProgress<double> percent,
        CancellationToken deadline)
    {
        long maxBytes = _limits.MaxArchiveBytes;
        string partiel = ModelPartialCache.FilePath(modelsDir, ParakeetArchive);
        Directory.CreateDirectory(ModelPartialCache.Dir(modelsDir));

        var etat = ModelPartialCache.Read(modelsDir, ParakeetArchive);
        bool reprise = ModelPartialCache.ShouldResume(etat, DateTimeOffset.UtcNow);
        if (etat is not null && !reprise)
        {
            // Trop vieux (7 jours) ou vide : « un partiel n'est pas un actif ».
            ModelPartialCache.Remove(modelsDir, ParakeetArchive, _log);
            etat = null;
        }

        long depart = reprise ? etat!.Bytes : 0;
        var response = await SendArchiveAsync(http, url, depart, deadline);
        if (reprise && response.StatusCode == HttpStatusCode.OK)
        {
            // Le serveur ignore la reprise : on écrase le partiel avec CE corps-là.
            _log.Info("Reprise refusée par le serveur (200) : le téléchargement repart de zéro (§3.4).");
            reprise = false;
            depart = 0;
        }
        else if (reprise)
        {
            // §3.4 (révision du 14/09/2026) : ce qui CONDAMNE le partiel et ce qui dit
            // seulement « pas maintenant » ne sont pas la même chose. La fonction pure
            // tranche ; avant elle, un simple 503 détruisait un partiel de 95 %.
            var verdict = ModelPartialCache.Verdict(
                (int)response.StatusCode,
                depart,
                etat!.Validator,
                Valideur(response),
                response.Content.Headers.ContentRange?.Length ?? -1);

            if (verdict == ModelPartialCache.VerdictDeReprise.PartielCondamne)
            {
                // Valideur changé, partiel plus gros que l'annoncé, plage impossible : on
                // jette et on redemande l'archive entière. Jamais additionner deux archives.
                response.Dispose();
                ModelPartialCache.Remove(modelsDir, ParakeetArchive, _log);
                reprise = false;
                depart = 0;
                response = await SendArchiveAsync(http, url, 0, deadline);
            }
            else if (verdict == ModelPartialCache.VerdictDeReprise.IndisponibilitePassagere)
            {
                // On garde le partiel. `EnsureSuccessStatusCode` va jeter juste en dessous,
                // la cause existante s'applique (§3.4), et la tentative suivante reprendra
                // exactement ici.
                _log.Info($"Reprise : réponse {(int)response.StatusCode} — partiel de "
                          + $"{depart / 1024} Ko CONSERVÉ pour la prochaine tentative (§3.4).");
                reprise = false;
            }
        }

        try
        {
            response.EnsureSuccessStatusCode();

            long total = reprise
                ? response.Content.Headers.ContentRange?.Length ?? -1
                : response.Content.Headers.ContentLength ?? -1;
            if (total > maxBytes || depart > maxBytes)
                throw new ModelBoundExceededException("Taille annoncée hors bornes.");

            ModelPartialCache.SaveValidator(modelsDir, ParakeetArchive, Valideur(response));
            long done = depart;

            await using (var source = await response.Content.ReadAsStreamAsync(deadline))
            await using (var target = new FileStream(partiel,
                reprise ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[1 << 16];
                int read;
                // Chaque lecture reste bornée par l'inactivité d'AST-09a : la reprise
                // ajoute un chemin, elle n'assouplit aucune borne.
                while ((read = await WithIdleBoundAsync(
                           token => source.ReadAsync(buffer.AsMemory(), token).AsTask(), deadline)) > 0)
                {
                    done += read;
                    if (done > maxBytes)
                        throw new ModelBoundExceededException("Corps reçu hors bornes.");

                    await target.WriteAsync(buffer.AsMemory(0, read), deadline);
                    if (total > 0)
                        percent.Report(done * 100.0 / total);
                }
            }

            if (reprise)
                _log.Info($"Téléchargement de l'archive repris à {depart / 1024} Ko (§3.4).");

            // L'archive est entière : elle rejoint le staging de la tentative. Le partiel
            // n'existe plus — un partiel corrompu se soldera donc en `InvalidArchive` à
            // l'extraction, et la tentative suivante repartira de zéro (§3.4).
            File.Move(partiel, destination, overwrite: true);
            ModelPartialCache.SaveValidator(modelsDir, ParakeetArchive, null);
            return done;
        }
        finally
        {
            response.Dispose();
        }
    }

    /// <summary>Une requête d'archive, avec l'en-tête <c>Range</c> quand on reprend.</summary>
    private Task<HttpResponseMessage> SendArchiveAsync(HttpClient http, string url, long from, CancellationToken deadline)
        => WithIdleBoundAsync(async token =>
        {
            using var requete = new HttpRequestMessage(HttpMethod.Get, url);
            if (from > 0)
                requete.Headers.Range = new RangeHeaderValue(from, null);
            return await http.SendAsync(requete, HttpCompletionOption.ResponseHeadersRead, token);
        }, deadline);

    /// <summary>Valideur de l'archive tel que le serveur le rend : <c>ETag</c>, à défaut
    /// <c>Last-Modified</c>. Mémorisé à côté du partiel, comparé à la reprise.</summary>
    private static string? Valideur(HttpResponseMessage response)
        => response.Headers.ETag?.Tag
        ?? response.Content.Headers.LastModified?.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>Borne d'inactivité (§3.4, AST-09a) : l'opération dispose de
    /// <see cref="_readIdleTimeout"/> pour rendre quelque chose. Le dépassement devient
    /// un <see cref="TimeoutException"/> — jamais une annulation, qu'on confondrait avec
    /// le geste de l'utilisateur. L'échéance globale, elle, reste une annulation.</summary>
    private async Task<T> WithIdleBoundAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken deadline)
    {
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(deadline);
        idle.CancelAfter(_readIdleTimeout);
        try
        {
            return await work(idle.Token);
        }
        catch (OperationCanceledException) when (!deadline.IsCancellationRequested && idle.IsCancellationRequested)
        {
            throw new TimeoutException("Aucune donnée reçue dans le délai d'inactivité.");
        }
    }

    /// <summary>Extraction ENTRÉE PAR ENTRÉE (§3.4, AST-09a) : le jeton est consulté à
    /// chaque entrée et à chaque bloc, seule façon d'interrompre réellement une
    /// décompression déjà commencée — `Task.Run(action, ct)` ne le fait pas (§5.6 du plan
    /// d'audit). La protection contre les chemins sortant de la destination, que
    /// `TarFile.ExtractToDirectory` assurait, est reconduite ici explicitement — elle
    /// porte désormais sur le STAGING (AST-09b) : une entrée qui vise ailleurs arrête
    /// l'installation (archive invalide). Le nombre d'entrées et le volume extrait sont
    /// bornés (§3.4 point 3) : une archive « zip bomb » ne remplit pas le disque.</summary>
    private static void ExtractArchive(string archivePath, string destination, ModelInstallLimits limits, CancellationToken ct)
    {
        string root = Path.GetFullPath(destination);
        string prefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;

        using var file = File.OpenRead(archivePath);
        using var bzip2 = new BZip2InputStream(file);
        using var reader = new TarReader(bzip2);
        var buffer = new byte[1 << 16];
        int entrees = 0;
        long extrait = 0;

        while (reader.GetNextEntry() is { } entry)
        {
            ct.ThrowIfCancellationRequested();
            if (++entrees > limits.MaxEntries)
                throw new ModelBoundExceededException("Nombre d'entrées d'archive hors bornes.");
            if (string.IsNullOrWhiteSpace(entry.Name))
                continue;

            string full = Path.GetFullPath(Path.Combine(root, entry.Name));
            if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Entrée d'archive hors du dossier de destination.");

            if (entry.EntryType == TarEntryType.Directory)
            {
                Directory.CreateDirectory(full);
                continue;
            }

            // Liens, périphériques, entrées exotiques : ignorés — le modèle n'en a pas.
            if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile))
                continue;

            var data = entry.DataStream;
            if (data is null)
                continue;

            Directory.CreateDirectory(Path.GetDirectoryName(full) ?? root);
            using var output = File.Create(full);
            int read;
            while ((read = data.Read(buffer, 0, buffer.Length)) > 0)
            {
                ct.ThrowIfCancellationRequested();
                extrait += read;
                if (extrait > limits.MaxExtractedBytes)
                    throw new ModelBoundExceededException("Volume extrait hors bornes.");
                output.Write(buffer, 0, read);
            }
        }
    }
}
