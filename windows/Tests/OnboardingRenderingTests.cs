// Tests/OnboardingRenderingTests.cs — le RENDU du parcours (§17.2, §17.10 point 15 ; constats
// G10 et A05).
//
// G10 était le seul défaut de rendu qui rende le parcours impraticable : une dictée de
// 623 caractères — un volume banal dans les 55 s permises — poussait « Continuer » à
// y ≈ 764 dans une fenêtre haute de 720. Le bouton et les instructions disparaissaient,
// et « Passer » restait la seule issue visible. Ce fichier mesure donc la VRAIE fenêtre,
// rendue hors écran, avec `GlassTheme` initialisé : sans lui, tous les `DynamicResource`
// seraient vides et le rendu ne prouverait rien (leçon du `CLAUDE.md`).
//
// A05 relevait des écarts de mesure aux maquettes. Ceux qui se mesurent sont mesurés ici ;
// ceux qui relèvent d'une résolution explicite entre le gabarit gelé (§17.2) et le dessin
// sont dits dans le rapport, pas tranchés en silence.
//
// Aucun micro, aucun moteur : l'onde reçoit un niveau posé à la main, et la dictée un
// texte publié par un double.

using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using VoxLocal.Core;
using VoxLocal.Services;
using VoxLocal.UI;
using VoxLocal.UI.Controls;
using Xunit;

namespace VoxLocal.Tests;

[Collection("WPF")]
public class OnboardingRenderingTests
{
    /// <summary>Les mesures de la fenêtre du parcours (§17.1) : elle ne se redimensionne
    /// pas, et c'est dans ces 760 × 720 que tout doit tenir.</summary>
    private const double Width = 760;
    private const double Height = 720;

    private readonly Logger _log = TestLog.Create();

    // ═════════ §17.10 point 15 — rien n'est poussé hors de la fenêtre ═══════════════════

    /// <summary>
    /// La reproduction EXACTE du rapport : 623 caractères publiés dans l'écran ④. Avant la
    /// révision, le bouton « Continuer » tombait à y ≈ 764 ; il doit désormais rester
    /// entièrement visible, « Passer » avec lui.
    /// </summary>
    [Fact]
    public void Une_dictee_de_six_cents_caracteres_ne_pousse_rien_hors_de_la_fenetre()
    {
        OnAStaThread(() =>
        {
            var source = new DictationSourceDouble();
            var window = ReadingsWindow();
            window.Trial = new OnboardingTrial(_log, source);
            window.ShowScreen(OnboardingScreen.Dictation);
            Disposer(window);

            source.Publish(LongText(623));
            Clear();
            Disposer(window);

            // La garde du test lui-même : si le texte n'était pas arrivé, tout ce qui
            // suit mesurerait un écran vide et ne prouverait rien.
            var content = (StackPanel)((ContentControl)window.FindName("ScreenSlot")).Content;
            var shown = (TextBlock)content.Children.OfType<ScrollViewer>().Single().Content;
            Assert.Equal(623, shown.Text.Length);

            var button = (Button)window.FindName("PrimaryButton");
            var skip = (Button)window.FindName("SkipButton");

            var buttonBottom = Bottom(button, window);
            Assert.True(buttonBottom <= Height,
                        $"« Continuer » déborde : son bas est à y = {buttonBottom:F0} pour {Height:F0} px.");
            Assert.True(button.ActualHeight > 0, "« Continuer » n'est plus rendu du tout.");
            Assert.True(Bottom(skip, window) <= Height, "« Passer » déborde de la fenêtre.");
        });
    }

