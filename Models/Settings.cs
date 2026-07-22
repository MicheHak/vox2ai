// Models/Settings.cs — schéma de settings.json (§10.1)
using VoxLocal.Native;

namespace VoxLocal.Models;

public sealed class Settings
{
    public int Version { get; set; } = 1;
    public HotkeySettings Hotkey { get; set; } = new();
    public AudioSettings Audio { get; set; } = new();
    public TranscriptionSettings Transcription { get; set; } = new();
    public BadgeSettings Badge { get; set; } = new();
    public BehaviorSettings Behavior { get; set; } = new();
    public HistorySettings History { get; set; } = new();
    public VocabularySettings Vocabulary { get; set; } = new();

    public static Settings CreateDefault()
    {
        var s = new Settings
        {
            Hotkey = HotkeySettings.CreateDefault(),
        };
        // §9.3 : défaut = ProcessorCount / 2, borné 1..8
        s.Transcription.FinalThreads = Math.Clamp(Environment.ProcessorCount / 2, 1, 8);
        return s;
    }
}

public sealed class HotkeySettings
{
    public uint Modifiers { get; set; } = 0x0002;   // MOD_CONTROL
    public uint VirtualKey { get; set; } = 0xDE;    // VK_OEM_7 : « ² » sur AZERTY
    public string Display { get; set; } = "Ctrl + ²";

    /// <summary>Défaut selon la disposition clavier au premier lancement (§6.1, Annexe B).</summary>
    public static HotkeySettings CreateDefault()
    {
        long layout = Win32.GetKeyboardLayout(0).ToInt64();
        int langId = (int)(layout & 0xFFFF);
        bool isFrench = (langId & 0x3FF) == 0x0C;   // LANG_FRENCH
        return isFrench
            ? new HotkeySettings { Modifiers = 0x0002, VirtualKey = 0xDE, Display = "Ctrl + ²" }
            : new HotkeySettings { Modifiers = 0x0002, VirtualKey = 0xC0, Display = "Ctrl + `" };
    }
}

public sealed class AudioSettings
{
    public string? DeviceId { get; set; }       // null = périphérique par défaut de Windows
    public string? DeviceName { get; set; }     // second champ de la persistance résiliente (§5.1.3)
    public int SilenceDurationMs { get; set; } = 400;
}

public sealed class TranscriptionSettings
{
    public int PartialIntervalMs { get; set; } = 400;
    public int FinalThreads { get; set; } = 4;
    public bool ShowPartialText { get; set; } = true;
    public bool LowMemoryMode { get; set; }
    public bool AutoStopEnabled { get; set; } = true;      // arrêt automatique mains libres (§4.4)
    public int AutoStopSilenceMs { get; set; } = 2000;
}

public sealed class BadgeSettings
{
    public bool Enabled { get; set; } = true;
    public double? Left { get; set; }    // null = position par défaut au premier affichage (§7.4)
    public double? Top { get; set; }
    public double Opacity { get; set; } = 0.92;
    public string TextSize { get; set; } = "Normal";
}

public sealed class BehaviorSettings
{
    public bool StartWithWindows { get; set; }
    public bool PreserveClipboard { get; set; } = true;
    public bool SoundFeedback { get; set; } = true;   // sons de début/fin de dictée (§7.8)
}

public sealed class HistorySettings
{
    public int MaxEntries { get; set; } = 100;
}

/// <summary>Vocabulaire personnel (§9.6) : corrections déterministes du texte final,
/// principalement pour les mots anglais francisés de travers par le modèle.</summary>
public sealed class VocabularySettings
{
    public List<VocabularyRule> Rules { get; set; } = new();
}

public sealed class VocabularyRule
{
    public string From { get; set; } = "";
    public string To { get; set; } = "";
}
