// Models/AudioDeviceInfo.cs — modèle de périphérique (§5.1.1)
namespace VoxLocal.Models;

public sealed record AudioDeviceInfo(
    string Id,             // MMDevice.ID — identifiant WASAPI
    string FriendlyName,   // « Microphone (Realtek Audio) »
    bool IsDefault,
    bool IsAvailable);
