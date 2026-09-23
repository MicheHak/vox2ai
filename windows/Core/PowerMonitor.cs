// Core/PowerMonitor.cs — reprise après veille (§5.1.8, correction v1.2).
// Une fenêtre message-only ne reçoit pas les broadcasts : l'enregistrement
// RegisterSuspendResumeNotification force la livraison ciblée de
// WM_POWERBROADCAST au handle fourni. Le message lui-même est traité par le
// HwndSourceHook de HotkeyManager, qui lève SystemResumed.
using VoxLocal.Native;
using VoxLocal.Services;

namespace VoxLocal.Core;

public sealed class PowerMonitor : IDisposable
{
    private readonly Logger _log;
    private IntPtr _registration;

    public PowerMonitor(Logger log, IntPtr messageWindow)
    {
        _log = log;
        _registration = Win32.RegisterSuspendResumeNotification(
            messageWindow, Win32.DEVICE_NOTIFY_WINDOW_HANDLE);
        if (_registration == IntPtr.Zero)
            _log.Warn("RegisterSuspendResumeNotification a échoué — la reprise après veille ne sera pas détectée.");
        else
            _log.Info("Surveillance de la veille active (RegisterSuspendResumeNotification).");
    }

    public void Dispose()
    {
        if (_registration == IntPtr.Zero) return;
        Win32.UnregisterSuspendResumeNotification(_registration);
        _registration = IntPtr.Zero;
    }
}
