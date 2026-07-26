// UI/Glass/BackdropSampler.cs — échantillonnage du fond (§7.10.8).
// C'est la pièce qui rend le matériau CRÉDIBLE : sans image de ce qu'il y a derrière,
// une surface translucide n'est qu'un aplat pâle, et une surface opaque n'est qu'une
// carte blanche à coins arrondis. Le badge et les bulles sont des fenêtres à couches,
// que DWM refuse de flouter (voir WindowBackdrop) : on échantillonne donc nous-mêmes.
//
// Confidentialité (§1.1) — la promesse de VoxLocal porte sur la voix et le texte :
// rien ne sort de la machine, rien n'est écrit sur disque. Cette copie respecte
// exactement la même règle : elle vit en mémoire, le temps d'un affichage, n'est
// jamais persistée ni transmise, et se limite au rectangle couvert par la fenêtre.
//
// Coût : StretchBlt vers 1/6 de la taille, puis flou de boîte et saturation sur
// l'image réduite (~2 000 pixels pour une bulle) — de l'ordre de la milliseconde.
// La réduction EST le flou (règle 12.5 : échantillonnage basse qualité, invisible
// sous 14 px de flou) ; le rayon effectif après remise à l'échelle bilinéaire
// tombe dans la fourchette 12-18 px de la règle 2.2.
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VoxLocal.Native;

namespace VoxLocal.UI.Glass;

/// <summary>Instantané figé de ce qui se trouve derrière une surface.</summary>
internal sealed class BackdropCapture
{
    internal BackdropCapture(ImageSource image, Rect viewport, Size surface, double luminance)
    {
        Image = image;
        Viewport = viewport;
        Surface = surface;
        Luminance = luminance;
    }

    internal ImageSource Image { get; }

    /// <summary>Taille de la surface AU MOMENT de la capture. Le badge grandit à
    /// chaque mot pendant une dictée : sans cette référence, l'image reste plaquée à
    /// son ancienne largeur et, au-delà, plus rien n'est peint — une arête verticale
    /// nette traverse la capsule (constatée à l'écran).</summary>
    internal Size Surface { get; }

    /// <summary>Rectangle couvert par l'image, dans les coordonnées de la surface.
    /// Déborde de la surface (voir Bleed) : la réfraction de bord agrandit l'image
    /// et a besoin de matière au-delà des bords.</summary>
    internal Rect Viewport { get; }

    /// <summary>Luminance moyenne 0..1 — pilote l'ombre adaptative (règle 2.5) et
    /// le renforcement du voile quand le fond est chargé (règle 11.1).</summary>
    internal double Luminance { get; }
}

internal static class BackdropSampler
{
    /// <summary>Facteur de réduction. 6 donne un flou perçu d'environ 14 px une fois
    /// l'image ré-étirée — au cœur de la fourchette 12-18 px (règle 2.2).</summary>
    private const int Divisor = 6;

    /// <summary>Saturation : +70 % (règle 2.2, « c'est ce qui donne l'impression de
    /// verre plutôt que de brouillard »).</summary>
    private const double Saturation = 1.70;

    /// <summary>Débordement échantillonné autour de la surface, en pixels réduits :
    /// la réfraction de bord agrandit l'image, il lui faut de la matière au-delà.</summary>
    private const int Bleed = 6;

    /// <summary>
    /// Capture ce qui se trouve derrière <paramref name="surface"/>. La fenêtre doit
    /// être affichée mais TRANSPARENTE (opacité 0) au moment de l'appel : une fenêtre
    /// à couches entièrement transparente ne contribue pas à l'écran, la copie est
    /// donc propre — pas de boucle de rétroaction, et aucun clignotement.
    /// </summary>
    internal static BackdropCapture? Capture(FrameworkElement surface)
    {
        if (!GlassEnvironment.AllowMaterial) return null;
        if (surface.ActualWidth < 1 || surface.ActualHeight < 1) return null;
        if (PresentationSource.FromVisual(surface) is null) return null;

        try
        {
            // PointToScreen rend des pixels physiques : le calcul reste juste quelle
            // que soit la mise à l'échelle de l'écran (§7.7).
            var topLeft = surface.PointToScreen(new Point(0, 0));
            var bottomRight = surface.PointToScreen(new Point(surface.ActualWidth, surface.ActualHeight));

            int w = (int)Math.Round(bottomRight.X - topLeft.X);
            int h = (int)Math.Round(bottomRight.Y - topLeft.Y);
            if (w < 2 || h < 2 || w > 4096 || h > 4096) return null;

            int sw = Math.Max(2, w / Divisor) + 2 * Bleed;
            int sh = Math.Max(2, h / Divisor) + 2 * Bleed;

            // Le débordement est exprimé en pixels réduits → converti à l'échelle source.
            int bleedX = Bleed * Divisor;
            int bleedY = Bleed * Divisor;

            var pixels = Grab(
                (int)Math.Round(topLeft.X) - bleedX, (int)Math.Round(topLeft.Y) - bleedY,
                w + 2 * bleedX, h + 2 * bleedY, sw, sh);
            if (pixels is null) return null;

            BoxBlur(pixels, sw, sh);
            BoxBlur(pixels, sw, sh);
            double luminance = Saturate(pixels);

            var image = BitmapSource.Create(sw, sh, 96, 96, PixelFormats.Bgra32, null, pixels, sw * 4);
            image.Freeze();

            // Débordement ramené en unités de la surface (et non en pixels écran).
            double overscanX = bleedX * surface.ActualWidth / w;
            double overscanY = bleedY * surface.ActualHeight / h;
            var viewport = new Rect(
                -overscanX, -overscanY,
                surface.ActualWidth + 2 * overscanX, surface.ActualHeight + 2 * overscanY);

            return new BackdropCapture(image, viewport,
                new Size(surface.ActualWidth, surface.ActualHeight), luminance);
        }
        catch (Exception)
        {
            // §13 : un matériau qui ne peut pas s'échantillonner retombe sur le mode
            // dégradé (fond dépoli opaque) — jamais d'exception remontée à l'UI.
            return null;
        }
    }

