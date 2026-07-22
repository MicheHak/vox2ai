// Services/SoundService.cs — retour sonore de début/fin de dictée (§7.8, ajout v1.2).
// WAV PCM embarqués en ressources WPF, lecture asynchrone via SoundPlayer.
// Aucun son ne doit jamais faire échouer une dictée : tout est best-effort.
using System.IO;
using System.Media;
using System.Windows;

namespace VoxLocal.Services;

public sealed class SoundService : IDisposable
{
    private readonly Logger _log;
    private readonly SettingsService _settings;
    private readonly SoundPlayer? _startPlayer;
    private readonly SoundPlayer? _endPlayer;
    private readonly Stream? _startStream;   // SoundPlayer exige un flux vivant
    private readonly Stream? _endStream;

    public SoundService(Logger log, SettingsService settings)
    {
        _log = log;
        _settings = settings;
        (_startPlayer, _startStream) = TryLoad("recording_sound.wav");
        (_endPlayer, _endStream) = TryLoad("end_sound.wav");
    }

    private (SoundPlayer?, Stream?) TryLoad(string fileName)
    {
        try
        {
            var resource = Application.GetResourceStream(
                new Uri($"pack://application:,,,/Assets/{fileName}"));
            if (resource is null)
            {
                _log.Warn($"Ressource sonore introuvable : {fileName}");
                return (null, null);
            }
            var player = new SoundPlayer(resource.Stream);
            player.Load();
            return (player, resource.Stream);
        }
        catch (Exception ex)
        {
            _log.Warn($"Chargement du son {fileName} impossible : {ex.Message}");
            return (null, null);
        }
    }

    /// <summary>Début d'enregistrement (entrée en Listening).</summary>
    public void PlayStart() => Play(_startPlayer);

    /// <summary>Fin d'enregistrement (arrêt, annulation ou timeout).</summary>
    public void PlayEnd() => Play(_endPlayer);

    private void Play(SoundPlayer? player)
    {
        if (player is null) return;
        if (!_settings.Current.Behavior.SoundFeedback) return;
        try
        {
            player.Play();   // asynchrone, jamais bloquant
        }
        catch (Exception ex)
        {
            _log.Warn($"Lecture du son impossible : {ex.Message}");
        }
    }

    public void Dispose()
    {
        _startPlayer?.Dispose();
        _endPlayer?.Dispose();
        _startStream?.Dispose();
        _endStream?.Dispose();
    }
}
