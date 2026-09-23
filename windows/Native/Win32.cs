// Native/Win32.cs — P/Invoke centralisés (§4.1). S'étoffe au fil des lots.
using System.Runtime.InteropServices;

namespace VoxLocal.Native;

internal static class Win32
{
    // ─── Clavier / disposition ───────────────────────────────────────────────

    /// <summary>Disposition clavier du thread appelant — sert au choix du raccourci
    /// par défaut selon AZERTY/QWERTY (§6.1, Annexe B).</summary>
    [DllImport("user32.dll")]
    internal static extern IntPtr GetKeyboardLayout(uint idThread);

    // ─── Raccourci global (§6.2) ─────────────────────────────────────────────

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    internal const uint MOD_ALT = 0x0001;
    internal const uint MOD_CONTROL = 0x0002;
    internal const uint MOD_SHIFT = 0x0004;
    internal const uint MOD_WIN = 0x0008;
    internal const uint MOD_NOREPEAT = 0x4000;   // obligatoire (§6.2)

    internal const int WM_HOTKEY = 0x0312;
    internal const int HOTKEY_ID = 0xA001;

    /// <summary>§6.7, §7.13 : second raccourci global (retouche de la sélection).
    /// Un identifiant DISTINCT est indispensable — UnregisterHotKey prend
    /// l'identifiant en argument, le partager en désenregistrerait deux d'un coup.</summary>
    internal const int HOTKEY_ID_SELECTION = 0xA002;

    /// <summary>§6.7, §7.19.2 : troisième raccourci global — armement/désarmement de la
    /// dictée continue (Ctrl + é par défaut), non enregistré tant que le réglage est décoché.</summary>
    internal const int HOTKEY_ID_CONTINUOUS = 0xA003;

    /// <summary>Parent des fenêtres message-only.</summary>
    internal static readonly IntPtr HWND_MESSAGE = new(-3);

    /// <summary>Affichage lisible d'une touche (« ² », « F5 »…) pour HotkeyRecorder (§6.5).</summary>
    [DllImport("user32.dll")]
    internal static extern uint MapVirtualKey(uint uCode, uint uMapType);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern int GetKeyNameText(int lParam, [Out] char[] lpString, int cchSize);

    internal static string KeyDisplayName(uint vk)
    {
        uint scanCode = MapVirtualKey(vk, 0);   // MAPVK_VK_TO_VSC
        // CA1838 : tampon de caractères plutôt qu'un StringBuilder marshalé. GetKeyNameText
        // renvoie la longueur écrite (hors terminateur) → même résultat que sb.ToString().
        var buffer = new char[64];
        int length = GetKeyNameText((int)(scanCode << 16), buffer, buffer.Length);
        return length > 0 ? new string(buffer, 0, length) : $"0x{vk:X2}";
    }

    // ─── Hook clavier bas niveau — Échap uniquement (§6.6) ───────────────────

    internal const int WH_KEYBOARD_LL = 13;
    internal const int WM_KEYDOWN_MSG = 0x0100;
    internal const int VK_ESCAPE = 0x1B;

    /// <summary>Message applicatif posté par le hook vers la fenêtre message-only.</summary>
    internal const int WM_APP_ESCAPE = 0x8001;   // WM_APP + 1

    // ─── Double-appui sur Ctrl — palette de favoris (§7.17.1) ────────────────
    // Le relâchement et les variantes SYSTÈME sont indispensables ici, là où le hook
    // d'Échap n'a jamais eu besoin que du WM_KEYDOWN : c'est le RELÂCHEMENT qui fait le
    // tapotement, et AltGr (Ctrl gauche + Alt droit sur un clavier français) passe par
    // les messages système.

    internal const int WM_KEYUP_MSG = 0x0101;
    internal const int WM_SYSKEYDOWN_MSG = 0x0104;
    internal const int WM_SYSKEYUP_MSG = 0x0105;

    /// <summary>Un hook bas niveau rapporte le CÔTÉ de la touche, jamais le
    /// <see cref="VK_CONTROL"/> générique.</summary>
    internal const int VK_LCONTROL = 0xA2;
    internal const int VK_RCONTROL = 0xA3;

    /// <summary>Message applicatif posté par le hook Ctrl vers la fenêtre message-only.</summary>
    internal const int WM_APP_CTRLTAP = 0x8003;   // WM_APP + 3

    internal delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

    // ─── Hook souris bas niveau — Ctrl+Alt+molette uniquement (§7.16.4) ──────
    // MÊMES contraintes que le hook clavier, en PIRE : ce callback est appelé pour
    // chaque mouvement de souris du bureau, pas seulement pour les touches. Le premier
    // test doit donc être le moins cher possible (le message), et rien de lourd ne doit
    // suivre. C'est le seul endroit du projet où l'on CONSOMME l'événement — et
    // uniquement quand les deux modificateurs sont tenus.

