// Services/Persistence.cs — résultat de persistance explicite (§10.1, constat AST-10).
//
// Jusqu'ici chaque service écrivait dans un `try { … } catch { _log.Error(…) }` qui
// rendait `void` : disque plein, profil en lecture seule, fichier tenu par un antivirus —
// l'appelant n'apprenait RIEN et l'UI annonçait « enregistré ». Ce fichier donne aux
// services de persistance (réglages, historique, favoris) les trois pièces qui manquaient :
//
//   • une CAUSE du domaine (`PersistIssue`) et son libellé fixe — jamais le message d'une
//     exception système affiché tel quel (§13) ;
//   • un RÉSULTAT (`PersistResult`) que l'appelant doit regarder ;
//   • un STOCKAGE injectable (`IPersistentStore`) pour éprouver un échec d'écriture sans
//     jamais toucher aux fichiers réels de l'utilisateur.
//
// L'écriture atomique elle-même ne change pas (§10.1 contrat 5) : temporaire, puis
// `File.Replace` — `File.Move` à la toute première écriture, `File.Replace` échouant si la
// destination n'existe pas. Pas de `FileShare.ReadWrite`, pas de réessai automatique.
using System.IO;
using System.Text.Json;
using VoxLocal.Resources;

namespace VoxLocal.Services;

/// <summary>Cause contrôlée d'un échec d'écriture (§10.1 contrat 1). Les causes que
/// l'utilisateur doit pouvoir distinguer — et sur lesquelles il peut agir — ont chacune
/// leur valeur ; tout le reste tombe dans <see cref="Unknown"/> plutôt que d'inventer un
/// diagnostic.</summary>
public enum PersistIssue
{
    /// <summary>Écrit et remplacé : la destination porte bien le nouveau contenu.</summary>
    None,

    /// <summary>Dossier absent, chemin invalide, volume déconnecté, échec d'E/S générique.</summary>
    DestinationUnavailable,

    /// <summary>Le volume n'a plus la place d'écrire le fichier temporaire.</summary>
    DiskFull,

    /// <summary>Droits refusés, fichier en lecture seule ou tenu par un tiers.</summary>
    AccessDenied,

    /// <summary>L'objet n'a pas pu être sérialisé : rien n'a été écrit.</summary>
    Serialization,

    /// <summary>Échec non classé. Le journal porte l'exception, l'écran un libellé neutre.</summary>
    Unknown,
}

/// <summary>Ce qu'a donné une écriture. Rendu par TOUTE opération de persistance, à la
/// place de l'ancien <c>void</c> (§10.1 contrat 1).</summary>
public readonly record struct PersistResult(bool Succeeded, PersistIssue Issue)
{
    /// <summary>Écriture réussie.</summary>
    public static PersistResult Ok => new(true, PersistIssue.None);

    /// <summary>Écriture échouée. Une cause <see cref="PersistIssue.None"/> serait un
    /// contresens : elle est ramenée à <see cref="PersistIssue.Unknown"/>.</summary>
    public static PersistResult Failed(PersistIssue issue) =>
        new(false, issue == PersistIssue.None ? PersistIssue.Unknown : issue);

    /// <summary>Libellé FIXE de la cause, pour le JOURNAL — en français, comme tout le
    /// journal (§18.2) ; l'écran lit <see cref="Label"/>, qui passe par le catalogue. Fonction pure :
    /// aucun chemin, aucun message d'exception, aucune donnée utilisateur (§13). Elle est
    /// PARTAGÉE par tous les services de persistance (réglages, historique, favoris) : elle
    /// ne nomme donc JAMAIS l'un d'eux, sans quoi un échec d'écriture de l'historique
    /// s'annoncerait en parlant des réglages. L'appelant ajoute le sujet, la cause reste
    /// générique (retouche d'examen du lot [G1]).</summary>
    public static string Describe(PersistIssue issue) => issue switch
    {
        PersistIssue.None => "enregistré",
        PersistIssue.DestinationUnavailable => "dossier de destination inaccessible",
        PersistIssue.DiskFull => "disque plein",
        PersistIssue.AccessDenied => "accès au fichier refusé",
        PersistIssue.Serialization => "données non sérialisables",
        _ => "cause inconnue",
    };

    /// <summary>Le libellé de CE résultat, pour l'ÉCRAN : même cause, dans la langue de
    /// l'interface (§18, Annexe D 204). Les mêmes contraintes que <see cref="Describe"/>.</summary>
    public string Label => Issue switch
    {
        PersistIssue.None => Loc.T("Persist_Issue_None"),
        PersistIssue.DestinationUnavailable => Loc.T("Persist_Issue_DestinationUnavailable"),
        PersistIssue.DiskFull => Loc.T("Persist_Issue_DiskFull"),
        PersistIssue.AccessDenied => Loc.T("Persist_Issue_AccessDenied"),
        PersistIssue.Serialization => Loc.T("Persist_Issue_Serialization"),
        _ => Loc.T("Persist_Issue_Unknown"),
    };
}

/// <summary>Ce que l'écran DIT d'une écriture (§9.7, §10.1 contrat 4). Fonction pure, et
/// il le faut : c'est elle qui décide si l'utilisateur lit « enregistré » — la promesse
/// même qu'AST-10 a prise en défaut. Une écriture ratée ne doit ni se taire (le réglage
/// disparaîtrait au redémarrage sans un mot) ni mentir ; elle nomme sa cause et dit ce
/// qui reste vrai : le réglage est appliqué, il n'est pas conservé.</summary>
public static class PersistAnnouncement
{
    /// <summary>L'accusé de réception historique du §9.7 — il s'efface au bout de 2,4 s.</summary>
    public static string Saved => Loc.T("Param_EtatEnregistre");

