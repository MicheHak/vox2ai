// Native/MonitorInfo.cs — EnumDisplayMonitors par P/Invoke (§7.4).
// Jamais System.Windows.Forms.Screen : le projet est WPF pur.
using System.Runtime.InteropServices;

namespace VoxLocal.Native;

internal static class MonitorInfo
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdc, ref RECT lprcMonitor, IntPtr dwData);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip,
        MonitorEnumProc lpfnEnum, IntPtr dwData);

    internal static List<RECT> GetMonitorRects()
    {
        var rects = new List<RECT>();
        // Le délégué local reste référencé pendant toute la durée de l'appel :
        // pas de risque de collecte (contrairement à un hook stocké, §6.6).
        MonitorEnumProc callback = (IntPtr h, IntPtr dc, ref RECT r, IntPtr d) =>
        {
            rects.Add(r);
            return true;
        };
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, callback, IntPtr.Zero);
        return rects;
    }

    /// <summary>Vrai si le rectangle (pixels physiques) intersecte au moins un écran (§7.4).</summary>
    internal static bool IsVisible(double left, double top, double width, double height)
    {
        foreach (var m in GetMonitorRects())
        {
            if (left < m.Right && left + width > m.Left &&
                top < m.Bottom && top + height > m.Top)
                return true;
        }
        return false;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    /// <summary>Le moniteur le plus proche si la fenêtre n'en couvre aucun — jamais
    /// <c>IntPtr.Zero</c> : une fenêtre minimisée reste rattachée à un écran.</summary>
    private const uint MonitorDefaultToNearest = 2;

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    /// <summary>
    /// Zone de travail (barre des tâches déduite, <b>pixels physiques</b>) du moniteur
    /// portant <paramref name="hwnd"/>. C'est ce que réclame le placement de l'aperçu de
    /// la pièce jointe (§7.13.9) quand le badge est désactivé : « en bas, centré sur le
    /// moniteur portant la fenêtre CIBLE » — celui où la dictée va injecter, qui n'est
    /// pas forcément l'écran principal, donc pas forcément
    /// <c>SystemParameters.WorkArea</c>. Rend <c>null</c> si Windows refuse de répondre :
    /// l'appelant retombe alors sur l'écran principal plutôt que de renoncer à l'aperçu.
    /// </summary>
    internal static RECT? WorkAreaOfWindow(IntPtr hwnd)
    {
        var moniteur = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
        if (moniteur == IntPtr.Zero) return null;

        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        return GetMonitorInfo(moniteur, ref info) ? info.rcWork : null;
    }
}
