// UI/TrayIconFactory.cs — icônes d'état générées à l'exécution (§11.1, précision v1.2).
// System.Drawing (fourni transitivement par H.NotifyIcon.Wpf) plutôt que WPF :
// le convertisseur IconSource de H.NotifyIcon 2.1.3 n'accepte que les images
// adossées à une URI et rejette RenderTargetBitmap (NotImplementedException).
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using VoxLocal.Core;

namespace VoxLocal.UI;

internal static class TrayIconFactory
{
    // 7 icônes au maximum, conservées pour toute la vie du processus :
    // les HICON sous-jacents ne sont volontairement jamais détruits.
    private static readonly Dictionary<AppState, Icon> Cache = new();
    private static readonly object Gate = new();

    public static Icon For(AppState state)
    {
        lock (Gate)
        {
            if (Cache.TryGetValue(state, out var cached))
                return cached;

            var color = state switch
            {
                AppState.Loading => Color.FromArgb(0x3B, 0x82, 0xF6),      // bleu
                AppState.Idle => Color.FromArgb(0x9C, 0xA3, 0xAF),         // gris
                AppState.Listening => Color.FromArgb(0xF5, 0x9E, 0x0B),    // ambre
                AppState.Speaking => Color.FromArgb(0xEF, 0x44, 0x44),     // rouge
                AppState.Processing => Color.FromArgb(0x3B, 0x82, 0xF6),   // bleu
                AppState.Injecting => Color.FromArgb(0x22, 0xC5, 0x5E),    // vert
                AppState.Error => Color.FromArgb(0x99, 0x1B, 0x1B),        // rouge sombre
                _ => Color.Gray,
            };

            using var bitmap = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using var brush = new SolidBrush(color);
                g.FillEllipse(brush, 3, 3, 26, 26);
                using var highlight = new SolidBrush(Color.FromArgb(70, 255, 255, 255));
                g.FillEllipse(highlight, 8, 8, 8, 8);
            }

            var icon = Icon.FromHandle(bitmap.GetHicon());
            Cache[state] = icon;
            return icon;
        }
    }
}
