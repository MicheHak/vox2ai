// Core/HotkeyManager.cs — RegisterHotKey sur fenêtre message-only (§6.2),
// debounce 250 ms (§6.3), gestion des conflits avec restauration (§6.4).
using System.Windows.Interop;
using VoxLocal.Native;
using VoxLocal.Services;

namespace VoxLocal.Core;

/// <summary>
/// Raccourci global en mode bascule. Le WM_HOTKEY est capté par un HwndSourceHook
/// attaché à une fenêtre message-only créée au démarrage — jamais à BadgeWindow,
/// qui peut être masquée (§6.2). À créer sur le thread UI (le hook est servi par
/// la boucle de messages WPF) ; HotkeyPressed est donc levé sur le thread UI.
/// </summary>
public sealed class HotkeyManager : IDisposable
{
    private readonly Logger _log;
    private readonly HwndSource _source;
    private long _lastHotkeyTicks;
    private bool _registered;
    private uint _modifiers;
    private uint _virtualKey;

    public HotkeyManager(Logger log)
    {
        _log = log;
        var parameters = new HwndSourceParameters("VoxLocal.MessageWindow")
        {
            Width = 0,
            Height = 0,
            PositionX = 0,
            PositionY = 0,
            WindowStyle = 0,
            ParentWindow = Win32.HWND_MESSAGE,
        };
        _source = new HwndSource(parameters);
        _source.AddHook(WndProc);
    }

    /// <summary>Handle de la fenêtre message-only — réutilisé par EscapeHook (lot 12,
    /// PostMessage §6.6) et PowerMonitor (lot 12, RegisterSuspendResumeNotification §5.1.8).</summary>
    public IntPtr Handle => _source.Handle;

    /// <summary>Appui accepté (après debounce), sur le thread UI.</summary>
    public event EventHandler? HotkeyPressed;

    /// <summary>Échap capté par EscapeHook pendant une dictée (§6.6), sur le thread UI.</summary>
    public event EventHandler? EscapePressed;

    /// <summary>Reprise du système après veille (§5.1.8), sur le thread UI.</summary>
    public event EventHandler? SystemResumed;

    public bool IsRegistered => _registered;

    /// <summary>
    /// Enregistre la combinaison (MOD_NOREPEAT ajouté d'office, §6.2). En cas de
    /// conflit, l'ancien raccourci est restauré immédiatement (§6.4) et error
    /// contient le message à afficher — jamais d'échec silencieux.
    /// </summary>
    public bool TryRegister(uint modifiers, uint virtualKey, out string? error)
    {
        error = null;
        uint previousModifiers = _modifiers;
        uint previousVk = _virtualKey;
        bool hadPrevious = _registered;

        if (_registered)
        {
            Win32.UnregisterHotKey(Handle, Win32.HOTKEY_ID);
            _registered = false;
        }

        if (Win32.RegisterHotKey(Handle, Win32.HOTKEY_ID, modifiers | Win32.MOD_NOREPEAT, virtualKey))
        {
            _modifiers = modifiers;
            _virtualKey = virtualKey;
            _registered = true;
            _log.Info($"Raccourci enregistré : modificateurs=0x{modifiers:X}, vk=0x{virtualKey:X}");
            return true;
        }

        error = "Ce raccourci est déjà utilisé par une autre application. Choisissez-en un autre.";
        _log.Warn($"RegisterHotKey refusé : modificateurs=0x{modifiers:X}, vk=0x{virtualKey:X}");

        // §6.4 : restaurer immédiatement le raccourci précédent
        if (hadPrevious &&
            Win32.RegisterHotKey(Handle, Win32.HOTKEY_ID, previousModifiers | Win32.MOD_NOREPEAT, previousVk))
        {
            _modifiers = previousModifiers;
            _virtualKey = previousVk;
            _registered = true;
            _log.Info("Raccourci précédent restauré.");
        }
        return false;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32.WM_HOTKEY && wParam.ToInt32() == Win32.HOTKEY_ID)
        {
            handled = true;
            if (AcceptHotkey())
                HotkeyPressed?.Invoke(this, EventArgs.Empty);
        }
        else if (msg == Win32.WM_APP_ESCAPE)
        {
            handled = true;
            EscapePressed?.Invoke(this, EventArgs.Empty);
        }
        else if (msg == Win32.WM_POWERBROADCAST)
        {
            long evt = wParam.ToInt64();
            if (evt is Win32.PBT_APMRESUMEAUTOMATIC or Win32.PBT_APMRESUMESUSPEND)
                SystemResumed?.Invoke(this, EventArgs.Empty);
        }
        return IntPtr.Zero;
    }

    /// <summary>Debounce 250 ms (§6.3) : MOD_NOREPEAT bloque la répétition sur
    /// maintien, mais pas le double-appui rapide qui produirait une dictée vide.</summary>
    private bool AcceptHotkey()
    {
        long now = Environment.TickCount64;
        if (now - _lastHotkeyTicks < 250) return false;
        _lastHotkeyTicks = now;
        return true;
    }

    public void Dispose()
    {
        if (_registered)
        {
            Win32.UnregisterHotKey(Handle, Win32.HOTKEY_ID);
            _registered = false;
        }
        _source.RemoveHook(WndProc);
        _source.Dispose();
    }
}