    internal const int WH_MOUSE_LL = 14;
    internal const int WM_MOUSEWHEEL = 0x020A;

    /// <summary>Message applicatif posté par le hook souris vers la fenêtre message-only.
    /// Le <c>wParam</c> porte le delta signé de la molette.</summary>
    internal const int WM_APP_WHEEL = 0x8002;   // WM_APP + 2

    /// <summary>Décalage de <c>mouseData</c> dans <c>MSLLHOOKSTRUCT</c> : il suit un
    /// <c>POINT</c> (deux entiers). Le delta est le mot HAUT, signé.</summary>
    internal const int MSLLHOOKSTRUCT_MOUSEDATA_OFFSET = 8;

    internal delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    internal static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    internal static extern IntPtr GetModuleHandle(string? lpModuleName);

    [DllImport("user32.dll")]
    internal static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    // ─── Reprise après veille (§5.1.8, correction v1.2) ──────────────────────

    internal const int WM_POWERBROADCAST = 0x0218;
    internal const int PBT_APMRESUMEAUTOMATIC = 0x0012;
    internal const int PBT_APMRESUMESUSPEND = 0x0007;
    /// <summary>Suspension imminente (§5.1.8, correction v1.3). Livré par le même
    /// canal que les deux reprises ci-dessus — rien à enregistrer de plus.</summary>
    internal const int PBT_APMSUSPEND = 0x0004;
    internal const uint DEVICE_NOTIFY_WINDOW_HANDLE = 0x0000;

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern IntPtr RegisterSuspendResumeNotification(IntPtr hRecipient, uint flags);

    [DllImport("user32.dll")]
    internal static extern bool UnregisterSuspendResumeNotification(IntPtr handle);

    // ─── Badge : ne jamais voler le focus (§7.2) ─────────────────────────────

    internal const int GWL_EXSTYLE = -20;
    internal const int WS_EX_NOACTIVATE = 0x08000000;
    internal const int WS_EX_TOOLWINDOW = 0x00000080;

    /// <summary>§7.16.5 : la bulle de puissance se place là où le geste a lieu. En pixels
    /// PHYSIQUES — l'appelant convertit en unités WPF.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct POINT
    {
        internal int X;
        internal int Y;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    internal static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    internal static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    /// <summary>§7.2, §2-O3 : rend une surface flottante « outil non activable » — elle ne
    /// vole jamais le focus (WS_EX_NOACTIVATE) et reste hors d'Alt+Tab et de la barre des
    /// tâches (WS_EX_TOOLWINDOW). Point UNIQUE des trois `OnSourceInitialized` autrefois
    /// identiques (badge, bulle, HUD de puissance) : l'invariant le plus non négociable du
    /// produit mérite une seule source greppable. La dérogation `SetWindowActivatable` de la
    /// bulle (bascule ponctuelle de WS_EX_NOACTIVATE le temps d'une édition, §7.9.3) reste,
    /// elle, locale.</summary>
    internal static void MakeNoActivateToolWindow(IntPtr hwnd)
    {
        long ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        SetWindowLongPtr(hwnd, GWL_EXSTYLE,
            new IntPtr(ex | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW));
    }

    // ─── Fenêtre cible de l'injection (§8.6) ─────────────────────────────────

    [DllImport("user32.dll")]
    internal static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    internal static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    internal static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    internal static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    internal static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    /// <summary>§7.17.3 : poser le plateau sur l'écran QUI PORTE LE CURSEUR, en pixels
    /// physiques. Les <c>Left</c>/<c>Top</c> de WPF sont en unités indépendantes du
    /// périphérique, donc faux dès que deux écrans n'ont pas la même mise à l'échelle —
    /// ici on travaille dans les coordonnées d'`EnumDisplayMonitors`, sans conversion.</summary>
    [DllImport("user32.dll")]
    internal static extern bool MoveWindow(IntPtr hWnd, int x, int y, int width, int height, bool repaint);

    internal const int SW_RESTORE = 9;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    internal static extern int GetClassName(IntPtr hWnd, [Out] char[] lpClassName, int nMaxCount);

    /// <summary>La barre des tâches et la zone de notification ne sont pas des
    /// cibles d'injection valides (déclenchement via l'icône, §11.2).</summary>
    internal static bool IsShellWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return true;
        // CA1838 : tampon de caractères (cf. GetKeyNameText). GetClassName renvoie la longueur écrite.
        var buffer = new char[128];
        int length = GetClassName(hwnd, buffer, buffer.Length);
        if (length == 0) return false;
        var cls = new string(buffer, 0, length);
        return cls is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd"
            or "NotifyIconOverflowWindow" or "TopLevelWindowForOverflowXamlIsland"
            or "XamlExplorerHostIslandWindow" or "Progman" or "WorkerW";
    }