    /// <summary>Copie réduite de l'écran via GDI. La réduction HALFTONE moyenne les
    /// pixels sources : c'est déjà un premier flou, gratuit.</summary>
    private static byte[]? Grab(int x, int y, int w, int h, int sw, int sh)
    {
        IntPtr screen = IntPtr.Zero, mem = IntPtr.Zero, bitmap = IntPtr.Zero, previous = IntPtr.Zero;
        try
        {
            screen = Win32.GetDC(IntPtr.Zero);
            if (screen == IntPtr.Zero) return null;

            mem = Win32.CreateCompatibleDC(screen);
            bitmap = Win32.CreateCompatibleBitmap(screen, sw, sh);
            if (mem == IntPtr.Zero || bitmap == IntPtr.Zero) return null;

            previous = Win32.SelectObject(mem, bitmap);
            Win32.SetStretchBltMode(mem, Win32.HALFTONE);
            if (!Win32.StretchBlt(mem, 0, 0, sw, sh, screen, x, y, w, h, Win32.SRCCOPY)) return null;

            var source = Imaging.CreateBitmapSourceFromHBitmap(
                bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());

            var converted = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            var buffer = new byte[sw * sh * 4];
            converted.CopyPixels(buffer, sw * 4, 0);
            return buffer;
        }
        finally
        {
            if (previous != IntPtr.Zero) Win32.SelectObject(mem, previous);
            if (bitmap != IntPtr.Zero) Win32.DeleteObject(bitmap);
            if (mem != IntPtr.Zero) Win32.DeleteDC(mem);
            if (screen != IntPtr.Zero) Win32.ReleaseDC(IntPtr.Zero, screen);
        }
    }

    /// <summary>Flou de boîte 3×3 séparé, en place. Sur une image réduite de quelques
    /// milliers de pixels, deux passes coûtent moins qu'une allocation d'effet WPF.</summary>
    private static void BoxBlur(byte[] p, int w, int h)
    {
        var tmp = new byte[p.Length];
        Array.Copy(p, tmp, p.Length);

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                int x0 = Math.Max(0, x - 1), x1 = Math.Min(w - 1, x + 1);
                for (int c = 0; c < 3; c++)
                {
                    p[i + c] = (byte)((tmp[(y * w + x0) * 4 + c] + tmp[i + c] + tmp[(y * w + x1) * 4 + c]) / 3);
                }
            }
        }

        Array.Copy(p, tmp, p.Length);
        for (int y = 0; y < h; y++)
        {
            int y0 = Math.Max(0, y - 1), y1 = Math.Min(h - 1, y + 1);
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                for (int c = 0; c < 3; c++)
                {
                    p[i + c] = (byte)((tmp[(y0 * w + x) * 4 + c] + tmp[i + c] + tmp[(y1 * w + x) * 4 + c]) / 3);
                }
            }
        }
    }

    /// <summary>Rehausse la saturation, force l'alpha (GDI rend un alpha nul) et
    /// retourne la luminance moyenne.</summary>
    private static double Saturate(byte[] p)
    {
        double total = 0;
        for (int i = 0; i < p.Length; i += 4)
        {
            double b = p[i], g = p[i + 1], r = p[i + 2];
            double luma = 0.2126 * r + 0.7152 * g + 0.0722 * b;

            p[i] = Clamp(luma + (b - luma) * Saturation);
            p[i + 1] = Clamp(luma + (g - luma) * Saturation);
            p[i + 2] = Clamp(luma + (r - luma) * Saturation);
            p[i + 3] = 0xFF;

            total += luma;
        }
        return total / (p.Length / 4) / 255.0;
    }

    private static byte Clamp(double value) => (byte)(value < 0 ? 0 : value > 255 ? 255 : value);
}
