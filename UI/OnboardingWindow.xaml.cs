// UI/OnboardingWindow.xaml.cs — la COQUILLE du parcours de premier lancement (§17.1, §17.2).
//
// Ce fichier ne décide de rien : toute la navigation est dans `OnboardingFlow` (§17.3),
// une fonction pure testée sans fenêtre. Ici, seulement le gabarit — bandeau, titre, une
// ligne de sous-titre, l'emplacement du contenu, un bouton, les points de progression —
// et l'obéissance à ce que la fonction rend.
//
// Le contenu des écrans (langue, micro, touche, dictée, IA, gestes) est posé par les lots
// suivants dans `Contenu` : la coquille leur laisse cet emplacement et rien d'autre.

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using VoxLocal.Core;
using VoxLocal.Models;
using VoxLocal.Resources;
using VoxLocal.Services;

namespace VoxLocal.UI;

/// <summary>
/// La fenêtre unique du parcours de premier lancement (§17.1) : elle change de page, elle
/// ne se démultiplie pas. Fond sombre sans chrome — exception bornée au §7.10.1.
/// </summary>
public partial class OnboardingWindow : Window
{
    private readonly List<Rectangle> _points = new();
    private OnboardingScreen _ecran;
    private TextBlock? _alerte;

    /// <summary>
    /// Construit la fenêtre et se place à l'étape de reprise (§17.7) : tuer l'application
    /// au troisième écran ne renvoie pas au premier. La valeur vient de
    /// <c>onboarding.step</c> ; <see cref="OnboardingFlow.Reprendre"/> la borne.
    /// </summary>
    public OnboardingWindow(int etapeDeReprise)
    {
        InitializeComponent();
        ConstruireLesPoints();
        AnimerLAura();
        Afficher(OnboardingFlow.Reprendre(etapeDeReprise));
    }

    /// <summary>L'écran affiché — lecture seule pour l'extérieur : on navigue par
    /// <see cref="OnboardingFlow"/>, jamais en écrivant l'écran courant.</summary>
    internal OnboardingScreen EcranCourant => _ecran;

    /// <summary>
    /// L'état de la machine dont dépendent les sauts conditionnels du §17.3 (modèle prêt,
    /// raccourci en conflit, IA configurée). Les lots suivants le tiennent à jour ; la
    /// coquille ne fait que le passer à <see cref="OnboardingFlow.NextStep"/>.
    /// </summary>
    internal OnboardingState Etat { get; set; }

    /// <summary>
    /// Le libellé du raccourci de dictée, tel que la disposition clavier le rend (§6.1) —
    /// jamais un « Ctrl + ² » codé en dur dans la vue : sur une disposition non française,
    /// le capuchon dirait faux (§17.4, ③).
    /// </summary>
    internal string LibelleRaccourciDicter { get; set; } = HotkeySettings.CreateDefault().Display;

    /// <summary>Appelé à chaque changement d'écran, avec l'étape à persister (§17.7).
    /// La coquille n'écrit rien elle-même : l'écriture passe par le chemin du §9.7.</summary>
    internal Action<OnboardingScreen>? SurChangementDEcran { get; set; }

    /// <summary>
    /// L'écran ① (§17.4, ①) : la langue retenue et le départ du téléchargement du modèle.
    /// Toute la décision est là-bas, la fenêtre ne fait que la dire — et elle tolère son
    /// absence : la coquille se construit et s'affiche même quand l'appelant ne l'a pas
    /// encore câblée (§17.1).
    /// </summary>
    internal OnboardingWelcome? Accueil { get; set; }

    // --------------------------------------------------------------------- le gabarit

    /// <summary>Pose un écran dans le gabarit commun (§17.2) : seuls les textes, le
    /// contenu, la disponibilité de « Passer » et le point allumé changent.</summary>
    internal void Afficher(OnboardingScreen ecran)
    {
        _ecran = ecran;

        var (titre, sousTitre, bouton) = OnboardingFlow.Libelles(ecran);
        TitreTexte.Text = Composer(titre);
        SousTitreTexte.Text = Composer(sousTitre);
        BoutonPrincipal.Content = Loc.T(bouton);

        // Relu à CHAQUE écran, et pas seulement posé par `{loc:T}` à la construction :
        // l'écran ① change la langue en cours de route, et c'est le seul moment où elle
        // change sans redémarrage (§18.3). Le bandeau, lui, porte un nom propre.
        PasserBouton.Content = Loc.T("Parcours_Passer");

        // Le contenu du gabarit (§17.2) — l'emplacement que chaque écran remplit.
        Contenu.Content = ecran == OnboardingScreen.Bonjour ? ConstruireLeChoixDeLangue() : null;

        // §17.6 : « Passer » sur tous les écrans SAUF le dernier. Retiré, pas grisé.
        PasserBouton.Visibility = OnboardingFlow.PasserDisponible(ecran)
            ? Visibility.Visible
            : Visibility.Collapsed;

        AllumerLePoint(OnboardingFlow.PointActif(ecran));
        SurChangementDEcran?.Invoke(ecran);
    }

