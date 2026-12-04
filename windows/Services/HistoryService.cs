// Services/HistoryService.cs — historique local des transcriptions (§10.2).
// %APPDATA%\VoxLocal\history.json — N dernières entrées, écriture atomique.
// L'audio, lui, n'est JAMAIS écrit sur disque (engagement §10.2).
using System.IO;
using System.Text.Json;
using VoxLocal.Models;

namespace VoxLocal.Services;

public sealed class HistoryService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    private readonly Logger _log;
    private readonly SettingsService _settings;
    private readonly object _gate = new();
    private readonly string _path;
    private readonly IPersistentStore _store;
    private List<HistoryEntry> _entries = new();

    /// <param name="directory">Dossier de stockage. Null = %APPDATA%\VoxLocal (production).
    /// Paramétrable UNIQUEMENT pour les tests, comme <see cref="SettingsService"/> et
    /// <see cref="FavoritesService"/> : sans ça, éprouver un échec d'écriture écraserait
    /// l'historique RÉEL de qui lance la suite (§10.1 contrat 6).</param>
    /// <param name="store">Stockage injectable. Null = le vrai système de fichiers.</param>
    public HistoryService(Logger log, SettingsService settings,
        string? directory = null, IPersistentStore? store = null)
    {
        _log = log;
        _settings = settings;
        _store = store ?? FileSystemStore.Instance;
        var dir = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VoxLocal");
        _store.CreateDirectory(dir);
        _path = Path.Combine(dir, "history.json");
        Load();
    }

    public IReadOnlyList<HistoryEntry> GetRecent(int count)
    {
        lock (_gate)
            return _entries.Take(count).ToList();
    }

    /// <summary>Ajoute une dictée et rend le résultat de l'écriture. §10.1 contrat 3 : la
    /// politique est l'INVERSE de <see cref="Clear"/>. Si le disque échoue, l'entrée
    /// RESTE en mémoire — `HistoryService` est le filet de la dictée, il écrit avant
    /// l'injection (§7.9.1) — et l'appelant poursuit la remise à l'utilisateur. On ne jette
    /// jamais une dictée parce qu'un fichier n'a pas pu s'écrire ; on le signale.</summary>
    public PersistResult Add(string text, double durationSeconds)
    {
        if (string.IsNullOrWhiteSpace(text)) return PersistResult.Ok;   // rien à persister
        lock (_gate)
        {
            _entries.Insert(0, new HistoryEntry
            {
                Timestamp = DateTime.Now,
                Text = text,
                DurationSeconds = durationSeconds,
            });
            int max = Math.Max(1, _settings.Current.History.MaxEntries);
            if (_entries.Count > max)
                _entries.RemoveRange(max, _entries.Count - max);
            return SaveLocked(_entries);
        }
    }

    /// <summary>Vide l'historique et rend le résultat de l'écriture. §10.1 contrat 2 : le
    /// candidat VIDE est persisté AVANT d'être publié en mémoire. Si l'écriture échoue,
    /// l'état mémoire précédent est conservé tel quel — mémoire et disque restent
    /// cohérents, et l'appelant n'annonce aucune suppression qui n'a pas eu lieu.</summary>
    public PersistResult Clear()
    {
        lock (_gate)
        {
            var candidate = new List<HistoryEntry>();
            var result = SaveLocked(candidate);
            if (!result.Succeeded) return result;   // pas de faux accusé de suppression
            _entries = candidate;
            return result;
        }
    }

    /// <summary>Applique le plafond à une liste tout juste désérialisée : conserve les
    /// <paramref name="max"/> PREMIÈRES entrées de l'ordre du fichier — pour l'historique,
    /// les plus récentes d'abord (§10.2) — et rend le nombre d'entrées écartées. Fonction
    /// PURE (aucune E/S, aucun état) : c'est elle que la suite de tests éprouve
    /// (plan 25 §3.7).</summary>
    internal static int CapLoaded(List<HistoryEntry> entries, int max)
    {
        max = Math.Max(1, max);   // même garde qu'Add : un plafond nul viderait tout
        if (entries.Count <= max) return 0;
        int discarded = entries.Count - max;
        entries.RemoveRange(max, discarded);
        return discarded;
    }

    private void Load()
    {
        lock (_gate)
        {
            if (!_store.Exists(_path)) return;
            try
            {
                _entries = JsonSerializer.Deserialize<List<HistoryEntry>>(_store.ReadAllText(_path), JsonOpts) ?? new();
                // Plan 25 §3.7 : le plafond vaut AUSSI au chargement. Un fichier écrit sous un
                // réglage plus élevé — ou à la main — restait sinon intégralement en mémoire, et
                // était réécrit tel quel : la borne ne mordait qu'au prochain Add.
                int discarded = CapLoaded(_entries, _settings.Current.History.MaxEntries);
                if (discarded > 0)
                    _log.Info($"§10.2 : {discarded} entrée(s) d'historique au-delà du plafond écartée(s) au chargement.");
            }
            catch (Exception ex)
            {
                _log.Error("history.json illisible — historique réinitialisé", ex);
                try
                {
                    var bak = _path + ".bak";
                    if (_store.Exists(bak)) _store.Delete(bak);
                    _store.Move(_path, bak);
                }
                catch
                {
                    // best-effort
                }
                _entries = new();
            }
        }
    }

    /// <summary>Écrit la liste DONNÉE — pas forcément <c>_entries</c> : `Clear` persiste un
    /// candidat avant de le publier (§10.1 contrat 2).</summary>
    private PersistResult SaveLocked(List<HistoryEntry> toWrite) =>
        AtomicWrite.Write(_store, _path, () => JsonSerializer.Serialize(toWrite, JsonOpts),
            _log, "history.json");
}