    /// <summary>
    /// Et l'échelle : dix fois le volume du rapport ne change rien. La zone est BORNÉE —
    /// ce qui déborde défile, à l'intérieur de l'écran qui le produit.
    /// </summary>
    [Fact]
    public void Meme_une_dictee_dix_fois_plus_longue_laisse_les_sorties_visibles()
    {
        OnAStaThread(() =>
        {
            var source = new DictationSourceDouble();
            var window = ReadingsWindow();
            window.Trial = new OnboardingTrial(_log, source);
            window.ShowScreen(OnboardingScreen.Dictation);
            Disposer(window);

            source.Publish(LongText(6_500));
            Clear();
            Disposer(window);

            var button = (Button)window.FindName("PrimaryButton");
            Assert.True(Bottom(button, window) <= Height);

            // Le texte n'a pas été tronqué : il est entier dans une zone qui défile.
            var content = (StackPanel)((ContentControl)window.FindName("ScreenSlot")).Content;
            var scroller = content.Children.OfType<ScrollViewer>().Single();
            Assert.True(scroller.ActualHeight <= 231,
                        $"zone non bornée : h={scroller.ActualHeight:F0}");
            Assert.True(scroller.ExtentHeight > scroller.ViewportHeight,
                        $"extent={scroller.ExtentHeight:F0} viewport={scroller.ViewportHeight:F0} "
                        + $"h={scroller.ActualHeight:F0} texte={((TextBlock)scroller.Content).ActualHeight:F0}");
        });
    }

    /// <summary>Le contenu du gabarit est borné pour TOUS les écrans, pas seulement pour
    /// celui qui a montré le défaut (§17.10 point 15).</summary>
    [Fact]
    public void Le_contenu_du_gabarit_est_borne_sur_tous_les_ecrans()
    {
        OnAStaThread(() =>
        {
            var window = ReadingsWindow();
            var content = (ContentControl)window.FindName("ScreenSlot");
            Assert.True(content.MaxHeight <= 340, "le contenu du gabarit n'est plus borné.");

            foreach (var screen in Enum.GetValues<OnboardingScreen>())
            {
                window.ShowScreen(screen);
                Disposer(window);

                var button = (Button)window.FindName("PrimaryButton");
                Assert.True(Bottom(button, window) <= Height, $"le bouton déborde à l'écran {screen}.");
            }
        });
    }

    // ═════════ A05 — les mesures des maquettes, celles qui se mesurent ══════════════════

    /// <summary>
    /// L'onde de l'écran ② : 440 × 96, la mesure de `Micro.dc.html`. C'était un rail de
    /// 420 × 10 — la seule chose qui convainc quelqu'un qui parle pour la première fois est
    /// de VOIR sa voix bouger.
    /// </summary>
    [Fact]
    public void L_ecran_du_micro_montre_une_onde_et_non_un_rail()
    {
        OnAStaThread(() =>
        {
            var window = ReadingsWindow();
            window.ShowScreen(OnboardingScreen.Mic);
            Disposer(window);

            var content = (StackPanel)((ContentControl)window.FindName("ScreenSlot")).Content;
            var waveform = content.Children.OfType<MicWaveform>().Single();

            Assert.Equal(440, waveform.Width);
            Assert.Equal(96, waveform.Height);
            Assert.Empty(content.Children.OfType<LevelMeter>());
        });
    }

    /// <summary>L'onde ne bouge que si la voix bouge : au silence, elle est plate. Une
    /// animation autonome montrerait quelque chose devant un micro muet.</summary>
    [Theory]
    [InlineData(0.0)]
    [InlineData(0.5)]
    [InlineData(1.0)]
    public void L_onde_ne_repose_que_sur_le_niveau_mesure(double level)
    {
        var parts = Enumerable.Range(0, MicWaveform.BarCount)
            .Select(i => MicWaveform.BarShare(i, MicWaveform.BarCount, level))
            .ToList();

        Assert.All(parts, p => Assert.InRange(p, MicWaveform.VisualFloor, 1.0));

        // La forme est la même à tous les niveaux — c'est une onde, pas un décor : le
        // centre monte plus haut que les bords, et rien d'autre que le niveau ne bouge.
        Assert.True(parts[MicWaveform.BarCount / 2] > parts[0]);
        Assert.True(parts[MicWaveform.BarCount / 2] > parts[^1]);

        if (level <= 0)
        {
            // Silence : l'onde est BASSE — sa crête ne dépasse pas la part de repos.
            Assert.All(parts, p => Assert.True(p <= MicWaveform.RestShare + 1e-9,
                                               $"une barre monte à {p:P0} devant un micro muet."));
            return;
        }

        // Voix : elle se soulève réellement au-dessus du repos.
        Assert.True(parts[MicWaveform.BarCount / 2] > MicWaveform.RestShare);
    }