    /// <summary>La phrase à afficher. Aucun chemin, aucun message d'exception (§13).</summary>
    public static string For(PersistResult result) => result.Succeeded
        ? Saved
        : Loc.F("Persist_NotSaved_Format", result.Label);

    /// <summary>Un accusé de SUCCÈS s'efface tout seul ; un état « non enregistré » RESTE
    /// affiché jusqu'à la prochaine écriture réussie. Le faire disparaître au bout de
    /// 2,4 secondes rendrait la panne aussi muette qu'avant la correction.</summary>
    public static bool FadesAway(PersistResult result) => result.Succeeded;
}

/// <summary>Les seules opérations de fichier dont un service de persistance a besoin.
/// Public parce qu'INJECTABLE : la suite de tests en fournit une implémentation qui échoue
/// à la demande, ce qui est le seul moyen d'éprouver un disque plein sans en provoquer
/// un — et sans écrire dans %APPDATA%\VoxLocal (§10.1 contrat 6).</summary>
public interface IPersistentStore
{
    /// <summary>Crée le dossier s'il manque (idempotent).</summary>
    void CreateDirectory(string path);

    bool Exists(string path);

    string ReadAllText(string path);

    void WriteAllText(string path, string contents);

    /// <summary>Remplacement atomique. Échoue si la destination n'existe pas — c'est le
    /// contrat de <see cref="File.Replace(string, string, string?)"/>, et la raison du
    /// repli sur <see cref="Move"/> à la première écriture.</summary>
    void Replace(string sourceFileName, string destinationFileName);

    void Move(string sourceFileName, string destinationFileName);

    void Delete(string path);
}

/// <summary>Le stockage de PRODUCTION : `System.IO` sans un gramme de logique.</summary>
public sealed class FileSystemStore : IPersistentStore
{
    /// <summary>Instance partagée : l'objet n'a aucun état.</summary>
    public static FileSystemStore Instance { get; } = new();

    public void CreateDirectory(string path) => Directory.CreateDirectory(path);

    public bool Exists(string path) => File.Exists(path);

    public string ReadAllText(string path) => File.ReadAllText(path);

    public void WriteAllText(string path, string contents) => File.WriteAllText(path, contents);

    public void Replace(string sourceFileName, string destinationFileName) =>
        File.Replace(sourceFileName, destinationFileName, destinationBackupFileName: null);

    public void Move(string sourceFileName, string destinationFileName) =>
        File.Move(sourceFileName, destinationFileName);

    public void Delete(string path) => File.Delete(path);
}

/// <summary>L'écriture atomique, en un seul endroit pour les trois services qui la
/// pratiquaient à l'identique (§10.1 contrat 5).</summary>
internal static class AtomicWrite
{
    /// <summary>Sérialise puis écrit <paramref name="path"/> de façon atomique et rend un
    /// résultat. Ne lève JAMAIS : l'échec est une valeur, pas une exception qui traverse
    /// l'UI (§10.1 contrat 1). <paramref name="quoi"/> nomme le fichier dans le journal —
    /// jamais son chemin complet (§13).</summary>
    public static PersistResult Write(
        IPersistentStore store, string path, Func<string> serialize, Logger log, string what)
    {
        try
        {
            var content = serialize();
            var tmp = path + ".tmp";
            store.WriteAllText(tmp, content);
            // `File.Replace` échoue si la destination n'existe pas — première écriture.
            if (store.Exists(path)) store.Replace(tmp, path);
            else store.Move(tmp, path);
            return PersistResult.Ok;
        }
        catch (Exception ex)
        {
            var cause = Classify(ex);
            log.Error("Échec d'écriture de " + what + " — " + PersistResult.Describe(cause), ex);
            return PersistResult.Failed(cause);
        }
    }

    /// <summary>Classe une exception d'écriture en cause du domaine. Fonction PURE : c'est
    /// elle que la suite éprouve, pas un disque réellement plein. L'ordre des branches
    /// compte — <see cref="DirectoryNotFoundException"/> et <see cref="FileNotFoundException"/>
    /// dérivent d'<see cref="IOException"/>.</summary>
    public static PersistIssue Classify(Exception ex) => ex switch
    {
        UnauthorizedAccessException => PersistIssue.AccessDenied,
        DirectoryNotFoundException => PersistIssue.DestinationUnavailable,
        FileNotFoundException => PersistIssue.DestinationUnavailable,
        PathTooLongException => PersistIssue.DestinationUnavailable,
        IOException io when IsDiskFull(io) => PersistIssue.DiskFull,
        IOException => PersistIssue.DestinationUnavailable,
        JsonException => PersistIssue.Serialization,
        NotSupportedException => PersistIssue.Serialization,
        _ => PersistIssue.Unknown,
    };

    /// <summary>ERROR_DISK_FULL (112) et ERROR_HANDLE_DISK_FULL (39), tels que le CLR les
    /// enveloppe dans le <c>HResult</c> d'une <see cref="IOException"/>.</summary>
    private static bool IsDiskFull(IOException ex)
    {
        const int DiskFull = unchecked((int)0x8007_0070);
        const int DiskFullHandle = unchecked((int)0x8007_0027);
        return ex.HResult == DiskFull || ex.HResult == DiskFullHandle;
    }
}
