// Tests/ParcoursRenduTests.cs — le RENDU du parcours (§17.2, §17.10 point 15 ; constats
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
public class ParcoursRenduTests
{
    /// <summary>Les mesures de la fenêtre du parcours (§17.1) : elle ne se redimensionne
    /// pas, et c'est dans ces 760 × 720 que tout doit tenir.</summary>
    private const double Largeur = 760;
    private const double Hauteur = 720;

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
        SurUnThreadSta(() =>
        {
            var source = new SourceDeDicteeDouble();
            var fenetre = Fenetre();
            fenetre.Essai = new OnboardingTrial(_log, source);
            fenetre.Afficher(OnboardingScreen.Dictee);
            Disposer(fenetre);

            source.Publier(TexteLong(623));
            Vider();
            Disposer(fenetre);

            // La garde du test lui-même : si le texte n'était pas arrivé, tout ce qui
            // suit mesurerait un écran vide et ne prouverait rien.
            var contenu = (StackPanel)((ContentControl)fenetre.FindName("Contenu")).Content;
            var affiche = (TextBlock)contenu.Children.OfType<ScrollViewer>().Single().Content;
            Assert.Equal(623, affiche.Text.Length);

            var bouton = (Button)fenetre.FindName("BoutonPrincipal");
            var passer = (Button)fenetre.FindName("PasserBouton");

            var basDuBouton = Bas(bouton, fenetre);
            Assert.True(basDuBouton <= Hauteur,
                        $"« Continuer » déborde : son bas est à y = {basDuBouton:F0} pour {Hauteur:F0} px.");
            Assert.True(bouton.ActualHeight > 0, "« Continuer » n'est plus rendu du tout.");
            Assert.True(Bas(passer, fenetre) <= Hauteur, "« Passer » déborde de la fenêtre.");
        });
    }

    /// <summary>
    /// Et l'échelle : dix fois le volume du rapport ne change rien. La zone est BORNÉE —
    /// ce qui déborde défile, à l'intérieur de l'écran qui le produit.
    /// </summary>
    [Fact]
    public void Meme_une_dictee_dix_fois_plus_longue_laisse_les_sorties_visibles()
    {
        SurUnThreadSta(() =>
        {
            var source = new SourceDeDicteeDouble();
            var fenetre = Fenetre();
            fenetre.Essai = new OnboardingTrial(_log, source);
            fenetre.Afficher(OnboardingScreen.Dictee);
            Disposer(fenetre);

            source.Publier(TexteLong(6_500));
            Vider();
            Disposer(fenetre);

            var bouton = (Button)fenetre.FindName("BoutonPrincipal");
            Assert.True(Bas(bouton, fenetre) <= Hauteur);

            // Le texte n'a pas été tronqué : il est entier dans une zone qui défile.
            var contenu = (StackPanel)((ContentControl)fenetre.FindName("Contenu")).Content;
            var defilement = contenu.Children.OfType<ScrollViewer>().Single();
            Assert.True(defilement.ActualHeight <= 231,
                        $"zone non bornée : h={defilement.ActualHeight:F0}");
            Assert.True(defilement.ExtentHeight > defilement.ViewportHeight,
                        $"extent={defilement.ExtentHeight:F0} viewport={defilement.ViewportHeight:F0} "
                        + $"h={defilement.ActualHeight:F0} texte={((TextBlock)defilement.Content).ActualHeight:F0}");
        });
    }

    /// <summary>Le contenu du gabarit est borné pour TOUS les écrans, pas seulement pour
    /// celui qui a montré le défaut (§17.10 point 15).</summary>
    [Fact]
    public void Le_contenu_du_gabarit_est_borne_sur_tous_les_ecrans()
    {
        SurUnThreadSta(() =>
        {
            var fenetre = Fenetre();
            var contenu = (ContentControl)fenetre.FindName("Contenu");
            Assert.True(contenu.MaxHeight <= 340, "le contenu du gabarit n'est plus borné.");

            foreach (var ecran in Enum.GetValues<OnboardingScreen>())
            {
                fenetre.Afficher(ecran);
                Disposer(fenetre);

                var bouton = (Button)fenetre.FindName("BoutonPrincipal");
                Assert.True(Bas(bouton, fenetre) <= Hauteur, $"le bouton déborde à l'écran {ecran}.");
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
        SurUnThreadSta(() =>
        {
            var fenetre = Fenetre();
            fenetre.Afficher(OnboardingScreen.Micro);
            Disposer(fenetre);

            var contenu = (StackPanel)((ContentControl)fenetre.FindName("Contenu")).Content;
            var onde = contenu.Children.OfType<OndeDuMicro>().Single();

            Assert.Equal(440, onde.Width);
            Assert.Equal(96, onde.Height);
            Assert.Empty(contenu.Children.OfType<LevelMeter>());
        });
    }

    /// <summary>L'onde ne bouge que si la voix bouge : au silence, elle est plate. Une
    /// animation autonome montrerait quelque chose devant un micro muet.</summary>
    [Theory]
    [InlineData(0.0)]
    [InlineData(0.5)]
    [InlineData(1.0)]
    public void L_onde_ne_repose_que_sur_le_niveau_mesure(double niveau)
    {
        var parts = Enumerable.Range(0, OndeDuMicro.NombreDeBarres)
            .Select(i => OndeDuMicro.PartDeLaBarre(i, OndeDuMicro.NombreDeBarres, niveau))
            .ToList();

        Assert.All(parts, p => Assert.InRange(p, OndeDuMicro.PlancherVisuel, 1.0));

        // La forme est la même à tous les niveaux — c'est une onde, pas un décor : le
        // centre monte plus haut que les bords, et rien d'autre que le niveau ne bouge.
        Assert.True(parts[OndeDuMicro.NombreDeBarres / 2] > parts[0]);
        Assert.True(parts[OndeDuMicro.NombreDeBarres / 2] > parts[^1]);

        if (niveau <= 0)
        {
            // Silence : l'onde est BASSE — sa crête ne dépasse pas la part de repos.
            Assert.All(parts, p => Assert.True(p <= OndeDuMicro.PartAuRepos + 1e-9,
                                               $"une barre monte à {p:P0} devant un micro muet."));
            return;
        }

        // Voix : elle se soulève réellement au-dessus du repos.
        Assert.True(parts[OndeDuMicro.NombreDeBarres / 2] > OndeDuMicro.PartAuRepos);
    }

    /// <summary>Un niveau aberrant ne fait pas sortir l'onde de sa boîte : une valeur
    /// hors bornes est ramenée dedans, jamais une exception (même doctrine que
    /// <see cref="MicCheck.Verdict"/>).</summary>
    [Theory]
    [InlineData(-5.0)]
    [InlineData(12.0)]
    [InlineData(double.NaN)]
    public void Un_niveau_aberrant_ne_fait_pas_sortir_l_onde_de_sa_boite(double niveau)
    {
        foreach (var i in new[] { 0, OndeDuMicro.NombreDeBarres / 2, OndeDuMicro.NombreDeBarres - 1 })
        {
            var part = OndeDuMicro.PartDeLaBarre(i, OndeDuMicro.NombreDeBarres, niveau);
            Assert.InRange(part, OndeDuMicro.PlancherVisuel, 1.0);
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
        for (var i = 0; i < OndeDuMicro.NombreDeBarres; i++)
        {
            Assert.Equal(OndeDuMicro.PartDeLaBarre(i, OndeDuMicro.NombreDeBarres, 0.42),
                         OndeDuMicro.PartDeLaBarre(i, OndeDuMicro.NombreDeBarres, 0.42), 12);
        }

        Assert.DoesNotContain(
            typeof(OndeDuMicro).GetMethod(nameof(OndeDuMicro.PartDeLaBarre))!.GetParameters(),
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
    public void Les_capuchons_reprennent_les_deux_gabarits_de_la_maquette(string? capuchon, double attendue)
        => Assert.Equal(attendue, OnboardingHotkey.LargeurDuCapuchon(capuchon));

    /// <summary>Et la vue les pose : deux capuchons de largeurs DIFFÉRENTES pour
    /// « Ctrl + ² ».</summary>
    [Fact]
    public void La_vue_pose_des_capuchons_de_largeurs_differentes()
    {
        SurUnThreadSta(() =>
        {
            var fenetre = Fenetre();
            fenetre.LibelleRaccourciDicter = "Ctrl + ²";
            fenetre.Afficher(OnboardingScreen.Touche);
            Disposer(fenetre);

            var contenu = (StackPanel)((ContentControl)fenetre.FindName("Contenu")).Content;
            var rangee = contenu.Children.OfType<StackPanel>().First();
            var capuchons = rangee.Children.OfType<ContentControl>().ToList();

            Assert.Equal(2, capuchons.Count);
            Assert.Equal(136, capuchons[0].MinWidth);
            Assert.Equal(88, capuchons[1].MinWidth);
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
        SurUnThreadSta(() =>
        {
            var fenetre = Fenetre();
            var frontiere = (TextBlock)fenetre.FindName("FrontiereTexte");

            fenetre.Afficher(OnboardingScreen.Ia);
            Disposer(fenetre);
            Assert.Equal(Visibility.Visible, frontiere.Visibility);

            // Sous le bouton, et non glissée dans le contenu au-dessus de lui.
            var bouton = (Button)fenetre.FindName("BoutonPrincipal");
            Assert.True(Haut(frontiere, fenetre) > Bas(bouton, fenetre),
                        "la frontière n'est plus sous le bouton (maquette `Ia.dc.html`).");
            Assert.True(Bas(frontiere, fenetre) <= Hauteur);

            foreach (var autre in new[] { OnboardingScreen.Bonjour, OnboardingScreen.Gestes, OnboardingScreen.Pret })
            {
                fenetre.Afficher(autre);
                Disposer(fenetre);
                Assert.Equal(Visibility.Collapsed, frontiere.Visibility);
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
        SurUnThreadSta(() =>
        {
            var fenetre = Fenetre();

            fenetre.Etat = new OnboardingState(ModelePret: false, RaccourciEnConflit: false, IaConfiguree: false);
            fenetre.Afficher(OnboardingScreen.Pret);
            Disposer(fenetre);
            Assert.Empty(Capsules(fenetre));

            fenetre.Etat = fenetre.Etat with { ModelePret = true };
            fenetre.Afficher(OnboardingScreen.Pret);
            Disposer(fenetre);

            var capsule = Assert.Single(Capsules(fenetre));

            // Le badge reste CLAIR même sur le fond sombre du parcours (§7.10.11).
            var fond = Assert.IsType<SolidColorBrush>(capsule.Background);
            Assert.True(fond.Color.R > 0xE0 && fond.Color.G > 0xE0 && fond.Color.B > 0xE0,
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
        var dossier = Path.Combine(Path.GetTempPath(), "voxlocal-parcours-rendus");
        Directory.CreateDirectory(dossier);

        SurUnThreadSta(() =>
        {
            var fenetre = Fenetre();
            fenetre.Etat = new OnboardingState(ModelePret: true, RaccourciEnConflit: false,
                                               IaConfiguree: true, RetoucheActive: true);

            foreach (var ecran in Enum.GetValues<OnboardingScreen>())
            {
                fenetre.Afficher(ecran);
                Disposer(fenetre);

                var image = Peindre(fenetre);
                Ecrire(image, Path.Combine(dossier, $"{(int)ecran:000}-{ecran}.png"));

                Assert.True(Encre(image) > 0.01,
                            $"l'écran {ecran} se rend pratiquement vide ({Encre(image):P1} d'encre).");

                var contenu = (StackPanel)((ContentControl)fenetre.FindName("Contenu")).Content;

                // Trois écrans changent d'allure une fois qu'on s'en sert : on les rend une
                // seconde fois dans cet état, pour que le résultat se juge à l'œil aussi.
                if (ecran == OnboardingScreen.Micro)
                {
                    var onde = contenu.Children.OfType<OndeDuMicro>().Single();
                    onde.Level = 0.62;
                    Disposer(fenetre);

                    var avecVoix = Peindre(fenetre);
                    Ecrire(avecVoix, Path.Combine(dossier, "001b-Micro-avec-voix.png"));
                    Assert.True(Encre(avecVoix) > Encre(image),
                                "l'onde ne se soulève pas quand une voix arrive.");
                }

                if (ecran == OnboardingScreen.Ia)
                {
                    contenu.Children.OfType<Button>()
                        .Single(b => (ChoixIa?)b.Tag == ChoixIa.Claude)
                        .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    Disposer(fenetre);
                    Ecrire(Peindre(fenetre), Path.Combine(dossier, "004b-Ia-champ-de-cle.png"));
                }

                if (ecran == OnboardingScreen.Dictee)
                {
                    var source = new SourceDeDicteeDouble();
                    fenetre.Essai = new OnboardingTrial(_log, source);
                    fenetre.SignalerLeMoteur(true);
                    source.Publier(TexteLong(623));
                    Vider();
                    Disposer(fenetre);
                    Ecrire(Peindre(fenetre), Path.Combine(dossier, "003b-Dictee-longue.png"));
                }
            }
        });
    }

    /// <summary>Le fond du parcours est SOMBRE (§7.10.1, exception bornée) : c'est le seul
    /// endroit de VoxLocal où il l'est, et le rendu doit le montrer.</summary>
    [Fact]
    public void Le_fond_du_parcours_est_sombre_comme_l_exception_bornee_le_dit()
    {
        SurUnThreadSta(() =>
        {
            var fenetre = Fenetre();
            fenetre.Afficher(OnboardingScreen.Bonjour);
            Disposer(fenetre);

            var image = Peindre(fenetre);
            var coin = Pixel(image, 6, 6);

            Assert.True(coin.R < 60 && coin.G < 60 && coin.B < 70,
                        $"le coin de la page n'est pas sombre : #{coin.R:X2}{coin.G:X2}{coin.B:X2}");
        });
    }

    // ────────────────────────────────────────────────────────────────────────── outillage

    private static System.Windows.Media.Imaging.RenderTargetBitmap Peindre(OnboardingWindow fenetre)
    {
        var cible = new System.Windows.Media.Imaging.RenderTargetBitmap(
            (int)Largeur, (int)Hauteur, 96, 96, PixelFormats.Pbgra32);
        cible.Render(Racine(fenetre));
        return cible;
    }

    private static void Ecrire(System.Windows.Media.Imaging.BitmapSource image, string chemin)
    {
        var encodeur = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encodeur.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
        using var flux = File.Create(chemin);
        encodeur.Save(flux);
    }

    /// <summary>La part de pixels sensiblement plus clairs que le fond : une page qui n'a
    /// rien peint en a quasiment zéro.</summary>
    private static double Encre(System.Windows.Media.Imaging.BitmapSource image)
    {
        var largeur = image.PixelWidth;
        var hauteur = image.PixelHeight;
        var octets = new byte[largeur * hauteur * 4];
        image.CopyPixels(octets, largeur * 4, 0);

        var clairs = 0;
        for (var i = 0; i < octets.Length; i += 4)
            if (octets[i] > 90 && octets[i + 1] > 90 && octets[i + 2] > 90)
                clairs++;

        return clairs / (double)(largeur * hauteur);
    }

    private static (byte R, byte G, byte B) Pixel(System.Windows.Media.Imaging.BitmapSource image, int x, int y)
    {
        var octets = new byte[4];
        image.CopyPixels(new Int32Rect(x, y, 1, 1), octets, 4, 0);
        return (octets[2], octets[1], octets[0]);
    }

    private sealed class SourceDeDicteeDouble : IEcouteDeDictee
    {
        public event Action<string>? AccumulatedTextChanged;
        public event Action<SessionResult>? SessionEnded;

        public void Publier(string texte) => AccumulatedTextChanged?.Invoke(texte);

        /// <summary>Jamais appelée ici — l'écran ④ se peint sur l'aperçu (§5.5), et c'est
        /// lui qu'on mesure. Le contrat `IEcouteDeDictee` exige les deux événements.</summary>
        public void Terminer(SessionResult resultat) => SessionEnded?.Invoke(resultat);
    }

    private static IEnumerable<VoxLocal.UI.Glass.SquircleBorder> Capsules(OnboardingWindow fenetre)
    {
        var contenu = (StackPanel)((ContentControl)fenetre.FindName("Contenu")).Content;
        return contenu.Children.OfType<VoxLocal.UI.Glass.SquircleBorder>();
    }

    private static string TexteLong(int caracteres)
    {
        const string motif = "Bonjour, ceci est ma première dictée et elle continue un moment. ";
        var texte = string.Concat(Enumerable.Repeat(motif, (caracteres / motif.Length) + 1));
        return texte[..caracteres];
    }

    /// <summary>
    /// Rend la page HORS ÉCRAN, à la vraie taille de la fenêtre : une mesure prise sans
    /// passe de rendu vaudrait zéro partout. C'est la grille racine qu'on mesure et non la
    /// `Window` elle-même — tant qu'aucune source n'est créée, la fenêtre n'est pas
    /// l'ancêtre visuel de son contenu, et `TransformToAncestor` le refuse.
    /// </summary>
    private static void Disposer(OnboardingWindow fenetre)
    {
        var racine = Racine(fenetre);
        racine.Measure(new Size(Largeur, Hauteur));
        racine.Arrange(new Rect(0, 0, Largeur, Hauteur));
        racine.UpdateLayout();
    }

    private static Grid Racine(OnboardingWindow fenetre) => (Grid)fenetre.FindName("Root");

    /// <summary>
    /// Vide la file du dispatcher. Le texte de la session arrive d'un fil d'arrière-plan et
    /// l'écran ④ le marshale (`Dispatcher.BeginInvoke`) : sans ce vidage, `UpdateLayout` ne
    /// verrait jamais le texte, et le test mesurerait un écran vide en croyant mesurer une
    /// dictée de 623 caractères. C'est exactement le piège que ce fichier doit éviter.
    /// </summary>
    private static void Vider()
        => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);

    private static double Haut(FrameworkElement element, OnboardingWindow fenetre)
        => element.TransformToAncestor(Racine(fenetre)).Transform(new Point(0, 0)).Y;

    private static double Bas(FrameworkElement element, OnboardingWindow fenetre)
        => Haut(element, fenetre) + element.ActualHeight;

    private static OnboardingWindow Fenetre()
    {
        var fenetre = new OnboardingWindow(0) { Width = Largeur, Height = Hauteur };
        Disposer(fenetre);
        return fenetre;
    }

    private static void SurUnThreadSta(Action action)
    {
        Exception? capturee = null;
        var fil = new Thread(() =>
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
                capturee = ex;
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });

        fil.SetApartmentState(ApartmentState.STA);
        fil.Start();
        Assert.True(fil.Join(TimeSpan.FromSeconds(90)), "Le thread STA ne s'est pas terminé.");
        if (capturee is not null) throw capturee;
    }
}