    /// <summary>Résout une clé du catalogue (§18.1) en comblant, le cas échéant, le trou
    /// du libellé de raccourci — les seules clés à trou du gabarit (§17.4).</summary>
    private string Composer(string cle)
        => cle.EndsWith("_Format", StringComparison.Ordinal)
            ? Loc.F(cle, LibelleRaccourciDicter)
            : Loc.T(cle);

    private void OnSuivantClick(object sender, RoutedEventArgs e)
    {
        // ⑦ est terminal : le bouton n'y navigue plus, il rend la main (§17.4, ⑦). La
        // fermeture de la fenêtre appartient à l'appelant, qui pose alors l'application
        // dans la zone de notification (§11).
        if (_ecran == OnboardingScreen.Pret)
        {
            Close();
            return;
        }

        Quitter(_ecran);
        Afficher(OnboardingFlow.NextStep(_ecran, Etat));
    }

    private void OnPasserClick(object sender, RoutedEventArgs e)
    {
        Quitter(_ecran);
        Afficher(OnboardingFlow.Passer(_ecran));
    }

    /// <summary>
    /// Ce que la SORTIE d'un écran déclenche. Pour l'écran ① : le départ du téléchargement
    /// du modèle (§17.4, ①), par « Continuer » comme par « Passer » — « Passer » n'annule
    /// pas le téléchargement, sans lequel l'application ne transcrirait rien (§17.6).
    /// <see cref="OnboardingWelcome.Quitter"/> porte le « exactement une fois ».
    /// </summary>
    private void Quitter(OnboardingScreen ecran)
    {
        if (ecran == OnboardingScreen.Bonjour) Accueil?.Quitter();
    }

    // ------------------------------------------------------- ① le choix de la langue

    /// <summary>
    /// Les langues de l'écran ① (§17.4, ①) : la liste vient de
    /// <see cref="OnboardingWelcome.LanguesOffertes"/>, jamais d'un balisage qu'il faudrait
    /// rouvrir pour en ajouter une (§18.1). Le nom d'une langue s'écrit dans sa propre
    /// langue : ces deux clés-là ne se traduisent pas.
    /// </summary>
    private StackPanel ConstruireLeChoixDeLangue()
    {
        var panneau = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        var retenue = Accueil?.LangueRetenue ?? Loc.Culture.TwoLetterISOLanguageName;

        foreach (var langue in OnboardingWelcome.LanguesOffertes)
        {
            var ligne = new Button
            {
                Style = (Style)FindResource("Parcours.Langue"),
                Content = Loc.T("Parcours_Langue_" + langue),
                Tag = langue,
            };
            Marquer(ligne, string.Equals(langue, retenue, StringComparison.OrdinalIgnoreCase));
            ligne.Click += OnLangueClick;
            panneau.Children.Add(ligne);
        }

        // L'alerte d'écriture ratée : construite masquée, elle ne s'efface jamais toute
        // seule une fois montrée (§9.7, `PersistAnnouncement.FadesAway`).
        _alerte = new TextBlock
        {
            Style = (Style)FindResource("Parcours.Alerte"),
            Visibility = Visibility.Collapsed,
        };
        panneau.Children.Add(_alerte);
        return panneau;
    }

