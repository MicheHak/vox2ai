// Models/HistoryEntry.cs — entrée d'historique (§10.2)
namespace VoxLocal.Models;

public sealed class HistoryEntry
{
    public DateTime Timestamp { get; set; }
    public string Text { get; set; } = "";
    public double DurationSeconds { get; set; }
}
