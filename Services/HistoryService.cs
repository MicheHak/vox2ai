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
    private List<HistoryEntry> _entries = new();

    public HistoryService(Logger log, SettingsService settings)
    {
        _log = log;
        _settings = settings;
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VoxLocal");
        Directory.CreateDirectory(dir);
        _path = Path.Combine(dir, "history.json");
        Load();
    }

    public IReadOnlyList<HistoryEntry> GetRecent(int count)
    {
        lock (_gate)
            return _entries.Take(count).ToList();
    }

    public void Add(string text, double durationSeconds)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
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
            SaveLocked();
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _entries.Clear();
            SaveLocked();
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
        int ecartees = entries.Count - max;
        entries.RemoveRange(max, ecartees);
        return ecartees;
    }

    private void Load()
    {
        lock (_gate)
        {
            if (!File.Exists(_path)) return;
            try
            {
                _entries = JsonSerializer.Deserialize<List<HistoryEntry>>(File.ReadAllText(_path), JsonOpts) ?? new();
                // Plan 25 §3.7 : le plafond vaut AUSSI au chargement. Un fichier écrit sous un
                // réglage plus élevé — ou à la main — restait sinon intégralement en mémoire, et
                // était réécrit tel quel : la borne ne mordait qu'au prochain Add.
                int ecartees = CapLoaded(_entries, _settings.Current.History.MaxEntries);
                if (ecartees > 0)
                    _log.Info($"§10.2 : {ecartees} entrée(s) d'historique au-delà du plafond écartée(s) au chargement.");
            }
            catch (Exception ex)
            {
                _log.Error("history.json illisible — historique réinitialisé", ex);
                try
                {
                    var bak = _path + ".bak";
                    if (File.Exists(bak)) File.Delete(bak);
                    File.Move(_path, bak);
                }
                catch
                {
                    // best-effort
                }
                _entries = new();
            }
        }
    }

    private void SaveLocked()
    {
        try
        {
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_entries, JsonOpts));
            if (File.Exists(_path)) File.Replace(tmp, _path, destinationBackupFileName: null);
            else File.Move(tmp, _path);
        }
        catch (Exception ex)
        {
            _log.Error("Échec d'écriture de history.json", ex);
        }
    }
}
