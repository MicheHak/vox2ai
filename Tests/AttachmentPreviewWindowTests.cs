// Tests/AttachmentPreviewWindowTests.cs — l'aperçu de la pièce jointe image (§7.13.9, lot U1).
//
// Pourquoi ces tests existent : cette fenêtre ne s'ouvre qu'au bout d'un geste rare
// (Ctrl+&, aucune sélection, une image fraîche dans le presse-papiers). Une clé de
// style inexistante, un gestionnaire mal nommé ou un état grisé qui laisse partir
// l'image ne se voient ni à la compilation, ni au démarrage.
//
// Le rendu est fait HORS ÉCRAN, thème initialisé : un `RenderTargetBitmap` pris sans
// `GlassTheme.Initialize()` ne prouve rien — tous les `DynamicResource` y sont vides,
// donc les fonds à jetons n'apparaissent pas (piège vérifié du CLAUDE.md racine). Les
// pixels servent ici à trancher la décision gelée 11 : en état « avertissement »,
// AUCUN pixel de l'image ne doit être affiché.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using VoxLocal.Native;
using VoxLocal.UI;
using VoxLocal.UI.Glass;
using Xunit;

namespace VoxLocal.Tests;

/// <summary>Collection « WPF » : fenêtres réelles sur un thread STA, jamais en parallèle
/// des autres tests d'interface.</summary>
[Collection("WPF")]
public class AttachmentPreviewWindowTests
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

                // Sans cette ligne, les jetons « Glass.* » n'ont aucune valeur et le
                // verre ne peint rien : le rendu serait transparent et les assertions
                // de pixels rendraient un verdict faux.
                GlassTheme.Initialize();
                action();
            }
            catch (Exception ex) { captured = ex; }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "Le thread STA ne s'est pas terminé.");
        if (captured is not null) throw captured;
    }

    /// <summary>Une vignette d'un magenta saturé : aucune surface du verre — achromatique
    /// (§7.10.11) — ne produit cette couleur, donc la compter revient à compter les
    /// pixels DE L'IMAGE.</summary>
    private static WriteableBitmap Vignette(int width = 200, int height = 140)
    {
        var bitmap = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);
        var pixels = new byte[width * height * 4];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = 255;        // B
            pixels[i + 1] = 0;      // V
            pixels[i + 2] = 255;    // R
            pixels[i + 3] = 255;    // A
        }
        bitmap.WritePixels(new Int32Rect(0, 0, width, height), pixels, width * 4, 0);
        return bitmap;
    }

    private static RenderTargetBitmap Render(Window window)
    {
        window.UpdateLayout();
        var rendu = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight,
            96, 96, PixelFormats.Pbgra32);
        rendu.Render(window);
        return rendu;
    }

    private static byte[] Pixels(BitmapSource bitmap)
    {
        var pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
        bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
        return pixels;
    }

    /// <summary>Pixels franchement magenta : les deux canaux extrêmes hauts, le vert bas.</summary>
    private static int MagentaPixels(BitmapSource bitmap)
    {
        var pixels = Pixels(bitmap);
        int total = 0;
        for (int i = 0; i < pixels.Length; i += 4)
            if (pixels[i] > 200 && pixels[i + 2] > 200 && pixels[i + 1] < 80) total++;
        return total;
    }

    /// <summary>Pixels franchement opaques : le matériau du verre, qui n'existe que si
    /// les jetons de couleur ont été posés.</summary>
    private static int OpaquePixels(BitmapSource bitmap)
    {
        var pixels = Pixels(bitmap);
        int total = 0;
        for (int i = 0; i < pixels.Length; i += 4)
            if (pixels[i + 3] > 200) total++;
        return total;
    }

    private static T Named<T>(Window window, string name) => (T)window.FindName(name);

    /// <summary>
    /// LE test de la décision gelée 11 (« capacité absente ⇒ aucun pixel n'est même
    /// affiché », §7.13.9 étape 7), mesuré sur des pixels et non sur du raisonnement :
    /// la même vignette est passée dans les deux états, et l'état « avertissement » ne
    /// doit en laisser passer aucun. Le verre, lui, peint dans les deux cas — ce qui
    /// prouve au passage que le rendu hors écran est réel et le thème initialisé.
    /// </summary>
    [Fact]
    public void LEtatAvertissementNAfficheAucunPixelDeLImage()
    {
        RunOnStaThread(() =>
        {
            var window = new AttachmentPreviewWindow();
            window.Show();

            window.Render(Vignette(), AttachmentPreviewMode.Jointe, null);
            int montree = MagentaPixels(Render(window));
            Assert.True(montree > 1000, $"La vignette ne se rend pas : {montree} pixels magenta.");

            window.Render(Vignette(), AttachmentPreviewMode.Avertissement,
                "Le prestataire configuré n'accepte pas les images.");
            var rendu = Render(window);
            Assert.Equal(0, MagentaPixels(rendu));
            Assert.True(OpaquePixels(rendu) > 500,
                "Le verre ne peint pas : jetons de couleur absents, le rendu ne prouve rien.");

            var avertissement = Named<TextBlock>(window, "WarningText");
            Assert.Equal(Visibility.Visible, avertissement.Visibility);
            Assert.Equal("Le prestataire configuré n'accepte pas les images.", avertissement.Text);
            Assert.Equal(Visibility.Collapsed, Named<Grid>(window, "AttachmentRow").Visibility);

            window.Close();
        });
    }

    /// <summary>
    /// Décision gelée 8 : une image ancienne ou d'âge inconnu s'affiche GRISÉE et rien
    /// ne part sans un clic sur « Joindre ». Le clic est joué pour de bon (événement
    /// routé du bouton), pas simulé par un appel de méthode.
    /// </summary>
    [Fact]
    public void LEtatGriseNeJointRienSansLeClicSurJoindre()
    {
        RunOnStaThread(() =>
        {
            var window = new AttachmentPreviewWindow();
            window.Show();
            window.Render(Vignette(), AttachmentPreviewMode.Grisee, null);
            window.UpdateLayout();

            var joindre = Named<Button>(window, "AttachButton");
            var croix = Named<Button>(window, "RemoveButton");
            var cadre = Named<FrameworkElement>(window, "ThumbFrame");

            Assert.False(window.IsAttached);
            Assert.Equal(Visibility.Visible, joindre.Visibility);
            Assert.Equal(Visibility.Collapsed, croix.Visibility);
            Assert.Equal(AttachmentPreviewWindow.DimmedOpacity, cadre.Opacity);
            Assert.Equal(Visibility.Collapsed, Named<TextBlock>(window, "WarningText").Visibility);

            joindre.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            window.UpdateLayout();

            Assert.True(window.IsAttached);
            Assert.Equal(Visibility.Collapsed, joindre.Visibility);
            Assert.Equal(Visibility.Visible, croix.Visibility);
            Assert.Equal(1.0, cadre.Opacity);

            window.Close();
        });
    }

    /// <summary>Une image fraîche est jointe D'OFFICE (décision gelée 6), et la croix la
    /// retire — l'affordance disparaît avec elle.</summary>
    [Fact]
    public void LaCroixRetireLImageEtFermeLApercu()
    {
        RunOnStaThread(() =>
        {
            var window = new AttachmentPreviewWindow();
            window.Show();
            window.Render(Vignette(), AttachmentPreviewMode.Jointe, null);
            window.UpdateLayout();

            Assert.True(window.IsAttached);
            Assert.Equal(Visibility.Visible, Named<Button>(window, "RemoveButton").Visibility);
            Assert.Equal(Visibility.Collapsed, Named<Button>(window, "AttachButton").Visibility);

            Named<Button>(window, "RemoveButton").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

            Assert.False(window.IsAttached);
            Assert.False(window.IsVisible);
        });
    }

    /// <summary>§7.2 a), §7.9.3 : jamais activable, jamais dans Alt+Tab. La fenêtre naît
    /// alors qu'une AUTRE fenêtre a le focus — celle où la dictée injectera.</summary>
    [Fact]
    public void LApercuNEstNiActivableNiDansAltTab()
    {
        RunOnStaThread(() =>
        {
            var window = new AttachmentPreviewWindow();
            try
            {
                var hwnd = new WindowInteropHelper(window).EnsureHandle();
                long ex = Win32.GetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE).ToInt64();

                Assert.Equal((long)Win32.WS_EX_NOACTIVATE, ex & Win32.WS_EX_NOACTIVATE);
                Assert.Equal((long)Win32.WS_EX_TOOLWINDOW, ex & Win32.WS_EX_TOOLWINDOW);
                Assert.False(window.Focusable);
                Assert.False(window.ShowActivated);
                Assert.False(window.ShowInTaskbar);
            }
            finally { window.Close(); }
        });
    }
}
