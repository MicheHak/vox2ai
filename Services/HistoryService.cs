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

    private void Load()
    {
        lock (_gate)
        {
            if (!File.Exists(_path)) return;
            try
            {
                _entries = JsonSerializer.Deserialize<List<HistoryEntry>>(File.ReadAllText(_path), JsonOpts) ?? new();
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
