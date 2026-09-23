// UI/NoteBubbleWindow.Reveal.cs — actions révélées au survol de la bulle (§7.9.7).
// Découpe mécanique par région « ─── » extraite de NoteBubbleWindow.xaml.cs
// (lot K, audit du 29/07/2026, §2-O4) — déplacement pur, aucun changement de comportement.
// Constructeur, OnSourceInitialized et InitializeComponent restent dans le fichier principal.
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using VoxLocal.Core;
using VoxLocal.Native;
using VoxLocal.Services;
using VoxLocal.UI.Glass;

namespace VoxLocal.UI;

public partial class NoteBubbleWindow : Window
{
    // ─── Actions révélées au survol (§7.9.7, v1.8) ───────────────────────────

    /// <summary>Retard à la RETOMBÉE seulement. Un passage de souris au-dessus d'une pile
    /// ne doit pas laisser cinq cartes grandir puis rétrécir dans son sillage ; la
    /// révélation, elle, est immédiate — c'est une réponse à un geste.</summary>
    private DispatcherTimer? _actionsTimer;

    /// <summary>Vrai quand la rangée d'actions occupe sa place dans la mise en page.</summary>
    private bool _actionsRevealed = true;

    /// <summary>Vrai le temps d'un déplacement : le repli en jeton (§7.10.13, point 5)
    /// l'emporte alors sur tout le reste, y compris sur les cas forcés ci-dessous.</summary>
    private bool _movingWindow;

    /// <summary>
    /// Ce qui force l'affichage, survol ou non. Quatre cas, tous des situations où cacher
    /// la rangée reviendrait à cacher ce que la bulle attend :
    ///
    /// • une **proposition d'action en attente** (§7.14.5) — « Exécuter maintenant » EST
    ///   le message, et une confirmation invisible n'est pas une confirmation ;
    /// • une **opération en cours** (§7.12.5) — « Fermer » doit rester atteignable pour
    ///   l'abandonner ;
    /// • une **édition** (§7.9.3) — l'utilisateur est dedans, ce n'est pas du repos ;
    /// • un **toast affiché** — il partage la rangée 3 (§7.9.7). Sans cette clause il en
    ///   deviendrait le seul occupant et redéfinirait la hauteur de la carte, ce que le
    ///   toast avait précisément été introduit pour ne plus faire.
    /// </summary>
    private bool ActionsForced
        => IsBusy || _editing || _pendingProposal is not null
           || Toast.Visibility == Visibility.Visible;

    /// <summary>Point de décision UNIQUE. À appeler à chaque bascule des états ci-dessus :
    /// une rangée cachée qui devait rester visible ne se voit pas en relisant le code,
    /// seulement en manquant un bouton à l'écran.</summary>
    private void RefreshActions()
    {
        if (_closing || _movingWindow) return;

        if (ActionsForced || Root.IsMouseOver)
        {
            _actionsTimer?.Stop();
            ApplyActionsRevealed(true);
            return;
        }

        if (!_actionsRevealed) return;

        if (_actionsTimer is null)
        {
            _actionsTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
            _actionsTimer.Tick += (_, _) =>
            {
                _actionsTimer!.Stop();
                // Rejugé à l'échéance et non à l'armement : l'état a pu changer entre
                // les deux (une retouche lancée juste après la sortie du curseur).
                if (_closing || _movingWindow) return;
                if (ActionsForced || Root.IsMouseOver) return;
                ApplyActionsRevealed(false);
            };
        }
        _actionsTimer.Stop();
        _actionsTimer.Start();
    }

