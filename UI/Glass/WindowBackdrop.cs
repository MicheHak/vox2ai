// UI/Glass/WindowBackdrop.cs — niveau A des règles Liquid Glass (§7.10.7).
// Les fenêtres classiques (Paramètres, téléchargement du modèle) peuvent, elles,
// obtenir un VRAI matériau : DWM floute le bureau derrière elles. C'est le seul
// endroit de l'application où le flou est réel — le badge et les bulles sont des
// fenêtres à couches, que DWM refuse de flouter (voir GlassSurface).
//
// Précaution structurante : le fond WPF n'est rendu transparent QUE si DWM a accepté
// l'attribut. Sinon la fenêtre serait un trou transparent inutilisable (Windows 10,
// RDP, transparence désactivée) — règle 11.7 : le mode dégradé doit être beau.
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using VoxLocal.Native;

namespace VoxLocal.UI.Glass;

internal static class WindowBackdrop
{
    internal enum Kind
    {
        /// <summary>Mica — grande surface, matériau épais, adapté aux fenêtres qui durent (règle 3.1).</summary>
        Window = Win32.DWMSBT_MAINWINDOW,

        /// <summary>Acrylic — dialogue passager, plus transparent et plus dynamique.</summary>
        Transient = Win32.DWMSBT_TRANSIENTWINDOW,
    }

    /// <summary>
    /// À appeler depuis OnSourceInitialized. Retourne vrai si le backdrop est actif ;
    /// l'appelant peint alors un simple scrim, sinon une surface opaque.
    /// </summary>
    internal static bool TryApply(Window window, Kind kind)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return false;

        // La barre de titre reste dessinée par Windows : elle doit suivre le thème,
        // qu'il y ait backdrop ou non.
        int dark = GlassEnvironment.IsDark ? 1 : 0;
        _ = Win32.DwmSetWindowAttribute(hwnd, Win32.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));

        if (!GlassEnvironment.AllowMaterial) return false;

        int corner = Win32.DWMWCP_ROUND;
        _ = Win32.DwmSetWindowAttribute(hwnd, Win32.DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));

        int backdrop = (int)kind;
        if (Win32.DwmSetWindowAttribute(hwnd, Win32.DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, sizeof(int)) != 0)
            return false;

        // Sans ces deux lignes, le fond opaque de WPF recouvre le matériau de DWM.
        if (PresentationSource.FromVisual(window) is HwndSource source && source.CompositionTarget is { } target)
            target.BackgroundColor = Colors.Transparent;
        window.Background = Brushes.Transparent;
        return true;
    }
}
