// Core/AudioDeviceManager.cs — énumération, résolution résiliente, hotplug (§5.1)
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using VoxLocal.Models;
using VoxLocal.Resources;
using VoxLocal.Services;

namespace VoxLocal.Core;

public enum DeviceResolutionKind
{
    DefaultTracking,     // deviceId null → défaut Windows, suivi actif (§5.1.4)
    ById,                // deviceId résolu directement
    ByNameIdUpdated,     // retrouvé par nom, deviceId mis à jour — persister les paramètres
    FallbackToDefault,   // introuvable → défaut, configuration préservée
    NoDevice,            // aucun micro
}

public sealed record DeviceResolution(MMDevice? Device, DeviceResolutionKind Kind, string? UserNotice);

/// <summary>
/// Périphériques de capture : énumération (§5.1.2), résolution résiliente à deux
/// champs (§5.1.3), suivi du défaut sur le rôle Console (§5.1.4, correction v1.2)
/// et notifications de branchement à chaud (§5.1.5).
/// Les événements sont levés sur un thread COM arbitraire : les abonnés UI
/// doivent marshaler via Dispatcher.BeginInvoke.
/// </summary>
public sealed class AudioDeviceManager : IDisposable
{
    private readonly Logger _log;
    private readonly MMDeviceEnumerator _enumerator = new();
    private readonly NotificationClient _notification;
    private bool _disposed;

    public AudioDeviceManager(Logger log)
    {
        _log = log;
        _notification = new NotificationClient(this);
        _enumerator.RegisterEndpointNotificationCallback(_notification);
    }

    /// <summary>Ajout, retrait ou changement d'état d'un périphérique (thread COM).</summary>
    public event EventHandler? DevicesChanged;

    /// <summary>Le périphérique de capture par défaut (rôle Console) a changé (thread COM).</summary>
    public event EventHandler? DefaultCaptureChanged;

    /// <summary>Un périphérique a été retiré ou désactivé (thread COM). Argument : ID WASAPI.</summary>
    public event EventHandler<string>? DeviceRemoved;

    public List<AudioDeviceInfo> EnumerateCaptureDevices()
    {
        var result = new List<AudioDeviceInfo>();
        string? defaultId = null;
        try
        {
            // Wrapper COM interrogé pour son seul ID : libéré aussitôt (plan 25 §3.1).
            using var def = _enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console);
            defaultId = def.ID;
        }
        catch
        {
            // aucun périphérique par défaut disponible
        }

        try
        {
            foreach (var d in _enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
            {
                // Aucun MMDevice n'est retenu ici — seules des données immuables sont
                // recopiées : chaque wrapper est libéré dès sa lecture (plan 25 §3.1).
                using var device = d;
                result.Add(new AudioDeviceInfo(device.ID, device.FriendlyName, device.ID == defaultId, IsAvailable: true));
            }
        }
        catch (Exception ex)
        {
            _log.Error("Échec d'énumération des périphériques de capture", ex);
        }
        return result;
    }