    /// <summary>
    /// `Collapsed` et non `Hidden` : la carte doit vraiment **rétrécir**, sinon on
    /// remplace des boutons par une bande vide et l'écran n'est pas moins chargé.
    ///
    /// Le reflux qui en découle est sûr dans les deux configurations, et ce n'est pas un
    /// hasard : la pile ancre le bord BAS (§7.9.6) donc une bulle empilée grandit vers le
    /// haut, une bulle détachée garde son `Top` donc elle grandit vers le bas — dans les
    /// deux cas le nouveau rectangle CONTIENT l'ancien. Le curseur ne peut donc pas se
    /// retrouver dehors du fait de la révélation, et il n'y a pas d'oscillation
    /// révèle/cache. Inverser l'ancrage de la pile réintroduirait le défaut.
    /// </summary>
    private void ApplyActionsRevealed(bool revealed)
    {
        if (_actionsRevealed == revealed || _closing) return;
        _actionsRevealed = revealed;

        if (!GlassEnvironment.AllowMotion)
        {
            ActionsRow.BeginAnimation(HeightProperty, null);
            ActionsRow.Height = double.NaN;
            ActionsRow.Opacity = 1;
            ActionsRow.Visibility = revealed ? Visibility.Visible : Visibility.Collapsed;
            NotifyLayoutChanged();
            return;
        }

        // La rangée reste VISIBLE pendant toute l'animation, des deux côtés : c'est sa
        // hauteur qui porte le geste. `Collapsed` n'est reposé qu'à l'arrivée, sans quoi
        // il n'y aurait rien à animer.
        ActionsRow.Visibility = Visibility.Visible;
        double to = revealed ? NaturalActionsHeight() : 0;
        double from = ActionsRow.ActualHeight;

        // §7.9.7 (v1.8) — un redimensionnement par image reconstruit TOUT : la fenêtre à
        // couches, la pile optique du verre (`EnsureLayers` est indexé sur la taille) et
        // le flou de l'aura. C'est le poste de coût nº 1 du §7.5, et il est ici
        // incompressible : la carte change réellement de taille.
        //
        // Ce qui l'est, en revanche, c'est tout ce qui tourne À CÔTÉ — et le survol les
        // réveille tous les trois en même temps : ondulation à 24 Hz (`OnMouseEnter` monte
        // le wobble à 1,7), aura à 20 Hz avec son flou, et spéculaire à 30 Hz à chaque
        // mouvement de souris. Trois rendus complets par image, superposés au
        // redimensionnement, sans rien raconter pendant les 170 ms d'une ouverture.
        int generation = ++_actionsGeneration;
        Root.SetMotionSuspended(true);
        Aura.SetMotionSuspended(true);

        // Détente et NON ressort — la leçon du §7.5 : un ressort sur une taille dépasse la
        // cible, et comme `SizeToContent` fait suivre la fenêtre, chaque dépassement est un
        // redimensionnement de fenêtre pour rien. Course courte, aussi : chaque image se
        // paie, et 170 ms suffisent à ne plus lire un saut.
        var grow = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(revealed ? 170 : 150))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        grow.Completed += (_, _) =>
        {
            // Une transition plus récente a pris la main (survol nerveux) : c'est à elle
            // de rendre les horloges, pas à celle-ci, qui les rendrait en plein vol.
            if (generation != _actionsGeneration) return;
            Root.SetMotionSuspended(false);
            Aura.SetMotionSuspended(false);

            if (_closing || _actionsRevealed != revealed) return;

            if (revealed)
            {
                // La hauteur est RELÂCHÉE à l'arrivée. Laisser l'animation la tenir
                // épinglerait la rangée à la valeur mesurée aujourd'hui : « Annuler »
                // apparaissant après une retouche, ou le `WrapPanel` du §7.12.5 passant à
                // deux lignes, seraient rognés par une hauteur figée hier.
                ActionsRow.BeginAnimation(HeightProperty, null);
                ActionsRow.Height = double.NaN;
            }
            else
            {
                ActionsRow.Visibility = Visibility.Collapsed;
            }

            // Le fond n'est rééchantillonné qu'UNE fois, à l'arrivée. Par image, il
            // coûterait un `StretchBlt` + un `DwmFlush` — soit ~14 ms sur les 16 d'une
            // image (§7.10.8). Le reflux de la pile, lui, doit bien suivre chaque image :
            // il est porté par `SizeChanged`, et ne coûte qu'un `SetWindowPos`.
            ReseatBackdrop();
        };
        ActionsRow.BeginAnimation(HeightProperty, grow);

