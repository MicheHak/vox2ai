// Core/OnboardingMicDevice.cs — ce que l'écran ② demande au micro (§17.4 ②, §17.10 points
// 5 et 7), et l'adaptateur qui le sert avec les vraies briques audio.
//
// Pourquoi une interface, alors que le §17.4 ② exige justement de réutiliser
// `AudioDeviceManager`, `AudioCapture` et `LevelMeter` sans ouvrir de chemin audio neuf ?
// Parce que les deux premières sont `sealed` et parlent COM : la relecture du 14/09/2026
// a trouvé trois défauts dans l'écran ② — le micro choisi n'était pas celui de la
// première dictée (G04), un débranchement laissait « On vous entend » affiché (G05), et
// quitter n'importe quel écran coupait la capture d'une session vivante (G07) — qu'aucun
// test ne pouvait prendre : les éprouver aurait demandé de brancher et débrancher un
// micro sur la machine de l'utilisateur.
//
// Cette interface est donc l'EXACTE surface que l'écran ② utilise, et rien de plus.
// L'adaptateur ci-dessous ne fait que transmettre : aucun chemin audio neuf, aucun octet
// audio sur disque (§13, non négociable) — l'écran ne reçoit qu'un RMS déjà calculé sur le
// thread audio (§7.5), c'est-à-dire un nombre.
//
// Deux règles portées par l'adaptateur, et ce sont elles qui coûtaient cher :
//
//   1. LA CAPTURE QU'ON N'A PAS OUVERTE NE S'ARRÊTE PAS (§17.10 point 7). `Fermer()` ne
//      fait rien si `Ouvrir` n'a pas réussi : une dictée en cours garde son flux. Couper
//      sous elle détacherait son événement d'arrêt, et la session resterait `Listening`
//      sans jamais recevoir l'échantillon qui la terminerait (§5.6.1).
//   2. UNE CAPTURE ARRÊTÉE SE DIT (§17.10 point 5). `AudioCapture.CaptureStopped` n'est
//      levé que sur un arrêt INATTENDU — le gestionnaire est détaché lors d'un arrêt
//      volontaire. C'est donc exactement le signal « le micro vient de disparaître ».

using VoxLocal.Models;
using VoxLocal.Services;

namespace VoxLocal.Core;

/// <summary>
/// Ce dont l'écran ② a besoin du micro (§17.4, ②) — et rien de plus. `OnboardingMicDevice`
/// la remplit avec les vraies briques ; la suite de tests en passe un double, et
/// n'ouvre jamais de micro.
/// </summary>
public interface IOnboardingMicDevice
{
    /// <summary>Les périphériques de capture (§5.1.2). Réénumérés à chaque appel : c'est
    /// la liste qui bouge quand on branche un micro.</summary>
    IReadOnlyList<AudioDeviceInfo> ListDevices();

    /// <summary>Ouvre la capture sur un périphérique — <c>null</c> = le défaut de Windows,
    /// rôle <c>Console</c> (§5.1.4). Rend <c>false</c> si rien n'a pu s'ouvrir : c'est
    /// l'écran de panne du §17.5 point 1, pas une exception qui remonte.</summary>
    bool Open(string? id);

    /// <summary>Referme la capture — et SEULEMENT si c'est celle qu'on a ouverte
    /// (§17.10 point 7).</summary>
    void Close();

    /// <summary>La capture que l'écran ② a ouverte tourne-t-elle encore ? Faux dès qu'elle
    /// s'est arrêtée, volontairement ou non : c'est ce qui invalide les mesures.</summary>
    bool IsRunning { get; }

    /// <summary>Le RMS des 100 dernières ms, après AGC (§5.3) — un nombre, jamais un
    /// échantillon : il n'y a rien ici à écrire sur disque (§13).</summary>
    float Level { get; }

    /// <summary>La liste des périphériques a changé (§5.1.2) — un micro branché ou
    /// débranché. Levé depuis un thread COM : un abonné d'interface marshale.</summary>
    event EventHandler? ListChanged;

    /// <summary>La capture s'est arrêtée SANS qu'on le demande (§17.10 point 5). Levé
    /// depuis un thread audio : un abonné d'interface marshale.</summary>
    event EventHandler? Stopped;
}

/// <summary>
/// L'adaptateur de production (§17.4, ②) : `AudioDeviceManager` + `AudioCapture`, ceux du
/// test du micro des paramètres (§5.1.7). De la transmission pure — ce qui DÉCIDE vit
/// dans <see cref="MicCheck"/> et <see cref="OnboardingMic"/>.
/// </summary>
public sealed class OnboardingMicDevice : IOnboardingMicDevice, IDisposable
{
    private readonly AudioDeviceManager _devices;
    private readonly AudioCapture _capture;
    private readonly Logger _log;

    /// <summary>§17.10 point 7 : la capture en cours est-elle la NÔTRE ? C'est la seule
    /// que l'on ait le droit d'arrêter.</summary>
    private bool _ownsCapture;

    private bool _disposed;

    public OnboardingMicDevice(AudioDeviceManager devices, AudioCapture capture, Logger log)
    {
        _devices = devices;
        _capture = capture;
        _log = log;

        _devices.DevicesChanged += OnListChanged;
        _capture.CaptureStopped += OnCaptureStopped;
    }

    /// <inheritdoc/>
    public event EventHandler? ListChanged;

    /// <inheritdoc/>
    public event EventHandler? Stopped;

    /// <inheritdoc/>
    public bool IsRunning => _ownsCapture && _capture.IsCapturing;

    /// <inheritdoc/>
    public float Level => _capture.RmsLevel;

    /// <inheritdoc/>
    public IReadOnlyList<AudioDeviceInfo> ListDevices() => _devices.EnumerateCaptureDevices();

    /// <inheritdoc/>
    public bool Open(string? id)
    {
        try
        {
            // La capture PREND POSSESSION du wrapper COM (plan 25 §3.1) : ne plus le toucher.
            var device = id is null
                ? _devices.GetDefaultCaptureDevice()
                : _devices.GetDeviceById(id);

            if (device is null) return false;

            _capture.Start(device);
            _ownsCapture = true;
            return true;
        }
        catch (Exception ex)
        {
            _log.Error("Parcours, écran ② : ouverture du micro impossible", ex);
            return false;
        }
    }

    /// <inheritdoc/>
    public void Close()
    {
        // §17.10 point 7 : rien à fermer si l'on n'a rien ouvert. Une dictée en cours
        // garde son flux — la couper la laisserait vivante sans jamais rien recevoir.
        if (!_ownsCapture) return;

        _ownsCapture = false;
        if (_capture.IsCapturing) _capture.Stop();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _devices.DevicesChanged -= OnListChanged;
        _capture.CaptureStopped -= OnCaptureStopped;
        GC.SuppressFinalize(this);
    }

    private void OnListChanged(object? sender, EventArgs e) => ListChanged?.Invoke(this, EventArgs.Empty);

    /// <summary>§17.10 point 5 : un arrêt INATTENDU (le gestionnaire est détaché lors d'un
    /// arrêt volontaire, §5.2). La capture n'est plus la nôtre, et les mesures qu'elle a
    /// produites ne disent plus rien du présent.</summary>
    private void OnCaptureStopped(Exception? cause)
    {
        if (!_ownsCapture) return;

        _ownsCapture = false;
        Stopped?.Invoke(this, EventArgs.Empty);
    }
}
