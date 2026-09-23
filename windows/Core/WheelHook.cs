// Core/WheelHook.cs — hook WH_MOUSE_LL pour Ctrl+Alt+molette (§7.16.4).
//
// POURQUOI UN HOOK GLOBAL. La molette n'atteint que les fenêtres de VoxLocal, donc le geste
// du lot 22 ne vivait qu'au survol d'une bulle ou du badge — c'est-à-dire presque jamais,
// puisque le badge est masqué au repos et qu'une bulle n'existe que si une dictée en a
// produit une. Demande utilisateur du 28/07 : le réglage doit valoir partout.
//
// TROIS RÈGLES, les mêmes qu'EscapeHook plus une :
//   1. référence FORTE au délégué — sinon le GC le collecte et le hook plante ;
//   2. rien d'autre qu'un PostMessage dans le callback ;
//   3. et celle qui est propre à ce hook-ci : il est appelé pour CHAQUE mouvement de
//      souris du bureau, pas seulement pour les touches. Le premier test doit donc être le
//      moins cher possible, et tout ce qui coûte vient après lui.
//
// C'EST LE SEUL ENDROIT DU PROJET QUI CONSOMME UNE ENTRÉE. Un hook qui avale la molette
// confisque un geste à TOUTES les applications, en permanence. D'où le choix de
// Ctrl+Alt (Ctrl+molette seul est le zoom dans à peu près tout — navigateurs, éditeurs,
// Explorateur, lecteurs PDF), et d'où la consommation conditionnée à `isEnabled` : quand
// la retouche IA n'est pas configurée, ou que l'utilisateur a coupé le geste, l'événement
// repart intact vers l'application dessous.
using System.Runtime.InteropServices;
using VoxLocal.Native;
using VoxLocal.Services;

namespace VoxLocal.Core;

public sealed class WheelHook : IDisposable
{
    private readonly Logger _log;
    private readonly IntPtr _notifyWindow;
    private readonly Func<bool> _isEnabled;
    private IntPtr _hook;
    private Win32.LowLevelMouseProc? _callback;   // référence forte

    /// <param name="isEnabled">Évalué UNIQUEMENT après qu'on sait qu'il s'agit d'une
    /// molette avec les deux modificateurs tenus — donc quelques fois par seconde au pire,
    /// jamais à la cadence des mouvements de souris.</param>
    public WheelHook(Logger log, IntPtr notifyWindow, Func<bool> isEnabled)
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
        _hook = Win32.SetWindowsHookEx(Win32.WH_MOUSE_LL, _callback,
            Win32.GetModuleHandle(null), 0);
        if (_hook == IntPtr.Zero)
        {
            _log.Warn($"§7.16 : installation du hook molette refusée (erreur {Marshal.GetLastWin32Error()}).");
            _callback = null;
            return;
        }
        _log.Info("§7.16 : hook molette installé (Ctrl+Alt+molette, global).");
    }

    public void Uninstall()
    {
        if (_hook == IntPtr.Zero) return;
        Win32.UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
        _callback = null;
        _log.Info("§7.16 : hook molette retiré.");
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        // Le test le MOINS cher en premier : sur un bureau actif, l'écrasante majorité des
        // appels sont des WM_MOUSEMOVE et doivent ressortir en deux comparaisons.
        if (nCode >= 0 && wParam.ToInt32() == Win32.WM_MOUSEWHEEL
            && Win32.IsKeyDown(Win32.VK_CONTROL) && Win32.IsKeyDown(Win32.VK_MENU)
            && _isEnabled())
        {
            int mouseData = Marshal.ReadInt32(lParam, Win32.MSLLHOOKSTRUCT_MOUSEDATA_OFFSET);
            int delta = (short)(mouseData >> 16);   // mot HAUT, signé
            Win32.PostMessage(_notifyWindow, Win32.WM_APP_WHEEL, new IntPtr(delta), IntPtr.Zero);
            // CONSOMMÉ : sans cela l'application dessous recevrait aussi la molette et
            // ferait défiler ou zoomer pendant qu'on règle la puissance.
            return new IntPtr(1);
        }
        return Win32.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose() => Uninstall();
}