    private void OnLangueClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button ligne || ligne.Tag is not string langue) return;

        // Rien ne bascule tant que l'écriture n'a pas réussi : c'est le contrat de
        // `Choisir` (§9.7), l'écran ne fait que le DIRE. Une écriture ratée n'annonce
        // jamais la langue comme retenue.
        var ecriture = Accueil?.Choisir(langue) ?? PersistResult.Ok;

        if (ecriture.Succeeded)
        {
            // Tout l'écran est rerendu dans la langue retenue — c'est le seul moment où
            // la langue change sans redémarrage (§18.3).
            Afficher(_ecran);
            return;
        }

        if (_alerte is null) return;
        _alerte.Text = Loc.T("Parcours_Bonjour_NonRetenue");
        _alerte.Visibility = Visibility.Visible;
    }

    /// <summary>L'état « retenue » d'une ligne de langue (maquette `Main.dc.html`) : posé sur
    /// l'instance, que le gabarit relaie par `TemplateBinding`.</summary>
    private static void Marquer(Button ligne, bool retenue)
    {
        ligne.Background = new SolidColorBrush(retenue
            ? Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF)
            : Color.FromArgb(0x0B, 0xFF, 0xFF, 0xFF));
        ligne.BorderBrush = new SolidColorBrush(retenue
            ? Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)
            : Colors.Transparent);
        ligne.Foreground = new SolidColorBrush(retenue
            ? Color.FromArgb(0xFF, 0xF7, 0xF9, 0xFC)
            : Color.FromArgb(0x99, 0xF7, 0xF9, 0xFC));
        ligne.FontWeight = retenue ? FontWeights.SemiBold : FontWeights.Normal;
    }

    // Sans chrome, il n'y a pas de barre de titre à saisir : le fond en tient lieu.
    private void OnFondPresse(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    // ---------------------------------------------------------- points de progression

    private void ConstruireLesPoints()
    {
        for (var i = 0; i < OnboardingFlow.NombreDePoints; i++)
        {
            var point = new Rectangle
            {
                Height = 4,
                Width = 4,
                RadiusX = 2,
                RadiusY = 2,
                Margin = new Thickness(3.5, 0, 3.5, 0),
                Fill = new SolidColorBrush(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF)),
            };
            _points.Add(point);
            Points.Children.Add(point);
        }
    }

    /// <summary>Allume un point, ou masque la rangée quand l'écran n'en porte pas
    /// (<c>-1</c> : le dernier écran, §17.2).</summary>
    private void AllumerLePoint(int actif)
    {
        Points.Visibility = actif < 0 ? Visibility.Collapsed : Visibility.Visible;

        for (var i = 0; i < _points.Count; i++)
        {
            var allume = i == actif;
            _points[i].Width = allume ? 18 : 4;
            _points[i].Fill = new SolidColorBrush(allume
                ? Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)
                : Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF));
        }
    }

    // ------------------------------------------------------------------- le dégradé

    /// <summary>
    /// Les quatre masses d'aura respirent aux mêmes places sur tous les écrans (§17.2).
    /// Des horloges qui ne s'arrêtent jamais sont une dette connue (Annexe D 116, §7.11.3) :
    /// ici elles sont bornées par la vie de la fenêtre, qui se ferme au bout du parcours et
    /// ne se rouvre pas.
    /// </summary>
    private void AnimerLAura()
    {
        Respirer(Aura1Decalage, Aura1Echelle, 110, 64, 1.00, 1.16, 21);
        Respirer(Aura2Decalage, Aura2Echelle, 70, -56, 1.00, 1.18, 26);
        Respirer(Aura3Decalage, Aura3Echelle, -88, 50, 1.12, 0.94, 24);
        Respirer(Aura4Decalage, Aura4Echelle, -68, -40, 1.06, 0.90, 19);
    }

    private static void Respirer(
        TranslateTransform decalage, ScaleTransform echelle,
        double dx, double dy, double de, double vers, double secondes)
    {
        var duree = new Duration(TimeSpan.FromSeconds(secondes));
        var douceur = new SineEase { EasingMode = EasingMode.EaseInOut };

        Animer(decalage, TranslateTransform.XProperty, 0, dx, duree, douceur);
        Animer(decalage, TranslateTransform.YProperty, 0, dy, duree, douceur);
        Animer(echelle, ScaleTransform.ScaleXProperty, de, vers, duree, douceur);
        Animer(echelle, ScaleTransform.ScaleYProperty, de, vers, duree, douceur);
    }

    private static void Animer(
        Transform cible, DependencyProperty propriete,
        double de, double vers, Duration duree, IEasingFunction douceur)
        => cible.BeginAnimation(propriete, new DoubleAnimation(de, vers, duree)
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = douceur,
        });
}
