// Tests de GÉOMÉTRIE de l'aura (§7.11.4).
//
// Pourquoi ces tests existent : les deux défauts corrigés en Annexe D 136-137 sont
// invisibles à la compilation, invisibles au démarrage, et — c'est le pire — invisibles
// sur une capture d'écran prise au mauvais moment. Le trou de couverture de la roue
// TOURNE avec elle : il n'existe pas à 0°, 90°, 180°, 270°, et il est maximal à 45°.
// Un an d'usage peut ne jamais en donner la preuve, alors qu'il suffit d'un rendu
// hors ligne à la bonne phase pour le voir.
//
// Ces tests RENDENT réellement l'aura dans un bitmap et comptent des pixels. C'est le
// même parti que le test de géométrie de la barre d'actions d'une bulle (§7.12.5) :
// une propriété visuelle se vérifie sur des pixels, pas sur du raisonnement.
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using VoxLocal.UI.Glass;
using Xunit;

namespace VoxLocal.Tests;

/// <summary>Collection « WPF » : ces tests construisent des visuels sur un thread STA,
/// comme les tests de fumée d'interface, et xUnit paralléliserait les classes.</summary>
[Collection("WPF")]
public class AuraGeometryTests
{
    // Mesures réelles d'une bulle de note (UI/NoteBubbleWindow.xaml).
    private const double Width = 376;
    private const double Height = 260;
    private const double Inset = 28;
    private const double Radius = 26;

    /// <summary>Palette livrée (GlassTheme.Spectrum) — cinq arrêts sur tout le spectre.</summary>
    private static readonly Color[] Spectrum =
    {
        Color.FromRgb(0x7C, 0x5C, 0xFF), Color.FromRgb(0x2E, 0xA6, 0xFF),
        Color.FromRgb(0x2F, 0xD9, 0xA0), Color.FromRgb(0xFF, 0xB0, 0x3D),
        Color.FromRgb(0xF0, 0x44, 0x7A),
    };