    /// <summary>Un niveau aberrant ne fait pas sortir l'onde de sa boîte : une valeur
    /// hors bornes est ramenée dedans, jamais une exception (même doctrine que
    /// <see cref="MicCheck.Verdict"/>).</summary>
    [Theory]
    [InlineData(-5.0)]
    [InlineData(12.0)]
    [InlineData(double.NaN)]
    public void Un_niveau_aberrant_ne_fait_pas_sortir_l_onde_de_sa_boite(double level)
    {
        foreach (var i in new[] { 0, MicWaveform.BarCount / 2, MicWaveform.BarCount - 1 })
        {
            var part = MicWaveform.BarShare(i, MicWaveform.BarCount, level);
            Assert.InRange(part, MicWaveform.VisualFloor, 1.0);
        }
    }

    /// <summary>
    /// La preuve structurelle qu'aucune horloge ne l'anime : la fonction ne prend pas le
    /// temps en paramètre, et deux appels au même niveau rendent exactement la même onde.
    /// Une onde qui bouge devant un micro muet serait le mensonge d'écran du §17.5.
    /// </summary>
    [Fact]
    public void La_meme_mesure_rend_toujours_la_meme_onde()
    {
        for (var i = 0; i < MicWaveform.BarCount; i++)
        {
            Assert.Equal(MicWaveform.BarShare(i, MicWaveform.BarCount, 0.42),
                         MicWaveform.BarShare(i, MicWaveform.BarCount, 0.42), 12);
        }

        Assert.DoesNotContain(
            typeof(MicWaveform).GetMethod(nameof(MicWaveform.BarShare))!.GetParameters(),
            p => p.ParameterType == typeof(TimeSpan) || p.ParameterType == typeof(DateTime));
    }

    /// <summary>Les capuchons de l'écran ③ : 136 px pour un modificateur nommé, 88 px pour
    /// la touche — les deux gabarits de `Touche.dc.html`, là où une largeur unique de
    /// 116 px les rendait tous pareils.</summary>
    [Theory]
    [InlineData("Ctrl", 136)]
    [InlineData("Alt", 136)]
    [InlineData("Win", 136)]
    [InlineData("²", 88)]
    [InlineData("D", 88)]
    [InlineData("`", 88)]
    [InlineData("", 88)]
    [InlineData(null, 88)]
    public void Les_capuchons_reprennent_les_deux_gabarits_de_la_maquette(string? keycap, double expected)
        => Assert.Equal(expected, OnboardingHotkey.KeycapWidth(keycap));

    /// <summary>Et la vue les pose : deux capuchons de largeurs DIFFÉRENTES pour
    /// « Ctrl + ² ».</summary>
    [Fact]
    public void La_vue_pose_des_capuchons_de_largeurs_differentes()
    {
        OnAStaThread(() =>
        {
            var window = ReadingsWindow();
            window.DictateHotkeyLabel = "Ctrl + ²";
            window.ShowScreen(OnboardingScreen.Hotkey);
            Disposer(window);

            var content = (StackPanel)((ContentControl)window.FindName("ScreenSlot")).Content;
            var row = content.Children.OfType<StackPanel>().First();
            var keycaps = row.Children.OfType<ContentControl>().ToList();

            Assert.Equal(2, keycaps.Count);
            Assert.Equal(136, keycaps[0].MinWidth);
            Assert.Equal(88, keycaps[1].MinWidth);
        });
    }

