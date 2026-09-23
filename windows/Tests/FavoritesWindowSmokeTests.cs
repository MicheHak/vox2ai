// Tests/FavoritesWindowSmokeTests.cs — test de fumée de la palette (§7.17.3).
//
// Même raison d'être que le test de fumée des bulles : le XAML de cette fenêtre n'est
// parsé qu'au premier double-appui sur Ctrl. Une clé de style inexistante, un
// gestionnaire mal nommé ou une liaison sur une propriété absente ne se voient ni à la
// compilation ni au démarrage — seulement en usage réel, et ici l'usage réel est un geste
// qu'on ne fait pas tous les jours dans une session de développement.
//
// La palette est construite sur un stock TEMPORAIRE : jamais les favoris réels.
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using VoxLocal.Core;
using VoxLocal.Services;
using VoxLocal.UI;
using Xunit;

namespace VoxLocal.Tests;

[Collection("WPF")]
public class FavoritesWindowSmokeTests : IDisposable
{
    private readonly string _dir;

    public FavoritesWindowSmokeTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "VoxLocalTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best-effort */ }
        GC.SuppressFinalize(this);   // CA1816
    }

    /// <summary>WPF exige un appartement STA et une Application porteuse des ressources
    /// (cf. NoteBubbleSmokeTests — sans elle, tous les StaticResource échouent).</summary>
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

    /// <summary>Toutes les cases du plateau, couloirs aplatis.</summary>
    private static List<BoardSlot> Slots(FavoritesWindow palette)
    {
        var board = (ItemsControl)palette.FindName("Board");
        return board.Items.Cast<BoardLane>().SelectMany(l => l.Slots).ToList();
    }

    private FavoritesWindow NewPalette(out FavoritesService favorites)
    {
        var log = TestLog.Create();
        var settings = new SettingsService(log);
        settings.Load();
        favorites = new FavoritesService(log, _dir);
        return new FavoritesWindow(log, settings, favorites, new TextInjector(log), IntPtr.Zero);
    }

    [Fact]
    public void LeXamlDeLaPaletteSeChargeEtSAffiche()
    {
        RunOnStaThread(() =>
        {
            var palette = NewPalette(out var favorites);
            favorites.Pin("Bonjour, je reviens vers vous rapidement.");
            palette.Show();
            palette.UpdateLayout();

            Assert.True(palette.ActualHeight > 0, "La palette n'a aucune hauteur mesurée.");
            // Le plateau est une grille de COULOIRS, cases libres comprises (§7.17.3).
            var slots = Slots(palette);
            Assert.Equal(5 * 4, slots.Count);
            Assert.Single(slots, s => s.IsFilled);
            palette.Close();
        });
    }

    [Fact]
    public void SansFavorisLEtatVideEnseigneLeGeste()
    {
        // Une palette vide et muette passerait pour une fonction en panne (§7.17.3).
        RunOnStaThread(() =>
        {
            var palette = NewPalette(out _);
            palette.Show();
            palette.UpdateLayout();

            var card = (FrameworkElement)palette.FindName("EmptyCard");
            var empty = (TextBlock)palette.FindName("EmptyText");
            Assert.Equal(Visibility.Visible, card.Visibility);
            Assert.Contains("★", empty.Text, StringComparison.Ordinal);
            palette.Close();
        });
    }

    [Fact]
    public void LaRechercheEstompeSansDeplacerLesCartes()
    {
        // §7.17.3 : sur un PLATEAU, filtrer déplacerait les cartes — on perdrait la place
        // où l'on avait rangé, c'est-à-dire ce qu'on est venu chercher. Les cartes non
        // trouvées s'estompent et restent où elles sont.
        RunOnStaThread(() =>
        {
            var palette = NewPalette(out var favorites);
            favorites.Pin("Réponse à une demande de congés");
            favorites.Pin("Relance de facture impayée");
            palette.Show();
            palette.UpdateLayout();

            var search = (TextBox)palette.FindName("SearchBox");
            var avant = Slots(palette);
            Assert.Equal(2, avant.Count(s => s.IsFilled));

            // Sans accent et en minuscules : c'est ainsi qu'on tape vite.
            search.Text = "conges";
            palette.UpdateLayout();

            var apres = Slots(palette);
            Assert.Equal(avant.Count, apres.Count);   // aucune case n'a bougé
            Assert.Equal(avant.Select(s => s.Entry?.Id), apres.Select(s => s.Entry?.Id));
            var vif = apres.Single(s => s.IsFilled && s.CardOpacity == 1.0);
            Assert.Contains("congés", vif.Entry!.Text, StringComparison.Ordinal);
            Assert.Single(apres, s => s.IsFilled && s.CardOpacity < 1.0);

            palette.Close();
        });
    }

    [Fact]
    public void LesCouloirsDeLaMaquetteSontLa()
    {
        // §7.17.3 : cinq couloirs nommés, quatre cases chacun, et un compteur par couloir.
        RunOnStaThread(() =>
        {
            var palette = NewPalette(out var favorites);
            favorites.Pin("alpha");
            palette.Show();
            palette.UpdateLayout();

            var board = (ItemsControl)palette.FindName("Board");
            var lanes = board.Items.Cast<BoardLane>().ToList();
            Assert.Equal(5, lanes.Count);
            Assert.Equal("Écriture", lanes[0].Name);
            Assert.Equal("Brouillons", lanes[4].Name);
            Assert.All(lanes, l => Assert.Equal(4, l.Slots.Count));
            Assert.Equal("1 / 4", lanes[0].Count);
            Assert.Equal("0 / 4", lanes[1].Count);
            palette.Close();
        });
    }

    [Fact]
    public void UnCouloirLibreEstToujoursDisponible()
    {
        // Un plateau sans place libre n'est plus un plateau : au-delà des cinq couloirs
        // de la maquette, un sixième apparaît avant que le dernier ne soit plein.
        RunOnStaThread(() =>
        {
            var palette = NewPalette(out var favorites);
            favorites.Pin("dernier");
            favorites.Move(favorites.All[0].Id, 19);   // dernière case du 5e couloir
            palette.Show();
            palette.UpdateLayout();

            var lanes = ((ItemsControl)palette.FindName("Board")).Items.Cast<BoardLane>().ToList();
            Assert.Equal(6, lanes.Count);
            Assert.All(lanes[5].Slots, s => Assert.True(s.IsEmpty));
            palette.Close();
        });
    }

    [Fact]
    public void LAuraDeLaCaseViseeSeVoitDansLeRenduLuiMeme()
    {
        // Annexe D 158 — et leçon de l'Annexe D 157 : « un S_OK n'est pas un rendu ». On
        // ne vérifie pas une liaison, on compte les PIXELS : le plateau au repos est
        // quasi achromatique, l'aura conique de la case visée (0,85) et celles, discrètes,
        // des places libres (0,3) doivent inonder le rendu de pixels colorés. Le rendu
        // hors écran est probant ICI parce que l'aura n'emploie aucun DynamicResource —
        // c'est l'exception au piège du §7.17.3, pas sa réfutation.
        RunOnStaThread(() =>
        {
            var palette = NewPalette(out var favorites);
            favorites.Pin("alpha");
            palette.Show();
            palette.UpdateLayout();

            int repos = ChromaticPixels(Render(palette));

            var slots = Slots(palette);
            foreach (var s in slots) s.DragActive = true;
            slots.First(s => s.IsEmpty).IsOver = true;
            palette.UpdateLayout();
            int geste = ChromaticPixels(Render(palette));

            Assert.True(geste > repos + 5000,
                $"L'aura ne se rend pas : {repos} pixels colorés au repos, {geste} pendant le geste.");
            palette.Close();
        });
    }

    private static RenderTargetBitmap Render(Window fenetre)
    {
        var rendu = new RenderTargetBitmap((int)fenetre.ActualWidth, (int)fenetre.ActualHeight,
            96, 96, PixelFormats.Pbgra32);
        rendu.Render(fenetre);
        return rendu;
    }

    /// <summary>Pixels franchement COLORÉS d'un rendu : écart entre le canal le plus fort
    /// et le plus faible au-delà de 50 — le verre achromatique et les textes n'en
    /// produisent presque pas, une aura en produit des milliers.</summary>
    private static int ChromaticPixels(BitmapSource bitmap)
    {
        var pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
        bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
        int total = 0;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            int max = Math.Max(pixels[i], Math.Max(pixels[i + 1], pixels[i + 2]));
            int min = Math.Min(pixels[i], Math.Min(pixels[i + 1], pixels[i + 2]));
            if (max - min > 50) total++;
        }
        return total;
    }

    [Fact]
    public void LeBoutonEpinglerSuitLaPresenceDuService()
    {
        // §7.17.4 : sans service de favoris (palette coupée), la bulle ne montre pas un
        // bouton qui ne mènerait nulle part — même règle qu'au §7.12.1 pour « IA ».
        RunOnStaThread(() =>
        {
            var log = TestLog.Create();
            var settings = new SettingsService(log);
            settings.Load();
            var injector = new TextInjector(log);

            var sans = new NoteBubbleWindow(log, settings, injector, null, null, null, "Texte.");
            sans.Show();
            sans.UpdateLayout();
            Assert.Equal(Visibility.Collapsed, ((Button)sans.FindName("PinButton")).Visibility);
            sans.Close();

            var avec = new NoteBubbleWindow(log, settings, injector, null, null, null, "Texte.",
                0, null, null, new FavoritesService(log, _dir));
            avec.Show();
            avec.UpdateLayout();
            Assert.Equal(Visibility.Visible, ((Button)avec.FindName("PinButton")).Visibility);
            avec.Close();
        });
    }
}