    private static void RunOnStaThread(Action action)
    {
        Exception? captured = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { captured = ex; }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "Le thread STA ne s'est pas terminé.");
        if (captured is not null) throw captured;
    }

    /// <summary>Rend l'aura seule (sans le verre qui la recouvre en usage) et rend les
    /// pixels ARGB. Sans le verre, TOUT ce que l'aura peint est visible — y compris ce
    /// qu'elle peint sous la carte : c'est justement ce qu'on veut mesurer.</summary>
    private static int[] Render(double phase, double level, out int stride, bool pulsing = false)
    {
        var aura = new AuraLayer
        {
            Inset = Inset,
            CornerRadius = Radius,
            Spread = 22,
            Speed = 1.0,
            Energy = 1.0,
        };
        aura.SetPalette(Spectrum);
        aura.SetPulsing(pulsing);
        aura.SetPhaseForTest(phase, level);

        aura.Measure(new Size(Width, Height));
        aura.Arrange(new Rect(0, 0, Width, Height));
        aura.UpdateLayout();

        int w = (int)Width, h = (int)Height;
        var target = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        target.Render(aura);

        var pixels = new int[w * h];
        target.CopyPixels(pixels, w * 4, 0);
        stride = w;
        return pixels;
    }

    private static int AlphaAt(int[] pixels, int stride, int x, int y)
        => (pixels[y * stride + x] >> 24) & 0xFF;

    /// <summary>
    /// LE test du défaut d'Annexe D 136. Une roue conique posée en ImageBrush et tournée
    /// par sa RelativeTransform ne couvre plus les COINS de sa boîte englobante : à 45°,
    /// le carré unité tourné laisse quatre triangles sans peinture, et TileMode.None les
    /// laisse transparents. Le trou fait le tour de la carte au rythme de la rotation —
    /// c'est ce que l'usage décrivait par « le glow ne tourne pas entièrement autour ».
    ///
    /// Les quatre points d'angle sont pris À 14 UNITÉS en diagonale du coin de la
    /// silhouette : largement à l'intérieur de la forme (le coin continu de rayon 26 y
    /// est plein), et largement à l'intérieur du triangle non peint quand le défaut est
    /// présent. Les quatre milieux d'arête servent de témoin : ils sont peints dans les
    /// deux cas, donc un test qui les rate ne mesure rien du tout.
    /// </summary>
    [Fact]
    public void LeHaloFaitLeTourCompletAToutesLesPhases()
    {
        RunOnStaThread(() =>
        {
            // degrés = phase × 13,3 × Speed. On balaie les angles où le défaut se voit
            // (tout ce qui n'est pas un multiple de 90°) ET ceux où il ne se voit pas.
            double[] phases = { 0, 1.692, 3.383, 5.075, 6.767, 10.150, 13.534 };

            foreach (double phase in phases)
            {
                var pixels = Render(phase, level: 0, out int stride);

                (int X, int Y, string Where)[] samples =
                {
                    // Les quatre coins — les seuls que le défaut atteint.
                    (42, 42, "coin haut-gauche"),
                    ((int)Width - 42, 42, "coin haut-droit"),
                    (42, (int)Height - 42, "coin bas-gauche"),
                    ((int)Width - 42, (int)Height - 42, "coin bas-droit"),
                    // Les quatre arêtes — témoins de non-vacuité.
                    ((int)Width / 2, (int)Inset + 6, "arête haute"),
                    ((int)Width / 2, (int)Height - (int)Inset - 6, "arête basse"),
                    ((int)Inset + 6, (int)Height / 2, "arête gauche"),
                    ((int)Width - (int)Inset - 6, (int)Height / 2, "arête droite"),
                };

                foreach (var (x, y, where) in samples)
                {
                    int alpha = AlphaAt(pixels, stride, x, y);
                    Assert.True(alpha >= 60,
                        $"phase {phase:N3} ({phase * 13.3:N0}°) : {where} peint à seulement " +
                        $"{alpha}/255. La roue ne couvre plus toute sa boîte — voir AuraLayer.Cover.");
                }
            }
        });
    }

    /// <summary>
    /// Le halo doit s'éteindre AVANT le bord de la fenêtre : au-delà, il n'est pas
    /// atténué, il est TRANCHÉ, et l'on voit une arête droite (§7.11.4).
    ///
    /// Le budget se vérifie au gonflement MAXIMAL, pas au repos : c'est précisément
    /// l'erreur que corrige SwellMax. Ici, respiration au sommet (sin = 1 à phase 5,236)
    /// et niveau audio saturé — la pire combinaison possible.
    /// </summary>
    [Fact]
    public void LeHaloSEteintAvantLeBordDeLaFenetre()
    {
        RunOnStaThread(() =>
        {
            var pixels = Render(phase: 5.236, level: 1.0, out int stride);
            int w = (int)Width, h = (int)Height;

            // Trois pixels de garde sur tout le pourtour.
            for (int ring = 0; ring < 3; ring++)
            {
                for (int x = 0; x < w; x++)
                {
                    Assert.True(AlphaAt(pixels, stride, x, ring) <= 2,
                        $"halo tranché en haut (x={x}, y={ring}).");
                    Assert.True(AlphaAt(pixels, stride, x, h - 1 - ring) <= 2,
                        $"halo tranché en bas (x={x}, y={h - 1 - ring}).");
                }
                for (int y = 0; y < h; y++)
                {
                    Assert.True(AlphaAt(pixels, stride, ring, y) <= 2,
                        $"halo tranché à gauche (x={ring}, y={y}).");
                    Assert.True(AlphaAt(pixels, stride, w - 1 - ring, y) <= 2,
                        $"halo tranché à droite (x={w - 1 - ring}, y={y}).");
                }
            }
        });
    }

    /// <summary>
    /// Un dégradé entre deux couleurs ne doit JAMAIS être plus sombre que les deux, ni
    /// plus clair que les deux. Mélangées composante par composante en sRGB — donc sur
    /// des valeurs encodées en gamma — deux teintes éloignées violent cette règle : le
    /// secteur vert #2FD9A0 → orange #FFB03D a exactement la même clarté à ses deux
    /// bornes et se creuse pourtant en son milieu, un #97C46E olive terne (Annexe D 137).
    ///
    /// La clarté se mesure ici en **L d'OKLab**, et c'est un choix, pas un raccourci :
    /// une interpolation LINÉAIRE dans OKLab donne, par construction, un L exactement
    /// linéaire entre les deux bornes — l'invariant est donc EXACT, à l'arrondi près.
    /// Une première version de ce test mesurait la clarté en CIE L*, et échouait sur du
    /// code correct : à L d'OKLab constant, L* varie légitimement avec la teinte (c'est
    /// précisément ce qu'OKLab corrige de CIELab). Le test avait tort, pas la roue.
    /// </summary>
    [Fact]
    public void LaRoueNeSeCreusePasEntreDeuxTeintes()
    {
        RunOnStaThread(() =>
        {
            var wheel = (BitmapSource)ConicWheel.Get(Spectrum);
            int size = wheel.PixelWidth;
            var pixels = new int[size * wheel.PixelHeight];
            wheel.CopyPixels(pixels, size * 4, 0);

            double center = (size - 1) / 2.0;
            double radius = size * 0.42;   // franchement à l'écart de la singularité centrale
            int n = Spectrum.Length;

            for (int i = 0; i < 720; i++)
            {
                // Angle → même convention que ConicWheel.Build (atan2 + π).
                double u = (i + 0.5) / 720.0;
                double angle = u * 2 * Math.PI - Math.PI;
                int x = (int)Math.Round(center + radius * Math.Cos(angle));
                int y = (int)Math.Round(center + radius * Math.Sin(angle));

                int argb = pixels[y * size + x];
                double got = OklabL((argb >> 16) & 0xFF, (argb >> 8) & 0xFF, argb & 0xFF);

                // Bornes du secteur dans lequel tombe cet angle.
                double t = u * n;
                int seg = Math.Min((int)t, n - 1);
                double la = OklabL(Spectrum[seg]);
                double lb = OklabL(Spectrum[(seg + 1) % n]);
                double lo = Math.Min(la, lb), hi = Math.Max(la, lb);

                // 0,01 de tolérance sur une échelle 0..1 : arrondi 8 bits par composante,
                // quantification angulaire de la table (0,35°) et arrondi du pixel
                // échantillonné. Le creux qu'introduit l'interpolation sRGB est d'un
                // ordre de grandeur au-dessus.
                Assert.True(got >= lo - 0.01 && got <= hi + 0.01,
                    $"secteur {seg} à {u * 360:N1}° : L(OKLab) = {got:N3}, hors de " +
                    $"[{lo:N3} ; {hi:N3}]. Le dégradé se creuse — interpolation en sRGB ?");
            }
        });
    }

    /// <summary>
    /// §7.11.6 — le battement d'attente est un BATTEMENT, pas un clignotement.
    ///
    /// Il remplace les trois points animés du badge, qui redimensionnaient la capsule
    /// trois fois par seconde. Il doit donc satisfaire deux exigences opposées, et c'est
    /// leur conjonction qui fait la valeur de ce test : assez marqué pour se voir (sinon
    /// on a retiré un indicateur sans le remplacer), jamais éteint (sinon le badge
    /// disparaît par intermittence, ce qui est pire que ce qu'on corrigeait).
    ///
    /// Phases : sin(1,85·φ) vaut +1 en φ = 0,849 et −1 en φ = 2,548.
    /// </summary>
    [Fact]
    public void LeBattementDAttenteSeVoitSansJamaisSEteindre()
    {
        RunOnStaThread(() =>
        {
            int x = (int)Width / 2, y = (int)Inset + 6;   // milieu de l'arête haute

            int peak = AlphaAt(Render(0.849, 0, out int s1, pulsing: true), s1, x, y);
            int trough = AlphaAt(Render(2.548, 0, out int s2, pulsing: true), s2, x, y);
            int calm = AlphaAt(Render(0.849, 0, out int s3), s3, x, y);

            Assert.True(peak - trough >= 60,
                $"battement trop faible pour se voir : crête {peak}, creux {trough} (écart {peak - trough}).");
            Assert.True(trough >= 60,
                $"le halo s'éteint au creux du battement ({trough}/255) — c'est un clignotement, pas un souffle.");
            Assert.True(calm - trough >= 25,
                $"le battement ne se distingue pas de la respiration au repos ({calm} contre {trough}).");
        });
    }

    private static double OklabL(Color c) => OklabL(c.R, c.G, c.B);

    /// <summary>Composante L d'OKLab (Björn Ottosson), 0..1.</summary>
    private static double OklabL(int r, int g, int b)
    {
        static double Lin(double v) => v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        double R = Lin(r / 255.0), G = Lin(g / 255.0), B = Lin(b / 255.0);
        double l = Math.Cbrt(0.4122214708 * R + 0.5363325363 * G + 0.0514459929 * B);
        double m = Math.Cbrt(0.2119034982 * R + 0.6806995451 * G + 0.1073969566 * B);
        double s = Math.Cbrt(0.0883024619 * R + 0.2817188376 * G + 0.6299787005 * B);
        return 0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s;
    }
}
