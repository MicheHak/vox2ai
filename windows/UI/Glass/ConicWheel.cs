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
//   • la teinte ne dépend QUE de l'angle, pas du rayon — une roue de 256 px étirée
//     sur une capsule de 250 × 90 garde exactement la même distribution de couleurs,
//     et l'AGRANDIR autour de son centre ne la change pas non plus (c'est ce qui rend
//     la correction de couverture d'AuraLayer.ConicBrush gratuite) ;
//   • le centre est une singularité (toutes les teintes s'y rejoignent) — sans
//     importance ici, il est toujours couvert par le verre.
//
// § Interpolation en OKLab (§7.11.4, Annexe D 137)
// -----------------------------------------------
// La première version mélangeait les teintes composante par composante en sRGB, sur
// des valeurs encodées en gamma. La moyenne de deux couleurs y est donc plus SOMBRE
// que la moyenne perceptuelle de ces couleurs, et le creux se creuse d'autant plus que
// les deux teintes sont éloignées — ce qui est le cas ici, la palette traversant tout
// le spectre en cinq arrêts de 72°.
//
// Mesuré sur la palette livrée (clarté CIE L* du milieu de secteur, comparée à la
// moyenne des deux bornes) :
//
//     #2EA6FF → #2FD9A0  bleu   → vert     creux 0,7 L*
//     #7C5CFF → #2EA6FF  violet → bleu     creux 1,4 L*
//     #FFB03D → #F0447A  orange → rose     creux 1,6 L*
//     #F0447A → #7C5CFF  rose   → violet   creux 2,5 L*
//     #2FD9A0 → #FFB03D  vert   → orange   creux 3,4 L*   ← le pire
//
// Le dernier est de loin le plus visible : les deux bornes ont EXACTEMENT la même
// clarté (77,7 L* toutes les deux), et le milieu tombe pourtant à 74,3 — un creux
// #97C46E, olive terne, là où l'œil attend une transition de clarté constante. En
// OKLab le même milieu vaut 77,7, soit un creux nul, et la couleur devient #B7C877.
// Sur les cinq secteurs, le creux passe de 1,9 L* en moyenne à zéro.
//
// Ce qui NE change pas, et qu'il ne faut pas prétendre : la chroma. Elle est du même
// ordre dans les deux espaces, parfois même légèrement inférieure en OKLab (0,107
// contre 0,124 sur le secteur vert → orange). Le gain est un gain de CLARTÉ — des
// secteurs qui ne se creusent plus en leur milieu — pas un gain de saturation.
//
// Le coût est nul au rendu : la conversion (deux passages de gamma et une racine
// cubique par composante) ne tourne que sur une TABLE de 1024 entrées, construite une
// fois par palette ; le remplissage des 65 536 pixels n'est plus qu'un Atan2 et une
// lecture de table.
//
// Le paramètre de mélange passe en plus par un lissage cubique (smoothstep). Une
// interpolation linéaire est continue mais sa DÉRIVÉE ne l'est pas : à chaque arrêt de
// palette la pente change d'un coup, et l'œil lit cette cassure comme une bande de
// Mach — un liseré fantôme, tous les 72° avec cinq teintes. Le lissage annule la
// dérivée aux arrêts et les bandes disparaissent.
using System.Globalization;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace VoxLocal.UI.Glass;

internal static class ConicWheel
{
    /// <summary>Côté de la roue en pixels. Elle est agrandie en bilinéaire
    /// (BitmapScalingMode.LowQuality sur les passes d'AuraLayer), ce qui adoucit le
    /// dégradé au lieu de le pixelliser — le même tour de main que BackdropSampler.
    /// 256 et non 128 depuis que le contour NET ne passe plus par un flou de 13 unités
    /// qui masquait tout : sur la passe nette, 128 px étirés sur ~330 laissaient voir
    /// l'escalier de l'interpolation dans les coins.</summary>
    private const int Size = 256;

    /// <summary>Entrées de la table angle → couleur. 1024 pour 360°, soit 0,35° par
    /// entrée : très en dessous de ce qu'un pixel de la roue peut distinguer.</summary>
    private const int Steps = 1024;

    private static readonly Dictionary<string, ImageSource> Cache = new();

    /// <summary>Roue figée pour une palette donnée. La palette est bouclée
    /// (dernière → première) : sans cela, une couture nette traverse le halo.</summary>
    internal static ImageSource Get(Color[] palette)
    {
        if (palette.Length == 0) palette = new[] { Colors.White };

        string key = string.Join('-', palette.Select(c => c.ToString(CultureInfo.InvariantCulture)));
        if (Cache.TryGetValue(key, out var cached)) return cached;

        var wheel = Build(palette);
        Cache[key] = wheel;
        return wheel;
    }

    private static WriteableBitmap Build(Color[] palette)
    {
        int[] ramp = BuildRamp(palette);

        var bitmap = new WriteableBitmap(Size, Size, 96, 96, PixelFormats.Pbgra32, null);
        var pixels = new int[Size * Size];

        const double center = (Size - 1) / 2.0;
        const double TwoPi = Math.PI * 2;

        for (int y = 0; y < Size; y++)
        {
            double dy = y - center;
            for (int x = 0; x < Size; x++)
            {
                double dx = x - center;

                // Angle ramené dans [0,1[ puis lu dans la table. Même origine et même
                // sens qu'avant (atan2 + π) : les phases de rotation d'AuraLayer, elles,
                // ne bougent pas.
                int i = (int)((Math.Atan2(dy, dx) + Math.PI) / TwoPi * Steps);
                if (i < 0) i = 0;
                else if (i >= Steps) i = Steps - 1;

                pixels[y * Size + x] = ramp[i];
            }
        }

        bitmap.WritePixels(new System.Windows.Int32Rect(0, 0, Size, Size), pixels, Size * 4, 0);
        bitmap.Freeze();
        return bitmap;
    }

