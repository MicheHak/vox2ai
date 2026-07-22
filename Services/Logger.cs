// Services/Logger.cs — journalisation asynchrone non bloquante (§10.3)
using System.Collections.Concurrent;
using System.IO;
using System.Text;

namespace VoxLocal.Services;

/// <summary>
/// Journal quotidien dans %LOCALAPPDATA%\VoxLocal\logs, rotation 7 jours au démarrage.
/// Règle absolue (§10.3) : aucune donnée transcrite ne passe par ce journal —
/// uniquement transitions d'état, erreurs et métriques de durée.
/// </summary>
public sealed class Logger : IDisposable
{
    private readonly string _dir;
    private readonly BlockingCollection<string> _queue = new(boundedCapacity: 10_000);
    private readonly Thread _writerThread;

    public Logger()
    {
        _dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "VoxLocal", "logs");
        Directory.CreateDirectory(_dir);
        TryRotate();
        _writerThread = new Thread(WriterLoop) { IsBackground = true, Name = "VoxLocal.Logger" };
        _writerThread.Start();
    }

    /// <summary>Dossier des journaux — utilisé par « Ouvrir le dossier des journaux » (§9.5).</summary>
    public string LogDirectory => _dir;

    public void Info(string message) => Enqueue("INFO ", message);

    public void Warn(string message) => Enqueue("WARN ", message);

    public void Error(string message, Exception? ex = null)
        => Enqueue("ERROR", ex is null
            ? message
            : $"{message} — {ex.GetType().Name}: {ex.Message}{Environment.NewLine}{ex.StackTrace}");

    private void Enqueue(string level, string message)
    {
        var line = $"{DateTime.Now:HH:mm:ss.fff} [{level}] {message}";
        _queue.TryAdd(line);   // file pleine → ligne perdue plutôt que de bloquer l'appelant
    }

    private void WriterLoop()
    {
        StreamWriter? writer = null;
        string currentDate = "";
        try
        {
            foreach (var line in _queue.GetConsumingEnumerable())
            {
                var today = DateTime.Now.ToString("yyyy-MM-dd");
                if (writer is null || today != currentDate)
                {
                    writer?.Dispose();
                    currentDate = today;
                    writer = new StreamWriter(
                        Path.Combine(_dir, $"voxlocal-{today}.log"),
                        append: true, Encoding.UTF8);
                }
                writer.WriteLine(line);
                if (_queue.Count == 0) writer.Flush();
            }
        }
        catch
        {
            // le journal ne doit jamais faire planter l'application (§1.1)
        }
        finally
        {
            writer?.Dispose();
        }
    }

    private void TryRotate()
    {
        try
        {
            var limit = DateTime.Now.AddDays(-7);
            foreach (var f in System.IO.Directory.EnumerateFiles(_dir, "voxlocal-*.log"))
                if (File.GetLastWriteTime(f) < limit)
                    File.Delete(f);
        }
        catch
        {
            // rotation best-effort
        }
    }

    public void Dispose()
    {
        _queue.CompleteAdding();
        _writerThread.Join(TimeSpan.FromSeconds(2));
    }
}
