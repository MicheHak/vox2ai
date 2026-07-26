// UI/Glass/ConicWheel.cs — dégradé CONIQUE (§7.11.4).
//
// C'est la brique qui manquait à l'aura. Le halo de Gemini n'est pas un dégradé
// radial avec un point chaud : c'est une roue de couleurs qui fait le tour complet
// de l'élément et TOURNE. En CSS, une ligne suffit :
//
//     background: conic-gradient(from 0deg, #ff7a3d, #f0447a, #7c5cff, …);
//     animation: spin 9s linear infinite;
//
// WPF n'a que LinearGradientBrush et RadialGradientBrush — aucun équivalent conique,
// et aucun moyen d'en composer un avec des dégradés linéaires sans empiler des
// dizaines de secteurs. La roue est donc **peinte une fois en pixels**, mise en cache
// par palette, puis posée en ImageBrush qu'il suffit de faire tourner
// (RelativeTransform) : le coût par image tombe à une matrice de rotation.
//
// Deux propriétés du dégradé conique valent d'être rappelées, parce qu'elles rendent
// l'approche viable :
//   • la teinte ne dépend QUE de l'angle, pas du rayon — une roue de 128 px étirée
//     sur une capsule de 250 × 90 garde exactement la même distribution de couleurs ;
//   • le centre est une singularité (toutes les teintes s'y rejoignent) — sans
//     importance ici, il est toujours couvert par le verre.
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VoxLocal.UI.Glass;

internal static class ConicWheel
{
    /// <summary>Côté de la roue en pixels. 128 suffit : elle est agrandie en
    /// bilinéaire (BitmapScalingMode.LowQuality sur AuraLayer), ce qui adoucit le
    /// dégradé au lieu de le pixelliser — le même tour de main que BackdropSampler.</summary>
    private const int Size = 128;

    private static readonly Dictionary<string, ImageSource> Cache = new();

    /// <summary>Roue figée pour une palette donnée. La palette est bouclée
    /// (dernière → première) : sans cela, une couture nette traverse le halo.</summary>
    internal static ImageSource Get(Color[] palette)
    {
        if (palette.Length == 0) palette = new[] { Colors.White };

        string key = string.Join('-', palette.Select(c => c.ToString()));
        if (Cache.TryGetValue(key, out var cached)) return cached;

        var wheel = Build(palette);
        Cache[key] = wheel;
        return wheel;
    }

    private static ImageSource Build(Color[] palette)
    {
        var bitmap = new WriteableBitmap(Size, Size, 96, 96, PixelFormats.Pbgra32, null);
        var pixels = new int[Size * Size];

        int n = palette.Length;
        const double center = (Size - 1) / 2.0;
        const double TwoPi = Math.PI * 2;

        for (int y = 0; y < Size; y++)
        {
            double dy = y - center;
            for (int x = 0; x < Size; x++)
            {
                double dx = x - center;

                // Angle ramené dans [0,1[ puis étalé sur la palette bouclée.
                double t = (Math.Atan2(dy, dx) + Math.PI) / TwoPi * n;
                int i = (int)t;
                if (i >= n) i = n - 1;
                double f = t - i;

                var a = palette[i];
                var b = palette[(i + 1) % n];

                // Pbgra32 : les composantes sont prémultipliées par l'alpha. Ici
                // l'alpha vaut 255, la prémultiplication est donc l'identité.
                int r = (int)(a.R + (b.R - a.R) * f);
                int g = (int)(a.G + (b.G - a.G) * f);
                int bl = (int)(a.B + (b.B - a.B) * f);
                pixels[y * Size + x] = unchecked((int)0xFF000000) | (r << 16) | (g << 8) | bl;
            }
        }

        bitmap.WritePixels(new System.Windows.Int32Rect(0, 0, Size, Size), pixels, Size * 4, 0);
        bitmap.Freeze();
        return bitmap;
    }
}
