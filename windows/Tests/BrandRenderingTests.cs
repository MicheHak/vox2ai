// Tests/BrandRenderingTests.cs — la marque est-elle RÉELLEMENT peinte ? (§7.18.11)
//
// Pourquoi ces tests existent, et pourquoi ils rendent des pixels plutôt que d'interroger
// des propriétés : l'Annexe D 166. Une pièce jointe y était lue, journalisée, sa fenêtre
// créée et placée — tout était vrai, et l'utilisateur ne voyait RIEN. Un câblage correct
// ne prouve pas qu'une chose se voit. Ici la question posée à chaque test est celle de la
// recette : est-ce qu'un pixel de la marque arrive à l'écran ?
//
// Le comptage porte sur l'ORANGE de Claude (#D97757). C'est un choix : cette couleur est
// portée par la marque elle-même (`OwnBrush`), jamais par un jeton du thème — le test
// tient donc sans `GlassTheme.Initialize()`, dont l'absence rendrait tous les
// `DynamicResource` vides (piège documenté du dépôt).
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using VoxLocal.Core;
using VoxLocal.Services;
using VoxLocal.UI;
using VoxLocal.UI.Controls;
using Xunit;

namespace VoxLocal.Tests;

[Collection("WPF")]
public class BrandRenderingTests
{
    private static void RunOnStaThread(Action action)
    {
        Exception? captured = null;
        var thread = new Thread(() =>
        {
            try
            {
                if (Application.Current is null)
                {
                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    app.Resources.MergedDictionaries.Add(new ResourceDictionary
                    {
                        Source = new Uri("pack://application:,,,/VoxLocal;component/UI/Glass/Theme.xaml"),
                    });
                }
                action();
            }
            catch (Exception ex)
            {
                captured = ex;
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "Le thread STA ne s'est pas terminé.");
        if (captured is not null) throw captured;
    }

    /// <summary>Rend un élément isolé, à sa taille mesurée, sur fond transparent.</summary>
    private static RenderTargetBitmap Render(FrameworkElement element, int side)
    {
        element.Measure(new Size(side, side));
        element.Arrange(new Rect(0, 0, side, side));
        element.UpdateLayout();
        var rendered = new RenderTargetBitmap(side, side, 96, 96, PixelFormats.Pbgra32);
        rendered.Render(element);
        return rendered;
    }

    private static RenderTargetBitmap Render(Window window, int width, int height)
    {
        var rendered = new RenderTargetBitmap(Math.Max(1, width), Math.Max(1, height),
            96, 96, PixelFormats.Pbgra32);
        rendered.Render(window);
        return rendered;
    }

    /// <summary>Pixels franchement ORANGÉS — rouge dominant, bleu en retrait, opaques.
    /// Le verre est achromatique et les textes sont gris : au repos, ce compte est nul.
    /// </summary>
    private static int OrangePixels(BitmapSource bitmap)
    {
        var pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
        bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
        int total = 0;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            byte b = pixels[i], v = pixels[i + 1], r = pixels[i + 2], a = pixels[i + 3];
            if (a > 200 && r > 150 && r - b > 60 && v > b) total++;
        }
        return total;
    }

    /// <summary>Pixels simplement OPAQUES : ce que peint une marque monochrome, dont on ne
    /// peut pas juger la couleur puisqu'elle prend celle de sa surface.</summary>
    private static int OpaquePixels(BitmapSource bitmap)
    {
        var pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
        bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
        int total = 0;
        for (int i = 0; i < pixels.Length; i += 4)
            if (pixels[i + 3] > 200) total++;
        return total;
    }

    // ─── Le badge peint bel et bien quelque chose ────────────────────────────

    [Fact]
    public void La_Marque_Claude_Peint_Des_Pixels_Oranges()
    {
        RunOnStaThread(() =>
        {
            var badge = new BrandBadge { Size = 64, Brand = ProviderBrand.Of("anthropic", null) };
            int orangePixels = OrangePixels(Render(badge, 64));
            Assert.True(orangePixels > 300,
                $"L'astérisque ne se rend pas : {orangePixels} pixels orangés sur un badge de 64 px.");
        });
    }

    [Fact]
    public void La_Marque_OpenAI_Peint_A_L_Encre_Demandee()
    {
        RunOnStaThread(() =>
        {
            var badge = new BrandBadge
            {
                Size = 64,
                Brand = ProviderBrand.Of("openai-compat", "openai"),
                Ink = Brushes.Black,
            };
            var rendered = Render(badge, 64);
            Assert.True(OpaquePixels(rendered) > 300, "La fleur ne se rend pas.");
            // Monochrome : elle ne doit RIEN emprunter à la couleur de Claude.
            Assert.Equal(0, OrangePixels(rendered));
        });
    }

    [Fact]
    public void Le_Repli_Neutre_Peint_Sa_Pastille_Et_Sa_Lettre()
    {
        RunOnStaThread(() =>
        {
            var badge = new BrandBadge
            {
                Size = 64,
                Brand = ProviderBrand.Of("openai-compat", "mistral"),
                Ink = Brushes.Black,
            };
            Assert.True(OpaquePixels(Render(badge, 64)) > 50,
                "Le repli neutre ne peint ni pastille ni lettre.");
        });
    }

    /// <summary>Sans marque, RIEN. Un badge qui peindrait un fond même vide laisserait
    /// croire qu'un texte est passé chez un tiers.</summary>
    [Fact]
    public void Sans_Marque_Le_Badge_Ne_Peint_Rien()
    {
        RunOnStaThread(() =>
        {
            var badge = new BrandBadge { Size = 64, Brand = null };
            Assert.Equal(0, OpaquePixels(Render(badge, 64)));
        });
    }

    /// <summary>La marque change, la peinture suit : le cache interne du tracé doit être
    /// refait, sinon l'incrustation de puissance garderait l'astérisque après un passage
    /// sur OpenAI (§7.16.5 — elle est relue à chaque affichage).</summary>
    [Fact]
    public void Changer_De_Marque_Repeint()
    {
        RunOnStaThread(() =>
        {
            var badge = new BrandBadge { Size = 64, Brand = ProviderBrand.Of("anthropic", null) };
            Assert.True(OrangePixels(Render(badge, 64)) > 300);

            badge.Brand = ProviderBrand.Of("openai-compat", "openai");
            badge.Ink = Brushes.Black;
            var after = Render(badge, 64);
            Assert.Equal(0, OrangePixels(after));
            Assert.True(OpaquePixels(after) > 300, "La nouvelle marque ne s'est pas peinte.");
        });
    }

    // ─── Le CÂBLAGE : la marque arrive-t-elle jusqu'aux surfaces ? ───────────

    private static NoteBubbleWindow NewBubble(string? banner, ProviderBrand? brand)
    {
        var log = TestLog.Create();
        var settings = new SettingsService(log);
        settings.Load();
        return new NoteBubbleWindow(log, settings, new TextInjector(log), null, null, null,
            "Un texte de bulle.", 0, banner, null, null, brand);
    }

    /// <summary>Une réponse d'IA porte sa marque, et on la VOIT : c'est le rendu de la
    /// fenêtre entière qui est compté, pas la propriété du badge.</summary>
    [Fact]
    public void La_Bulle_D_Une_Reponse_Montre_La_Marque()
    {
        RunOnStaThread(() =>
        {
            var bubble = NewBubble("RÉPONSE DE L'IA", ProviderBrand.Of("anthropic", null));
            bubble.Show();
            // Le XAML ouvre à `Opacity=0` : c'est l'animation d'arrivée qui la révèle
            // (§7.9.3). Sans ce forçage, le rendu hors écran ne capte qu'un vide — et le
            // test dirait « invisible » d'une marque parfaitement peinte.
            bubble.Opacity = 1;
            bubble.UpdateLayout();

            var badge = (BrandBadge)bubble.FindName("BrandMark");
            Assert.Equal(Visibility.Visible, badge.Visibility);

            int orangePixels = OrangePixels(Render(bubble, 376, (int)bubble.ActualHeight));
            Assert.True(orangePixels > 8,
                $"La marque n'arrive pas à l'écran : {orangePixels} pixels orangés dans la bulle.");
            bubble.Close();
        });
    }

    /// <summary>Une dictée locale ne porte le logo de personne : le badge est REPLIÉ, pas
    /// simplement vide — un espace réservé se lirait comme un manque (§7.18.11).</summary>
    [Fact]
    public void La_Bulle_D_Une_Dictee_Locale_N_En_Montre_Aucune()
    {
        RunOnStaThread(() =>
        {
            var bubble = NewBubble(null, null);
            bubble.Show();
            bubble.Opacity = 1;
            bubble.UpdateLayout();

            var badge = (BrandBadge)bubble.FindName("BrandMark");
            Assert.Equal(Visibility.Collapsed, badge.Visibility);
            Assert.Null(badge.Brand);

            Assert.Equal(0, OrangePixels(Render(bubble, 376, (int)bubble.ActualHeight)));
            bubble.Close();
        });
    }

    /// <summary>L'incrustation de puissance (§7.16.5) sait peindre la marque du prestataire
    /// courant : sans `Attach`, elle s'affiche sans marque, et c'est un état juste.</summary>
    [Fact]
    public void L_Incrustation_De_Puissance_Porte_Un_Badge()
    {
        RunOnStaThread(() =>
        {
            PowerHudWindow.Display(AiPower.Rung(4));
            var hud = PowerHudWindow.Current;
            Assert.NotNull(hud);
            hud!.UpdateLayout();
            Assert.NotNull((BrandBadge)hud.FindName("BrandMark"));
            PowerHudWindow.CloseShared();
        });
    }

    // ─── La marque REMPLACE la pastille (recette du 01/09/2026) ──────────────

    /// <summary>Un seul des deux signes à la fois : côte à côte, ils faisaient doublon —
    /// quand la marque est là, la pastille ne dit rien de plus qu'elle (§7.18.11).</summary>
    [Fact]
    public void Dans_Une_Bulle_La_Marque_Prend_La_Place_De_La_Pastille()
    {
        RunOnStaThread(() =>
        {
            var with = NewBubble("RÉPONSE DE L'IA", ProviderBrand.Of("anthropic", null));
            with.Show();
            with.Opacity = 1;
            with.UpdateLayout();
            Assert.Equal(Visibility.Visible, ((BrandBadge)with.FindName("BrandMark")).Visibility);
            Assert.Equal(Visibility.Collapsed, ((UIElement)with.FindName("StatusDot")).Visibility);
            with.Close();

            // Sans marque, la pastille reprend sa place : elle redevient le seul signe
            // d'état, et un bandeau vide se lirait comme une panne.
            var without = NewBubble(null, null);
            without.Show();
            without.Opacity = 1;
            without.UpdateLayout();
            Assert.Equal(Visibility.Collapsed, ((BrandBadge)without.FindName("BrandMark")).Visibility);
            Assert.Equal(Visibility.Visible, ((UIElement)without.FindName("StatusDot")).Visibility);
            without.Close();
        });
    }

    private static BadgeWindow NewBadge(out StateMachine state, out TranscriptionSession session)
    {
        var log = TestLog.Create();
        var settings = new SettingsService(log);
        settings.Load();
        var devices = new AudioDeviceManager(log);
        var capture = new AudioCapture(log);
        state = new StateMachine(log);
        var engine = new SpeechEngine(log);
        var injector = new TextInjector(log);
        var history = new HistoryService(log, settings);
        session = new TranscriptionSession(log, state, capture, devices, engine, settings, injector, history);
        return new BadgeWindow(log, settings, state, capture, session);
    }

    /// <summary>
    /// §7.18.11, cinquième point — LA pastille. C'est la surface qu'on regarde pendant
    /// qu'on attend l'IA (Annexe D 166), et elle avait été oubliée. Trois cas, dont deux
    /// négatifs : un refus n'a rien envoyé, et une pastille au repos ne promet rien.
    /// </summary>
    [Fact]
    public void La_Pastille_Porte_La_Marque_Pendant_Une_Activite_Ia()
    {
        RunOnStaThread(() =>
        {
            var badge = NewBadge(out _, out _);
            var brand = (BrandBadge)badge.FindName("BrandMark");
            var point = (UIElement)badge.FindName("Dot");

            // Au repos : rien. Une dictée locale ne porte le logo de personne.
            badge.UpdateLayout();
            Assert.Equal(Visibility.Collapsed, brand.Visibility);
            Assert.Equal(Visibility.Visible, point.Visibility);

            // Activité IA : la marque prend la place du point.
            badge.ShowActivity("Question…");
            badge.UpdateLayout();
            Assert.Equal(Visibility.Visible, brand.Visibility);
            Assert.Equal(Visibility.Collapsed, point.Visibility);
            Assert.NotNull(brand.Brand);

            // Fin d'activité : le point revient.
            badge.ClearActivity();
            badge.UpdateLayout();
            Assert.Equal(Visibility.Collapsed, brand.Visibility);
            Assert.Equal(Visibility.Visible, point.Visibility);

            // Un REFUS ne se signe pas du nom d'un prestataire : rien n'est parti.
            badge.FlashActivity("Aucun texte sélectionné.");
            badge.UpdateLayout();
            Assert.Equal(Visibility.Collapsed, brand.Visibility);
            Assert.Equal(Visibility.Visible, point.Visibility);

            badge.Close();
        });
    }
}
