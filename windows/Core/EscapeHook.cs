// Core/EscapeHook.cs — hook WH_KEYBOARD_LL temporaire pour Échap (§6.6).
// Installé uniquement pendant Listening/Speaking, retiré au retour à Idle.
// Contraintes : CallNextHookEx toujours appelé (jamais consommer l'événement),
// callback < 300 ms (un simple PostMessage, aucun traitement direct), et
// référence forte au délégué — sinon le GC le collecte et le hook plante.
using System.Runtime.InteropServices;
using VoxLocal.Native;
using VoxLocal.Services;

namespace VoxLocal.Core;

public sealed class EscapeHook : IDisposable
{
    private readonly Logger _log;
    private readonly IntPtr _notifyWindow;
    private IntPtr _hook;
    private Win32.LowLevelKeyboardProc? _callback;   // référence forte (§6.6)

    public EscapeHook(Logger log, IntPtr notifyWindow)
    {
        _log = log;
        _notifyWindow = notifyWindow;
    }

    public void Install()
    {
        if (_hook != IntPtr.Zero) return;
        _callback = HookCallback;
        _hook = Win32.SetWindowsHookEx(Win32.WH_KEYBOARD_LL, _callback,
            Win32.GetModuleHandle(null), 0);
        if (_hook == IntPtr.Zero)
        {
            _log.Warn($"Installation du hook Échap refusée (erreur {Marshal.GetLastWin32Error()}).");
            _callback = null;
        }
    }

    public void Uninstall()
    {
        if (_hook == IntPtr.Zero) return;
        Win32.UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
        _callback = null;
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && wParam == Win32.WM_KEYDOWN_MSG)
        {
            // Premier champ de KBDLLHOOKSTRUCT : vkCode
            int vk = Marshal.ReadInt32(lParam);
            if (vk == Win32.VK_ESCAPE)
                Win32.PostMessage(_notifyWindow, Win32.WM_APP_ESCAPE, IntPtr.Zero, IntPtr.Zero);
        }
        return Win32.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose() => Uninstall();
}
