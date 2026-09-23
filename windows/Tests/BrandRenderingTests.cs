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
    private static RenderTargetBitmap Render(FrameworkElement element, int cote)
    {
        element.Measure(new Size(cote, cote));
        element.Arrange(new Rect(0, 0, cote, cote));
        element.UpdateLayout();
        var rendu = new RenderTargetBitmap(cote, cote, 96, 96, PixelFormats.Pbgra32);
        rendu.Render(element);
        return rendu;
    }

    private static RenderTargetBitmap Render(Window fenetre, int largeur, int hauteur)
    {
        var rendu = new RenderTargetBitmap(Math.Max(1, largeur), Math.Max(1, hauteur),
            96, 96, PixelFormats.Pbgra32);
        rendu.Render(fenetre);
        return rendu;
    }

    /// <summary>Pixels franchement ORANGÉS — rouge dominant, bleu en retrait, opaques.
    /// Le verre est achromatique et les textes sont gris : au repos, ce compte est nul.
    /// </summary>
    private static int PixelsOranges(BitmapSource bitmap)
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
    private static int PixelsOpaques(BitmapSource bitmap)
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
            int oranges = PixelsOranges(Render(badge, 64));
            Assert.True(oranges > 300,
                $"L'astérisque ne se rend pas : {oranges} pixels orangés sur un badge de 64 px.");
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
            var rendu = Render(badge, 64);
            Assert.True(PixelsOpaques(rendu) > 300, "La fleur ne se rend pas.");
            // Monochrome : elle ne doit RIEN emprunter à la couleur de Claude.
            Assert.Equal(0, PixelsOranges(rendu));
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
            Assert.True(PixelsOpaques(Render(badge, 64)) > 50,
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
            Assert.Equal(0, PixelsOpaques(Render(badge, 64)));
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
            Assert.True(PixelsOranges(Render(badge, 64)) > 300);

            badge.Brand = ProviderBrand.Of("openai-compat", "openai");
            badge.Ink = Brushes.Black;
            var apres = Render(badge, 64);
            Assert.Equal(0, PixelsOranges(apres));
            Assert.True(PixelsOpaques(apres) > 300, "La nouvelle marque ne s'est pas peinte.");
        });
    }

    // ─── Le CÂBLAGE : la marque arrive-t-elle jusqu'aux surfaces ? ───────────

    private static NoteBubbleWindow NewBubble(string? bandeau, ProviderBrand? marque)
    {
        var log = TestLog.Create();
        var settings = new SettingsService(log);
        settings.Load();
        return new NoteBubbleWindow(log, settings, new TextInjector(log), null, null, null,
            "Un texte de bulle.", 0, bandeau, null, null, marque);
    }

    /// <summary>Une réponse d'IA porte sa marque, et on la VOIT : c'est le rendu de la
    /// fenêtre entière qui est compté, pas la propriété du badge.</summary>
    [Fact]
    public void La_Bulle_D_Une_Reponse_Montre_La_Marque()
    {
        RunOnStaThread(() =>
        {
            var bulle = NewBubble("RÉPONSE DE L'IA", ProviderBrand.Of("anthropic", null));
            bulle.Show();
            // Le XAML ouvre à `Opacity=0` : c'est l'animation d'arrivée qui la révèle
            // (§7.9.3). Sans ce forçage, le rendu hors écran ne capte qu'un vide — et le
            // test dirait « invisible » d'une marque parfaitement peinte.
            bulle.Opacity = 1;
            bulle.UpdateLayout();

            var badge = (BrandBadge)bulle.FindName("BrandMark");
            Assert.Equal(Visibility.Visible, badge.Visibility);

            int oranges = PixelsOranges(Render(bulle, 376, (int)bulle.ActualHeight));
            Assert.True(oranges > 8,
                $"La marque n'arrive pas à l'écran : {oranges} pixels orangés dans la bulle.");
            bulle.Close();
        });
    }

    /// <summary>Une dictée locale ne porte le logo de personne : le badge est REPLIÉ, pas
    /// simplement vide — un espace réservé se lirait comme un manque (§7.18.11).</summary>
    [Fact]
    public void La_Bulle_D_Une_Dictee_Locale_N_En_Montre_Aucune()
    {
        RunOnStaThread(() =>
        {
            var bulle = NewBubble(null, null);
            bulle.Show();
            bulle.Opacity = 1;
            bulle.UpdateLayout();

            var badge = (BrandBadge)bulle.FindName("BrandMark");
            Assert.Equal(Visibility.Collapsed, badge.Visibility);
            Assert.Null(badge.Brand);

            Assert.Equal(0, PixelsOranges(Render(bulle, 376, (int)bulle.ActualHeight)));
            bulle.Close();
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
            var avec = NewBubble("RÉPONSE DE L'IA", ProviderBrand.Of("anthropic", null));
            avec.Show();
            avec.Opacity = 1;
            avec.UpdateLayout();
            Assert.Equal(Visibility.Visible, ((BrandBadge)avec.FindName("BrandMark")).Visibility);
            Assert.Equal(Visibility.Collapsed, ((UIElement)avec.FindName("StatusDot")).Visibility);
            avec.Close();

            // Sans marque, la pastille reprend sa place : elle redevient le seul signe
            // d'état, et un bandeau vide se lirait comme une panne.
            var sans = NewBubble(null, null);
            sans.Show();
            sans.Opacity = 1;
            sans.UpdateLayout();
            Assert.Equal(Visibility.Collapsed, ((BrandBadge)sans.FindName("BrandMark")).Visibility);
            Assert.Equal(Visibility.Visible, ((UIElement)sans.FindName("StatusDot")).Visibility);
            sans.Close();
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
            var marque = (BrandBadge)badge.FindName("BrandMark");
            var point = (UIElement)badge.FindName("Dot");

            // Au repos : rien. Une dictée locale ne porte le logo de personne.
            badge.UpdateLayout();
            Assert.Equal(Visibility.Collapsed, marque.Visibility);
            Assert.Equal(Visibility.Visible, point.Visibility);

            // Activité IA : la marque prend la place du point.
            badge.ShowActivity("Question…");
            badge.UpdateLayout();
            Assert.Equal(Visibility.Visible, marque.Visibility);
            Assert.Equal(Visibility.Collapsed, point.Visibility);
            Assert.NotNull(marque.Brand);

            // Fin d'activité : le point revient.
            badge.ClearActivity();
            badge.UpdateLayout();
            Assert.Equal(Visibility.Collapsed, marque.Visibility);
            Assert.Equal(Visibility.Visible, point.Visibility);

            // Un REFUS ne se signe pas du nom d'un prestataire : rien n'est parti.
            badge.FlashActivity("Aucun texte sélectionné.");
            badge.UpdateLayout();
            Assert.Equal(Visibility.Collapsed, marque.Visibility);
            Assert.Equal(Visibility.Visible, point.Visibility);

            badge.Close();
        });
    }
}
