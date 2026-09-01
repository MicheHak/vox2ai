// UI/AttachmentPreviewWindow.xaml.cs — l'aperçu de la pièce jointe image (§7.13.9).
//
// Ce que cette fenêtre montre, et pourquoi elle existe : pendant la dictée d'une
// question, l'utilisateur doit voir CE QUI PARTIRA avec elle, et pouvoir le défaire.
// Le badge ne peut pas porter cette information — il est désactivable, et muet
// pendant toute la dictée (§7.13.5) — d'où une fenêtre à part (plan 28, §4).
//
// Trois états, et trois seulement (§7.13.9, étapes 5 à 8) :
//   • image fraîche  ⇒ jointe D'OFFICE, vignette pleine et croix pour la retirer ;
//   • image ancienne ou d'âge inconnu ⇒ aperçu GRISÉ, rien ne part sans un clic
//     sur « Joindre » (décision gelée 8) ;
//   • dégradation connue avant l'appel (capacité absente, image illisible, instable
//     ou trop lourde) ⇒ AUCUN pixel affiché, seulement l'avertissement (décision 11).
// Le quatrième cas — pas d'image du tout — n'ouvre pas cette fenêtre : silence complet.
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using VoxLocal.Native;

namespace VoxLocal.UI;

/// <summary>Les trois états de l'aperçu (§7.13.9). L'absence d'image n'en est pas un :
/// elle n'ouvre aucune fenêtre.</summary>
internal enum AttachmentPreviewMode
{
    /// <summary>Image de moins de 60 s : jointe d'office, retirable d'un clic.</summary>
    Jointe,

    /// <summary>Image ancienne ou d'âge inconnu : affichée grisée, jointe seulement
    /// après un clic sur « Joindre ».</summary>
    Grisee,

    /// <summary>Rien à montrer, seulement à dire : la question partira seule.</summary>
    Avertissement,
}

/// <summary>
/// Fenêtre d'aperçu de la pièce jointe image. Non activable et hors Alt+Tab comme le
/// badge et les bulles (§7.2 a), §7.9.3) : elle naît alors qu'une AUTRE fenêtre a le
/// focus, et c'est dans celle-là que la dictée injectera. Aucun champ de saisie non
/// plus — le focus clavier y est impossible par construction.
/// </summary>
public partial class AttachmentPreviewWindow : Window
{
    /// <summary>Opacité de la vignette dans l'état grisé. Assez basse pour se lire
    /// comme « pas encore joint », assez haute pour qu'on reconnaisse l'image qu'on
    /// s'apprête à envoyer.</summary>
    internal const double DimmedOpacity = 0.45;

    /// <summary>Sérialise la décision « joindre ou non » : elle est écrite depuis le
    /// fil d'interface (clic) et lue UNE FOIS en fin de dictée, sous ce même verrou
    /// (décision gelée 10 — pas de fenêtre de grâce, pas de course à arbitrer).</summary>
    private readonly object _gate = new();

    private bool _attached;

    public AttachmentPreviewWindow() => InitializeComponent();

    /// <summary>La pièce jointe partira-t-elle avec la question ? Vrai d'office sur une
    /// image fraîche, faux tant que l'état grisé n'a pas reçu son clic, faux dès que la
    /// croix a été cliquée.</summary>
    internal bool IsAttached
    {
        get { lock (_gate) return _attached; }
        private set { lock (_gate) _attached = value; }
    }

    /// <summary>§7.2 a) : jamais activable, jamais dans Alt+Tab. Une fenêtre d'aperçu
    /// qui prendrait le focus volerait le premier plan à la cible d'injection, et la
    /// dictée en cours atterrirait dans le vide.</summary>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Win32.MakeNoActivateToolWindow(new WindowInteropHelper(this).Handle);
    }

    /// <summary>
    /// Peint l'aperçu dans l'un des trois états. <paramref name="thumbnail"/> n'est lue
    /// que dans les deux premiers ; en <see cref="AttachmentPreviewMode.Avertissement"/>
    /// aucun pixel n'est affiché, même si l'appelant en fournit (§7.13.9, étape 7).
    /// </summary>
    /// <param name="thumbnail">La vignette, déjà décodée en mémoire — jamais un chemin :
    /// l'image n'est jamais écrite sur disque (§13).</param>
    /// <param name="mode">L'état à peindre.</param>
    /// <param name="warning">L'avertissement français à afficher, ou <c>null</c>.</param>
    internal void Render(BitmapSource? thumbnail, AttachmentPreviewMode mode, string? warning)
    {
        bool pixels = mode != AttachmentPreviewMode.Avertissement;

        AttachmentRow.Visibility = pixels ? Visibility.Visible : Visibility.Collapsed;
        Thumb.Source = pixels ? thumbnail : null;

        ApplyAttachment(mode == AttachmentPreviewMode.Jointe);

        WarningText.Text = warning ?? string.Empty;
        WarningText.Visibility = string.IsNullOrEmpty(warning) ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Bascule les deux affordances et l'opacité de la vignette. Point unique :
    /// l'état initial et le clic sur « Joindre » passent tous les deux par ici, sans quoi
    /// l'un des deux chemins finirait par oublier une des trois retouches.</summary>
    private void ApplyAttachment(bool attached)
    {
        IsAttached = attached;
        ThumbFrame.Opacity = attached ? 1.0 : DimmedOpacity;
        Caption.Text = attached
            ? "Image jointe à la question"
            : "Image du presse-papiers — à joindre d'un clic";
        AttachButton.Visibility = attached ? Visibility.Collapsed : Visibility.Visible;
        RemoveButton.Visibility = attached ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>« Joindre » : le clic que réclame l'état grisé (décision gelée 8).</summary>
    private void OnAttachClick(object sender, RoutedEventArgs e) => ApplyAttachment(true);

    /// <summary>La croix : l'image est retirée et l'aperçu se ferme — l'affordance
    /// disparaît exactement quand elle cesse d'agir. La dictée, elle, continue : la
    /// question partira seule.</summary>
    private void OnRemoveClick(object sender, RoutedEventArgs e)
    {
        IsAttached = false;
        Close();
    }
}