    /// <summary>
    /// La frontière de confidentialité vit AU BAS de la page (maquette `Ia.dc.html`), et
    /// sur ce seul écran : c'est la phrase qui engage tout le produit, et sa place en dit
    /// autant que ses mots.
    /// </summary>
    [Fact]
    public void La_frontiere_de_confidentialite_est_en_bas_de_page_et_sur_le_seul_ecran_de_l_ia()
    {
        OnAStaThread(() =>
        {
            var window = ReadingsWindow();
            var boundary = (TextBlock)window.FindName("TextBoundary");

            window.ShowScreen(OnboardingScreen.Ai);
            Disposer(window);
            Assert.Equal(Visibility.Visible, boundary.Visibility);

            // Sous le bouton, et non glissée dans le contenu au-dessus de lui.
            var button = (Button)window.FindName("PrimaryButton");
            Assert.True(Top(boundary, window) > Bottom(button, window),
                        "la frontière n'est plus sous le bouton (maquette `Ia.dc.html`).");
            Assert.True(Bottom(boundary, window) <= Height);

            foreach (var other in new[] { OnboardingScreen.Welcome, OnboardingScreen.Gestures, OnboardingScreen.Ready })
            {
                window.ShowScreen(other);
                Disposer(window);
                Assert.Equal(Visibility.Collapsed, boundary.Visibility);
            }
        });
    }

    /// <summary>
    /// La capsule claire de l'écran ⑦ (maquette `Fin.dc.html`), et le contrat du §17.10
    /// point 9 avec elle : elle n'apparaît PAS quand le modèle n'est pas là — annoncer
    /// « prêt à écouter » sans moteur serait le mensonge d'écran que la révision ferme.
    /// </summary>
    [Fact]
    public void La_capsule_de_la_fin_n_apparait_que_lorsque_le_modele_est_la()
    {
        OnAStaThread(() =>
        {
            var window = ReadingsWindow();

            window.State = new OnboardingState(ModelReady: false, HotkeyInConflict: false, AiConfigured: false);
            window.ShowScreen(OnboardingScreen.Ready);
            Disposer(window);
            Assert.Empty(Capsules(window));

            window.State = window.State with { ModelReady = true };
            window.ShowScreen(OnboardingScreen.Ready);
            Disposer(window);

            var capsule = Assert.Single(Capsules(window));

            // Le badge reste CLAIR même sur le fond sombre du parcours (§7.10.11).
            var backdrop = Assert.IsType<SolidColorBrush>(capsule.Background);
            Assert.True(backdrop.Color.R > 0xE0 && backdrop.Color.G > 0xE0 && backdrop.Color.B > 0xE0,
                        "la capsule de l'écran ⑦ doit rester claire (§7.10.11).");
        });
    }

    // ═════════ Chaque écran se rend, et aucun ne se rend VIDE ═══════════════════════════

