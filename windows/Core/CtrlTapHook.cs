// Core/CtrlTapHook.cs — hook WH_KEYBOARD_LL pour le double-appui sur Ctrl (§7.17.1).
//
// Les trois règles des hooks du dépôt (cf. EscapeHook, WheelHook) :
//   1. référence FORTE au délégué — sinon le GC le collecte et le hook plante ;
//   2. rien d'autre qu'un PostMessage dans le callback ;
//   3. `CallNextHookEx` TOUJOURS.
//
// Et ici la troisième n'est pas une politesse : ce hook voit passer CHAQUE frappe du
// bureau, Ctrl compris. Consommer quoi que ce soit reviendrait à casser Ctrl+C dans
// toutes les applications de la machine. Contrairement à WheelHook (§7.16.4), qui avale
// délibérément la molette pendant un réglage, celui-ci n'avale RIEN, jamais — il observe
// et poste un message. C'est ce qui rend le geste sans effet de bord : le Ctrl part quand
// même à l'application dessous, où il ne fait rien de son côté.
//
// Le travail par frappe est celui d'un `switch` sur le message et d'un appel à
// CtrlTap.Feed : quelques comparaisons d'entiers, aucune allocation.
using System.Runtime.InteropServices;
using VoxLocal.Native;
using VoxLocal.Services;

namespace VoxLocal.Core;

public sealed class CtrlTapHook : IDisposable
{
    private readonly Logger _log;
    private readonly IntPtr _notifyWindow;
    private readonly Func<bool> _isEnabled;
    private IntPtr _hook;
    private Win32.LowLevelKeyboardProc? _callback;   // référence forte
    private CtrlTapState _state;

    /// <param name="isEnabled">Relu à chaque frappe plutôt que câblé à l'installation :
    /// décocher le réglage doit couper le geste immédiatement, sans réinstaller le hook
    /// ni faire remonter un rappel depuis les Paramètres.</param>
    public CtrlTapHook(Logger log, IntPtr notifyWindow, Func<bool> isEnabled)
    {
        _log = log;
        _notifyWindow = notifyWindow;
        _isEnabled = isEnabled;
    }

    public bool IsInstalled => _hook != IntPtr.Zero;

    public void Install()
    {
        if (_hook != IntPtr.Zero) return;
        _callback = HookCallback;
        _hook = Win32.SetWindowsHookEx(Win32.WH_KEYBOARD_LL, _callback,
            Win32.GetModuleHandle(null), 0);
        if (_hook == IntPtr.Zero)
        {
            _log.Warn($"§7.17 : installation du hook Ctrl refusée (erreur {Marshal.GetLastWin32Error()}).");
            _callback = null;
            return;
        }
        _log.Info("§7.17 : hook du double-appui sur Ctrl installé (n'intercepte rien).");
    }

    public void Uninstall()
    {
        if (_hook == IntPtr.Zero) return;
        Win32.UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
        _callback = null;
        _state = default;
        _log.Info("§7.17 : hook du double-appui sur Ctrl retiré.");
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            int message = wParam.ToInt32();
            bool isKeyUp = message is Win32.WM_KEYUP_MSG or Win32.WM_SYSKEYUP_MSG;
            bool isKeyDown = message is Win32.WM_KEYDOWN_MSG or Win32.WM_SYSKEYDOWN_MSG;

            if (isKeyUp || isKeyDown)
            {
                if (!_isEnabled())
                {
                    // Réglage décoché : on oublie la séquence en cours, sinon un appui
                    // d'avant la coupure ferait paire avec le premier appui d'après.
                    _state = default;
                }
                else
                {
                    int vk = Marshal.ReadInt32(lParam);   // premier champ de KBDLLHOOKSTRUCT
                    var (state, triggered) = CtrlTap.Feed(_state, vk, isKeyUp, Environment.TickCount64);
                    _state = state;
                    if (triggered)
                        Win32.PostMessage(_notifyWindow, Win32.WM_APP_CTRLTAP, IntPtr.Zero, IntPtr.Zero);
                }
            }
        }
        // JAMAIS de valeur non nulle ici : cf. l'en-tête du fichier.
        return Win32.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose() => Uninstall();
}
