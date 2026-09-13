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

namespace VoxLocal.UI;

/// <summary>
/// La fenêtre unique du parcours de premier lancement (§17.1) : elle change de page, elle
/// ne se démultiplie pas. Fond sombre sans chrome — exception bornée au §7.10.1.
/// </summary>
public partial class OnboardingWindow : Window
{
    private readonly List<Rectangle> _points = new();
    private OnboardingScreen _ecran;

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

        Afficher(OnboardingFlow.NextStep(_ecran, Etat));
    }

    private void OnPasserClick(object sender, RoutedEventArgs e)
        => Afficher(OnboardingFlow.Passer(_ecran));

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