    public MMDevice? GetDefaultCaptureDevice()
    {
        try
        {
            return _enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console);
        }
        catch
        {
            return null;
        }
    }

    public MMDevice? GetDeviceById(string id)
    {
        try
        {
            var d = _enumerator.GetDevice(id);
            if (d is { State: DeviceState.Active })
                return d;
            // Périphérique connu mais non actif : le wrapper n'est pas rendu à
            // l'appelant, donc c'est ici qu'il se libère (plan 25 §3.1).
            d?.Dispose();
            return null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Résolution en quatre étapes (§5.1.3). À l'étape 3, audio.DeviceId est mis à
    /// jour : l'appelant doit alors persister les paramètres. À l'étape 4, la
    /// configuration n'est PAS écrasée — si le micro revient, elle le désigne encore.
    /// </summary>
    public DeviceResolution Resolve(AudioSettings audio)
    {
        // 1. deviceId null → périphérique par défaut Windows + suivi (§5.1.4)
        if (audio.DeviceId is null)
        {
            var def = GetDefaultCaptureDevice();
            return def is null
                ? new DeviceResolution(null, DeviceResolutionKind.NoDevice, Loc.T("Audio_AucunMicro"))
                : new DeviceResolution(def, DeviceResolutionKind.DefaultTracking, null);
        }

        // 2. deviceId résout vers un périphérique actif
        var byId = GetDeviceById(audio.DeviceId);
        if (byId is not null)
            return new DeviceResolution(byId, DeviceResolutionKind.ById, null);

        // 3. correspondance exacte par nom → mise à jour du deviceId
        try
        {
            foreach (var d in _enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
            {
                if (d.FriendlyName == audio.DeviceName)
                {
                    _log.Info($"Périphérique retrouvé par nom, deviceId mis à jour : « {d.FriendlyName} »");
                    audio.DeviceId = d.ID;
                    return new DeviceResolution(d, DeviceResolutionKind.ByNameIdUpdated, null);
                }
                // Périphérique énuméré non choisi : libéré sur place (plan 25 §3.1).
                // Ceux qui suivent le retour ci-dessus ne sont jamais créés (la
                // collection NAudio instancie à la demande) et n'ont rien à libérer.
                d.Dispose();
            }
        }
        catch (Exception ex)
        {
            _log.Error("Échec de la résolution par nom", ex);
        }

        // 4. repli sur le défaut — configuration préservée
        var fallback = GetDefaultCaptureDevice();
        if (fallback is null)
            return new DeviceResolution(null, DeviceResolutionKind.NoDevice, Loc.T("Audio_AucunMicro"));
        var requested = audio.DeviceName ?? audio.DeviceId;

        // §18.2 : le JOURNAL reste en français, la NOTICE part à l'écran et se traduit.
        // Les confondre laissait la phrase française sous une interface anglaise (A03).
        _log.Warn($"Micro « {requested} » introuvable, utilisation du périphérique par défaut");
        return new DeviceResolution(fallback, DeviceResolutionKind.FallbackToDefault,
                                    Loc.F("Audio_MicroIntrouvable_Format", requested));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            _enumerator.UnregisterEndpointNotificationCallback(_notification);
        }
        catch
        {
            // désinscription best-effort
        }
        _enumerator.Dispose();
    }

    /// <summary>Callbacks COM (§5.1.5). Ne doivent jamais lever d'exception.</summary>
    private sealed class NotificationClient : IMMNotificationClient
    {
        private readonly AudioDeviceManager _owner;

        public NotificationClient(AudioDeviceManager owner)
        {
            _owner = owner;
        }

        public void OnDeviceStateChanged(string deviceId, DeviceState newState)
        {
            try
            {
                _owner._log.Info($"Périphérique {deviceId} : état {newState}");
                _owner.DevicesChanged?.Invoke(_owner, EventArgs.Empty);
                if (newState != DeviceState.Active)
                    _owner.DeviceRemoved?.Invoke(_owner, deviceId);
            }
            catch
            {
            }
        }

        public void OnDeviceAdded(string pwstrDeviceId)
        {
            try
            {
                _owner.DevicesChanged?.Invoke(_owner, EventArgs.Empty);
            }
            catch
            {
            }
        }

        public void OnDeviceRemoved(string deviceId)
        {
            try
            {
                _owner.DevicesChanged?.Invoke(_owner, EventArgs.Empty);
                _owner.DeviceRemoved?.Invoke(_owner, deviceId);
            }
            catch
            {
            }
        }

        public void OnDefaultDeviceChanged(DataFlow flow, Role role, string defaultDeviceId)
        {
            try
            {
                // Rôle Console uniquement (§5.1.4, correction v1.2) — sert aussi de
                // déduplication : Windows notifie une fois par rôle.
                if (flow == DataFlow.Capture && role == Role.Console)
                    _owner.DefaultCaptureChanged?.Invoke(_owner, EventArgs.Empty);
            }
            catch
            {
            }
        }

        public void OnPropertyValueChanged(string pwstrDeviceId, PropertyKey key)
        {
        }
    }
}