        // L'opacité se règle plus vite que la hauteur et démarre plus tard à la
        // révélation : les boutons se posent dans une place déjà faite, au lieu de
        // grandir avec elle.
        ActionsRow.BeginAnimation(OpacityProperty,
            new DoubleAnimation(revealed ? 1.0 : 0.0, TimeSpan.FromMilliseconds(revealed ? 150 : 120))
            {
                BeginTime = TimeSpan.FromMilliseconds(revealed ? 70 : 0),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            });
    }

    /// <summary>
    /// Hauteur que la rangée réclame une fois dépliée. Mesurée à chaque fois et non mise
    /// en cache : elle change avec les boutons offerts (« Annuler » après une retouche,
    /// « Exécuter »/« Renoncer » pendant une confirmation), et le `WrapPanel` du §7.12.5
    /// bascule sur deux lignes selon la largeur — une constante serait fausse la moitié
    /// du temps.
    ///
    /// Par `UpdateLayout` et non par `Measure` : mesurer un élément de l'arbre hors passe
    /// de layout laisse un état de mesure incohérent derrière soi (même raison qu'au §7.5).
    /// Les deux passes tiennent dans la même opération du répartiteur, donc aucune image
    /// n'est rendue entre elles — rien ne se voit sauter.
    /// </summary>
    private int _actionsGeneration;
    private double _naturalActions = -1;
    private int _naturalActionsKey = -1;

    /// <summary>Signature des boutons réellement offerts. La hauteur de la rangée n'en
    /// dépend que par eux : le `WrapPanel` du §7.12.5 bascule sur deux lignes selon leur
    /// nombre.</summary>
    private int ActionsKey()
    {
        int key = 0;
        foreach (var button in new[] { AiButton, ActButton, ConfirmButton, CancelActionButton,
                                       UndoButton, InsertButton, CopyButton })
            key = (key << 1) | (button.Visibility == Visibility.Visible ? 1 : 0);
        return key;
    }

    private double NaturalActionsHeight()
    {
        int key = ActionsKey();
        if (key == _naturalActionsKey && _naturalActions > 0) return _naturalActions;

        // Deux passes de layout — donc deux redimensionnements de fenêtre — pour une
        // mesure. Acceptable une fois par CONFIGURATION de boutons ; à chaque survol ce
        // serait le double du coût qu'on vient d'essayer de réduire, payé avant même que
        // l'animation démarre.
        double reprise = ActionsRow.ActualHeight;
        ActionsRow.BeginAnimation(HeightProperty, null);
        ActionsRow.Height = double.NaN;
        UpdateLayout();
        double naturelle = ActionsRow.ActualHeight;
        ActionsRow.Height = reprise;
        UpdateLayout();

        _naturalActionsKey = key;
        _naturalActions = naturelle;
        return naturelle;
    }

    /// <summary>Positionné par le gestionnaire : la dernière bulle créée respire.</summary>
    public bool IsNewest { get; set; } = true;

    /// <summary>Fermeture. Idempotente : plusieurs gestes peuvent la déclencher.</summary>
    public void Dismiss()
    {
        if (_closing) return;
        // Fermer pendant une édition VALIDE la saisie — le texte part au presse-papiers
        // ou dans l'historique, jamais aux oubliettes — et surtout rend le premier plan
        // à l'utilisateur : une bulle qui disparaît en gardant le focus laisse le clavier
        // dans le vide. Avant `_closing`, que `EndEdit` respecte.
        if (_editing) EndEdit(commit: true);
        _closing = true;
        _restTimer?.Stop();   // §7.11.3 (P1) : pas de réveil de gel sur une bulle qui s'efface
        // §7.12.5, piège n°9 : une retouche peut être en vol. L'abandonner ici évite
        // qu'elle tente d'écrire dans une fenêtre en train de disparaître.
        _aiCts?.Cancel();
        Aura.Glow(0, 190);
        Root.FadeAura(190);
        var fade = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(190));
        fade.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, fade);
        GlassScale.Animate(RootScale, null, 0.94, 190);
    }

    // Le ressort d'échelle (règle 10.2) est désormais `GlassScale.Animate` (UI/Glass) —
    // badge, bulle et DragLift partageaient le même corps (audit §2-O1).

}