    /// <summary>
    /// §7.13.2 : la garde d'entrée de la retouche de sélection. Dans une console,
    /// `Ctrl+C` n'est pas « copier » mais l'interruption du processus en cours —
    /// synthétiser la frappe tuerait un build ou un serveur. La garde est
    /// STRUCTURELLE : aucune capture n'est tentée sur ces classes de fenêtre.
    ///
    /// `ConsoleWindowClass` couvre conhost (cmd, PowerShell classique) ;
    /// `CASCADIA_HOSTING_WINDOW_CLASS` couvre Windows Terminal (donc aussi le
    /// PowerShell et le WSL qui y tournent) ; `PseudoConsoleWindow` est la fenêtre
    /// cachée des pseudo-consoles, qu'on ne devrait jamais voir au premier plan.
    /// </summary>
    internal static bool IsConsoleWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;
        // CA1838 : tampon de caractères (cf. GetKeyNameText). GetClassName renvoie la longueur écrite.
        var buffer = new char[128];
        int length = GetClassName(hwnd, buffer, buffer.Length);
        if (length == 0) return false;
        return new string(buffer, 0, length) is "ConsoleWindowClass"
            or "CASCADIA_HOSTING_WINDOW_CLASS" or "PseudoConsoleWindow";
    }

    // ─── Presse-papiers : sentinelle de la capture de sélection (§7.13.3) ────

    /// <summary>Incrémenté par Windows à CHAQUE modification du presse-papiers, quel
    /// que soit le processus. C'est la seule façon de distinguer « la sélection a été
    /// copiée » de « il n'y avait rien à copier » : un Ctrl+C sur une sélection vide
    /// est un no-op silencieux qui laisse le contenu précédent en place.</summary>
    [DllImport("user32.dll")]
    internal static extern uint GetClipboardSequenceNumber();

    // ─── Écouteur de presse-papiers : la fraîcheur, zéro clic (§7.13.9) ──────

    /// <summary>Inscrit <paramref name="hWnd"/> à la chaîne des écouteurs de
    /// presse-papiers : la fenêtre reçoit alors un <see cref="WM_CLIPBOARDUPDATE"/> à
    /// CHAQUE copie de la machine, quel que soit le processus. C'est précisément parce
    /// que le réveil est aussi fréquent que le gestionnaire ne doit rien faire d'autre
    /// que relever le couple (séquence, tick) : il n'ouvre pas le presse-papiers, ne
    /// demande aucun format, ne journalise aucun contenu (§7.13.9). Toute lecture
    /// ajoutée ici invaliderait l'arbitrage de vie privée qui autorise le zéro clic.</summary>
    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool AddClipboardFormatListener(IntPtr hWnd);

    /// <summary>Retire l'inscription posée par <see cref="AddClipboardFormatListener"/>.
    /// Windows la retire aussi à la destruction de la fenêtre, mais on ne s'appuie pas
    /// dessus : le réglage §7.13.9 s'éteint sans que la fenêtre message-only meure.</summary>
    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool RemoveClipboardFormatListener(IntPtr hWnd);

    /// <summary>Le presse-papiers a changé. Ne dit RIEN de ce qu'il contient — et on ne
    /// le demande pas.</summary>
    internal const int WM_CLIPBOARDUPDATE = 0x031D;

    // ─── État des modificateurs (§8.5) ───────────────────────────────────────

    [DllImport("user32.dll")]
    internal static extern short GetAsyncKeyState(int vKey);

    internal const int VK_SHIFT = 0x10;
    internal const int VK_MENU = 0x12;     // Alt
    internal const int VK_LWIN = 0x5B;
    internal const int VK_RWIN = 0x5C;
    internal const int VK_CONTROL = 0x11;
    internal const int VK_V = 0x56;
    internal const int VK_C = 0x43;   // §7.13.3 : copie de la sélection

    internal static bool IsKeyDown(int vKey) => (GetAsyncKeyState(vKey) & 0x8000) != 0;

    // ─── SendInput (§8.5) — jamais keybd_event, obsolète ─────────────────────

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    internal const uint INPUT_KEYBOARD = 1;
    internal const uint KEYEVENTF_KEYUP = 0x0002;

    [StructLayout(LayoutKind.Sequential)]
    internal struct INPUT
    {
        public uint type;
        public InputUnion U;
    }

    [StructLayout(LayoutKind.Explicit)]
    internal struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
        [FieldOffset(0)] public HARDWAREINPUT hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct HARDWAREINPUT
    {
        public uint uMsg;
        public ushort wParamL;
        public ushort wParamH;
    }

    internal static INPUT KeyDown(ushort vk) => new()
    {
        type = INPUT_KEYBOARD,
        U = new InputUnion { ki = new KEYBDINPUT { wVk = vk } },
    };

    internal static INPUT KeyUp(ushort vk) => new()
    {
        type = INPUT_KEYBOARD,
        U = new InputUnion { ki = new KEYBDINPUT { wVk = vk, dwFlags = KEYEVENTF_KEYUP } },
    };

    // ─── Composition DWM — backdrop des fenêtres classiques (§7.10.7) ────────
    // Niveau A des règles Liquid Glass : c'est DWM qui floute le bureau derrière la
    // fenêtre. Windows 11 22621+ ; sur une version antérieure l'appel échoue
    // proprement (E_INVALIDARG) et l'appelant retombe sur un fond opaque.

    [DllImport("dwmapi.dll")]
    internal static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    internal const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    internal const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    internal const int DWMWA_SYSTEMBACKDROP_TYPE = 38;

    internal const int DWMWCP_ROUND = 2;             // coins arrondis (règle 6.4)
    internal const int DWMSBT_MAINWINDOW = 2;        // Mica — grande surface, plus épaisse
    internal const int DWMSBT_TRANSIENTWINDOW = 3;   // Acrylic — dialogue passager

    // ─── Composition — Acrylic « blur-behind » (§7.17.3, Annexe D 157) ───────
    // Pour les fenêtres SANS CADRE plein écran (le plateau des favoris), où le backdrop
    // DWM ci-dessus est accepté (S_OK) mais composé en APLAT OPAQUE, sans aucun flou —
    // mesuré à la sonde. API non documentée mais stable depuis Windows 10 1803
    // (PowerToys, Files…) ; sa lenteur connue au déplacement de la fenêtre est sans
    // objet sur une fenêtre immobile.

    [StructLayout(LayoutKind.Sequential)]
    internal struct ACCENT_POLICY
    {
        public int AccentState;
        public int AccentFlags;
        public uint GradientColor;   // AABBGGRR — alpha 0 : certains builds ne floutent pas
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct WINDOWCOMPOSITIONATTRIBDATA
    {
        public int Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    [DllImport("user32.dll")]
    internal static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WINDOWCOMPOSITIONATTRIBDATA data);

    internal const int WCA_ACCENT_POLICY = 19;
    internal const int ACCENT_ENABLE_ACRYLICBLURBEHIND = 4;

    // ─── GDI — échantillonnage du fond derrière une fenêtre (§7.10.8) ───────
    // Sert au matériau des fenêtres à couches (badge, bulles), que DWM refuse de
    // flouter. La copie est réduite (StretchBlt HALFTONE) : c'est déjà un flou de
    // boîte, et ça vaut échantillonnage basse qualité au sens de la règle 12.5.

    [DllImport("user32.dll")]
    internal static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    internal static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("gdi32.dll")]
    internal static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    internal static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int width, int height);

    [DllImport("gdi32.dll")]
    internal static extern IntPtr SelectObject(IntPtr hdc, IntPtr hObject);

    [DllImport("gdi32.dll")]
    internal static extern bool DeleteObject(IntPtr hObject);

    [DllImport("gdi32.dll")]
    internal static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    internal static extern int SetStretchBltMode(IntPtr hdc, int mode);

    [DllImport("gdi32.dll")]
    internal static extern bool StretchBlt(
        IntPtr hdcDest, int xDest, int yDest, int wDest, int hDest,
        IntPtr hdcSrc, int xSrc, int ySrc, int wSrc, int hSrc, uint rop);

    internal const int HALFTONE = 4;
    internal const uint SRCCOPY = 0x00CC0020;

    // ─── Retrait d'une fenêtre d'une capture, SANS la retirer de l'écran (§7.10.8) ──
    // C'est ce qui permet d'échantillonner le fond sous une fenêtre VISIBLE : sans
    // cela il faut l'éteindre le temps de la copie, et l'extinction se voit (Annexe
    // D 119). Windows 10 2004 (build 19041) et au-delà ; sur une version antérieure
    // l'appel rend faux et l'appelant retombe sur l'extinction.
    //
    // Mesuré sur cette machine : fenêtre affichée, un `StretchBlt` de l'écran rend
    // 100 % de ses pixels ; affinité posée, 0 % ; affinité retirée, 100 % à nouveau.

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);

    /// <summary>Bloque jusqu'à la prochaine composition DWM. ~13 ms au pire — le prix
    /// d'une garantie plutôt que d'un pari sur l'instant où l'affinité prend effet.</summary>
    [DllImport("dwmapi.dll")]
    internal static extern int DwmFlush();

    internal const uint WDA_NONE = 0x00;
    internal const uint WDA_EXCLUDEFROMCAPTURE = 0x11;
}