    /// <summary>
    /// Le test de fumée du rendu : les neuf pages du parcours, plus les trois écrans de
    /// panne, rendues hors écran à 760 × 720 avec `GlassTheme` initialisé. Trois choses se
    /// prouvent ici et nulle part ailleurs — aucune page ne lève à la peinture (une clé de
    /// style inexistante ne se voit NI à la compilation NI au démarrage, seulement quand
    /// quelqu'un l'ouvre), aucune n'est VIDE, et le fond sombre du §7.10.1 est bien celui
    /// qui est peint.
    ///
    /// <para>Les images sont écrites dans un dossier temporaire : elles ne servent pas à
    /// l'assertion — un rendu se juge à l'œil —, elles la rendent consultable.</para>
    /// </summary>
    [Fact]
    public void Chaque_ecran_du_parcours_se_rend_et_aucun_ne_se_rend_vide()
    {
        var folder = Path.Combine(Path.GetTempPath(), "voxlocal-parcours-rendus");
        Directory.CreateDirectory(folder);

        OnAStaThread(() =>
        {
            var window = ReadingsWindow();
            window.State = new OnboardingState(ModelReady: true, HotkeyInConflict: false,
                                               AiConfigured: true, RewriteEnabled: true);

            foreach (var screen in Enum.GetValues<OnboardingScreen>())
            {
                window.ShowScreen(screen);
                Disposer(window);

                var image = Paint(window);
                WriteTool(image, Path.Combine(folder, $"{(int)screen:000}-{screen}.png"));

                Assert.True(Ink(image) > 0.01,
                            $"l'écran {screen} se rend pratiquement vide ({Ink(image):P1} d'encre).");

                var content = (StackPanel)((ContentControl)window.FindName("ScreenSlot")).Content;

                // Trois écrans changent d'allure une fois qu'on s'en sert : on les rend une
                // seconde fois dans cet état, pour que le résultat se juge à l'œil aussi.
                if (screen == OnboardingScreen.Mic)
                {
                    var waveform = content.Children.OfType<MicWaveform>().Single();
                    waveform.Level = 0.62;
                    Disposer(window);

                    var withVoice = Paint(window);
                    WriteTool(withVoice, Path.Combine(folder, "001b-Micro-avec-voix.png"));
                    Assert.True(Ink(withVoice) > Ink(image),
                                "l'onde ne se soulève pas quand une voix arrive.");
                }

                if (screen == OnboardingScreen.Ai)
                {
                    content.Children.OfType<Button>()
                        .Single(b => (AiChoice?)b.Tag == AiChoice.Claude)
                        .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    Disposer(window);
                    WriteTool(Paint(window), Path.Combine(folder, "004b-Ia-champ-de-cle.png"));
                }

                if (screen == OnboardingScreen.Dictation)
                {
                    var source = new DictationSourceDouble();
                    window.Trial = new OnboardingTrial(_log, source);
                    window.SignalEngine(true);
                    source.Publish(LongText(623));
                    Clear();
                    Disposer(window);
                    WriteTool(Paint(window), Path.Combine(folder, "003b-Dictee-longue.png"));
                }
            }
        });
    }

    /// <summary>Le fond du parcours est SOMBRE (§7.10.1, exception bornée) : c'est le seul
    /// endroit de VoxLocal où il l'est, et le rendu doit le montrer.</summary>
    [Fact]
    public void Le_fond_du_parcours_est_sombre_comme_l_exception_bornee_le_dit()
    {
        OnAStaThread(() =>
        {
            var window = ReadingsWindow();
            window.ShowScreen(OnboardingScreen.Welcome);
            Disposer(window);

            var image = Paint(window);
            var corner = Pixel(image, 6, 6);

            Assert.True(corner.R < 60 && corner.G < 60 && corner.B < 70,
                        $"le coin de la page n'est pas sombre : #{corner.R:X2}{corner.G:X2}{corner.B:X2}");
        });
    }

    // ────────────────────────────────────────────────────────────────────────── outillage

    private static System.Windows.Media.Imaging.RenderTargetBitmap Paint(OnboardingWindow window)
    {
        var target = new System.Windows.Media.Imaging.RenderTargetBitmap(
            (int)Width, (int)Height, 96, 96, PixelFormats.Pbgra32);
        target.Render(Root(window));
        return target;
    }

    private static void WriteTool(System.Windows.Media.Imaging.BitmapSource image, string path)
    {
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
        using var feed = File.Create(path);
        encoder.Save(feed);
    }

    /// <summary>La part de pixels sensiblement plus clairs que le fond : une page qui n'a
    /// rien peint en a quasiment zéro.</summary>
    private static double Ink(System.Windows.Media.Imaging.BitmapSource image)
    {
        var width = image.PixelWidth;
        var height = image.PixelHeight;
        var bytes = new byte[width * height * 4];
        image.CopyPixels(bytes, width * 4, 0);

        var light = 0;
        for (var i = 0; i < bytes.Length; i += 4)
            if (bytes[i] > 90 && bytes[i + 1] > 90 && bytes[i + 2] > 90)
                light++;

        return light / (double)(width * height);
    }