    /// <summary>Table angle → couleur, mélangée en OKLab. Tout le coût de la roue est
    /// ici : 1024 conversions au lieu de 65 536.</summary>
    private static int[] BuildRamp(Color[] palette)
    {
        int n = palette.Length;

        // Les teintes de la palette, converties une seule fois.
        var lab = new (double L, double A, double B)[n];
        for (int i = 0; i < n; i++) lab[i] = ToOklab(palette[i]);

        var ramp = new int[Steps];
        for (int s = 0; s < Steps; s++)
        {
            double t = (double)s / Steps * n;
            int i = (int)t;
            if (i >= n) i = n - 1;

            // Lissage cubique : la pente s'annule aux arrêts, donc plus de bande de Mach.
            double f = t - i;
            f = f * f * (3 - 2 * f);

            var a = lab[i];
            var b = lab[(i + 1) % n];

            // Pbgra32 : composantes prémultipliées par l'alpha. L'alpha vaut 255 sur
            // toute la roue — c'est la géométrie et les PushOpacity d'AuraLayer qui
            // portent la transparence — donc la prémultiplication est l'identité.
            ramp[s] = unchecked((int)0xFF000000) | FromOklab(
                a.L + (b.L - a.L) * f,
                a.A + (b.A - a.A) * f,
                a.B + (b.B - a.B) * f);
        }
        return ramp;
    }

    // ─── OKLab (Björn Ottosson, 2020) ────────────────────────────────────────
    // Choisi plutôt que CIELab parce qu'il ne souffre pas de la dérive de teinte du
    // bleu — un bleu→blanc y reste bleu au lieu de virer au violet, et la palette en
    // contient deux.

    private static (double L, double A, double B) ToOklab(Color color)
    {
        double r = ToLinear(color.R / 255.0);
        double g = ToLinear(color.G / 255.0);
        double b = ToLinear(color.B / 255.0);

        double l = Math.Cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b);
        double m = Math.Cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b);
        double s = Math.Cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);

        return (0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s,
                1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s,
                0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s);
    }

    /// <summary>
    /// Retour en sRGB, empaqueté en 0x00RRGGBB, avec RÉDUCTION DE CHROMA si le mélange
    /// sort de la gamme.
    ///
    /// Le triangle sRGB n'est pas convexe dans OKLab : le segment droit entre deux
    /// teintes pourtant toutes deux affichables peut en sortir. C'est exactement le cas
    /// du secteur vert #2FD9A0 → orange #FFB03D, qui passe par des jaune-vert très
    /// saturés inatteignables en sRGB.
    ///
    /// Borner alors composante par composante — le réflexe, et ce que faisait la
    /// première version de ce fichier — RUINE le bénéfice d'OKLab : le bornage change la
    /// clarté. Mesuré par AuraGeometryTests, la roue retombait à L = 0,778 sur un
    /// secteur dont les deux bornes valent 0,789 et 0,815, soit le creux même qu'on
    /// venait de corriger, réintroduit par le dernier maillon.
    ///
    /// La parade est celle de CSS Color 4 : on garde L, on garde la TEINTE, et on
    /// réduit la CHROMA jusqu'à rentrer dans la gamme. À chroma nulle la couleur est un
    /// gris de clarté L, toujours affichable — la recherche converge donc toujours.
    /// Dix-huit dichotomies sur 1024 entrées, une fois par palette : invisible.
    /// </summary>
    private static int FromOklab(double L, double A, double B)
    {
        if (TryLinear(L, A, B, out double r, out double g, out double b))
            return Pack(r, g, b);

        double lo = 0, hi = 1;
        for (int i = 0; i < 18; i++)
        {
            double mid = (lo + hi) / 2;
            if (TryLinear(L, A * mid, B * mid, out _, out _, out _)) lo = mid;
            else hi = mid;
        }

        TryLinear(L, A * lo, B * lo, out r, out g, out b);
        return Pack(r, g, b);
    }

    /// <summary>OKLab → sRGB linéaire. Faux si la couleur sort de la gamme.</summary>
    private static bool TryLinear(double L, double A, double B,
        out double r, out double g, out double b)
    {
        double l = L + 0.3963377774 * A + 0.2158037573 * B;
        double m = L - 0.1055613458 * A - 0.0638541728 * B;
        double s = L - 0.0894841775 * A - 1.2914855480 * B;

        l = l * l * l;
        m = m * m * m;
        s = s * s * s;

        r = 4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s;
        g = -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s;
        b = -0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s;

        // Une demi-marche de quantification 8 bits de tolérance : inutile de réduire la
        // chroma pour un dépassement qui disparaîtra à l'arrondi.
        const double Slack = 1.0 / 512;
        return r >= -Slack && r <= 1 + Slack
            && g >= -Slack && g <= 1 + Slack
            && b >= -Slack && b <= 1 + Slack;
    }

    private static int Pack(double r, double g, double b)
        => (Byte(FromLinear(r)) << 16) | (Byte(FromLinear(g)) << 8) | Byte(FromLinear(b));

    private static double ToLinear(double c)
        => c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);

    private static double FromLinear(double c)
        => c <= 0.0031308 ? 12.92 * c : 1.055 * Math.Pow(c, 1.0 / 2.4) - 0.055;

    private static int Byte(double v) => (int)Math.Clamp(Math.Round(v * 255), 0, 255);
}
