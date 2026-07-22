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
}