    private static (byte R, byte G, byte B) Pixel(System.Windows.Media.Imaging.BitmapSource image, int x, int y)
    {
        var bytes = new byte[4];
        image.CopyPixels(new Int32Rect(x, y, 1, 1), bytes, 4, 0);
        return (bytes[2], bytes[1], bytes[0]);
    }

    private sealed class DictationSourceDouble : IDictationListener
    {
        public event Action<string>? AccumulatedTextChanged;
        public event Action<SessionResult>? SessionEnded;

        public void Publish(string text) => AccumulatedTextChanged?.Invoke(text);

        /// <summary>Jamais appelée ici — l'écran ④ se peint sur l'aperçu (§5.5), et c'est
        /// lui qu'on mesure. Le contrat `IDictationListener` exige les deux événements.</summary>
        public void Complete(SessionResult result) => SessionEnded?.Invoke(result);
    }

    private static IEnumerable<VoxLocal.UI.Glass.SquircleBorder> Capsules(OnboardingWindow window)
    {
        var content = (StackPanel)((ContentControl)window.FindName("ScreenSlot")).Content;
        return content.Children.OfType<VoxLocal.UI.Glass.SquircleBorder>();
    }

    private static string LongText(int chars)
    {
        const string pattern = "Bonjour, ceci est ma première dictée et elle continue un moment. ";
        var text = string.Concat(Enumerable.Repeat(pattern, (chars / pattern.Length) + 1));
        return text[..chars];
    }

    /// <summary>
    /// Rend la page HORS ÉCRAN, à la vraie taille de la fenêtre : une mesure prise sans
    /// passe de rendu vaudrait zéro partout. C'est la grille racine qu'on mesure et non la
    /// `Window` elle-même — tant qu'aucune source n'est créée, la fenêtre n'est pas
    /// l'ancêtre visuel de son contenu, et `TransformToAncestor` le refuse.
    /// </summary>
    private static void Disposer(OnboardingWindow window)
    {
        var root = Root(window);
        root.Measure(new Size(Width, Height));
        root.Arrange(new Rect(0, 0, Width, Height));
        root.UpdateLayout();
    }

    private static Grid Root(OnboardingWindow window) => (Grid)window.FindName("Root");

    /// <summary>
    /// Vide la file du dispatcher. Le texte de la session arrive d'un fil d'arrière-plan et
    /// l'écran ④ le marshale (`Dispatcher.BeginInvoke`) : sans ce vidage, `UpdateLayout` ne
    /// verrait jamais le texte, et le test mesurerait un écran vide en croyant mesurer une
    /// dictée de 623 caractères. C'est exactement le piège que ce fichier doit éviter.
    /// </summary>
    private static void Clear()
        => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);

    private static double Top(FrameworkElement element, OnboardingWindow window)
        => element.TransformToAncestor(Root(window)).Transform(new Point(0, 0)).Y;

    private static double Bottom(FrameworkElement element, OnboardingWindow window)
        => Top(element, window) + element.ActualHeight;

    private static OnboardingWindow ReadingsWindow()
    {
        var window = new OnboardingWindow(0) { Width = Width, Height = Height };
        Disposer(window);
        return window;
    }

    private static void OnAStaThread(Action action)
    {
        Exception? captured = null;
        var thread = new Thread(() =>
        {
            try
            {
                SynchronizationContext.SetSynchronizationContext(
                    new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));

                if (Application.Current is null)
                {
                    var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    app.Resources.MergedDictionaries.Add(new ResourceDictionary
                    {
                        Source = new Uri("pack://application:,,,/VoxLocal;component/UI/Glass/Theme.xaml"),
                    });
                }

                // Sans les jetons de couleur, tous les `DynamicResource` seraient vides et
                // le rendu ne prouverait rien (`CLAUDE.md`, pièges vérifiés).
                VoxLocal.UI.Glass.GlassTheme.Initialize();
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
        Assert.True(thread.Join(TimeSpan.FromSeconds(90)), "Le thread STA ne s'est pas terminé.");
        if (captured is not null) throw captured;
    }
}
