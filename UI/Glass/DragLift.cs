// UI/Glass/DragLift.cs — prise en main d'une fenêtre flottante (§7.10.13).
//
// Le badge (§7.3) et les bulles (§7.9.4) sont la même chose du point de vue du geste :
// des fenêtres AllowsTransparency / Topmost / WS_EX_NOACTIVATE déplacées par DragMove().
// Elles recopiaient déjà `ReseatBackdrop` à l'identique ; la prise en main aurait fait
// une seconde copie. Tout vit donc ici.
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace VoxLocal.UI.Glass;

/// <summary>
/// Réduit une fenêtre flottante pendant qu'on la déplace, et la rend à sa taille en la
/// reposant sur son nouveau décor (§7.10.13).
/// </summary>
public sealed class DragLift
{
    /// <summary>Échelle de préhension. La fenêtre doit rétrécir assez pour se placer
    /// sans masquer sa cible, pas assez pour qu'on cesse de la reconnaître.</summary>
    public const double GrabScale = 0.85;

    private const double GrabMs = 180;      // ressort de morphing (règle 10.2)
    private const double ReleaseMs = 460;   // plus long : la fenêtre se REPOSE
    private const double BlackoutMs = 60;   // §7.10.8 : le temps de la copie GDI
    private const double FadeMs = 140;

    private readonly Window _window;
    private readonly FrameworkElement _plane;
    private readonly ScaleTransform _scale;
    private readonly GlassSurface _surface;
    private readonly AuraLayer? _aura;

    private bool _held;

    /// <summary>Rend faux quand la fenêtre est en train de disparaître : rien ne doit
    /// alors être rééchantillonné ni rematérialisé. La bulle ferme sur une animation
    /// d'opacité (§7.9.3), donc elle est encore visible pendant sa propre fermeture.</summary>
    public Func<bool>? IsAlive { get; init; }

    /// <param name="plane">Racine visuelle de la fenêtre — elle porte l'aura ET le verre.
    /// Ne mettre à l'échelle que la surface laisserait le halo à sa taille pleine,
    /// décollé de la carte (§7.10.13, point 1).</param>
    public DragLift(Window window, FrameworkElement plane, ScaleTransform scale,
                    GlassSurface surface, AuraLayer? aura = null)
    {
        _window = window;
        _plane = plane;
        _scale = scale;
        _surface = surface;
        _aura = aura;
    }

    /// <summary>
    /// Origine de la réduction, normalisée aux dimensions du plan — c'est-à-dire ce que
    /// <see cref="UIElement.RenderTransformOrigin"/> attend.
    ///
    /// Fonction PURE et publique parce qu'elle porte la seule promesse vérifiable du
    /// geste : le pixel sous le curseur reste sous le curseur. Une origine fixe
    /// (0,5 – 0,9 pour une bulle) ferait fuir la poignée sous la main au moment même où
    /// l'utilisateur commence à tirer.
    /// </summary>
    public static Point OriginFor(Point grab, Size plane)
    {
        // Plan non encore mesuré : le centre est le seul repli qui ne déforme rien.
        if (plane.Width <= 1 || plane.Height <= 1) return new Point(0.5, 0.5);
        return new Point(
            Math.Clamp(grab.X / plane.Width, 0, 1),
            Math.Clamp(grab.Y / plane.Height, 0, 1));
    }

    /// <summary>À appeler AVANT <c>DragMove()</c>, avec le point cliqué exprimé dans les
    /// coordonnées du plan.</summary>
    public void Grab(Point grabInPlane)
    {
        if (_held) return;
        _held = true;

        // §7.10.13, point 3 : ce qui coûte pendant un déplacement, ce n'est pas le
        // déplacement — une fenêtre à couches ne re-rend pas son contenu quand elle bouge —
        // ce sont les horloges qui tournent par ailleurs. Elles ne racontent rien ici.
        _surface.SetMotionSuspended(true);
        _aura?.SetMotionSuspended(true);

        // Règle 11.5 : en mouvement réduit, on ne remplace pas un ressort par un créneau.
        // Sauter à 0,85 puis revenir d'un coup est plus violent que ne rien faire.
        if (!GlassEnvironment.AllowMotion) return;

        Cache(true);
        _plane.RenderTransformOrigin = OriginFor(grabInPlane, new Size(_plane.ActualWidth, _plane.ActualHeight));
        Animate(GrabScale, GrabMs);
    }

    /// <summary>
    /// §7.10.13, point 6 — le plan est rastérisé UNE fois, et c'est l'image en cache que
    /// le ressort met à l'échelle.
    ///
    /// Sans cela, mettre le plan à l'échelle re-rastérise à chaque image le `BlurEffect`
    /// gaussien de l'aura (§7.11.4) — un flou n'est pas une transformation, il se
    /// recalcule à chaque échelle. C'est la cause mesurée des saccades du premier essai,
    /// et elle ne se voyait pas dans le coût *par seconde* : les horloges étaient bien
    /// suspendues (point 3), c'est l'animation d'échelle elle-même qui payait.
    ///
    /// Contrepartie assumée : le contenu est mis en cache à l'échelle 1 puis réduit,
    /// donc légèrement adouci pendant le geste. Un texte qu'on déplace ne se lit pas.
    /// </summary>
    private void Cache(bool active)
    {
        _plane.CacheMode = active ? new BitmapCache() : null;
    }

    /// <summary>À appeler APRÈS <c>DragMove()</c>, y compris quand celui-ci a levé
    /// <see cref="InvalidOperationException"/> — le bouton relâché en cours d'appel laisse
    /// tout de même la fenêtre réduite.</summary>
    public void Release()
    {
        if (!_held) return;
        _held = false;

        _surface.SetMotionSuspended(false);
        _aura?.SetMotionSuspended(false);

        if (IsAlive?.Invoke() == false) return;

        bool reseats = GlassEnvironment.AllowMaterial && _window.IsVisible;

        if (!GlassEnvironment.AllowMotion)
        {
            Snap(1.0);
            Cache(false);
            if (reseats) Reseat();
            return;
        }

        // §7.10.13, point 4 — la repousse D'ABORD, le rééchantillonnage APRÈS.
        //
        // La version précédente faisait l'inverse : elle éteignait la fenêtre 60 ms pour
        // échantillonner, puis la remontait en 140 ms *pendant* la repousse, en pariant
        // que l'extinction se lirait comme le temps mort du geste. Elle ne s'est pas lue
        // ainsi — ~200 ms d'absence sur une fenêtre `Topmost`, ça se lit comme un
        // clignotement (Annexe D 119). Une extinction ne se déguise pas, elle se
        // supprime : `BackdropSampler` retire maintenant la fenêtre de la copie GDI sans
        // la retirer de l'écran.
        //
        // Reste à choisir le moment. Échantillonner ici obligerait à corriger l'échelle
        // pour que la copie voie la géométrie finale — visible, cette fois, puisque plus
        // rien n'est éteint. Donc après le ressort, sur une fenêtre posée et immobile.
        // Le fond est de toute façon périmé depuis le début du déplacement : le corriger
        // 460 ms plus tard ne se voit pas, alors qu'une extinction, si.
        Animate(1.0, ReleaseMs, onCompleted: () =>
        {
            Cache(false);
            if (reseats) Reseat();
        });
    }

    /// <summary>
    /// Le décor a changé sous la fenêtre : on l'efface le temps d'une copie, on
    /// rééchantillonne, on la rematérialise (§7.10.8). <paramref name="onSampled"/> est
    /// appelé une fois la copie faite et avant le fondu de retour — c'est la fenêtre de
    /// tir où l'on peut encore changer la géométrie sans que rien ne se voie.
    /// </summary>
    public void Reseat()
    {
        if (IsAlive?.Invoke() == false) return;
        if (!GlassEnvironment.AllowMaterial || !_window.IsVisible) return;

        // Chemin normal (§7.10.8) : la fenêtre reste À L'ÉCRAN, elle est seulement
        // retirée de la copie GDI le temps de celle-ci. Rien ne clignote, rien ne
        // s'anime — une passe de rendu et c'est fini.
        if (BackdropSampler.SupportsLiveCapture)
        {
            _surface.RefreshBackdrop();
            return;
        }

        // Repli (Windows antérieur à 10 2004) : l'ancienne extinction. Elle se voit,
        // mais c'est la seule façon de ne pas photographier la fenêtre elle-même — et
        // un fond faux est pire qu'un clignotement.
        _window.BeginAnimation(UIElement.OpacityProperty, null);
        _window.Opacity = 0;

        var settle = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(BlackoutMs),
        };
        settle.Tick += (_, _) =>
        {
            settle.Stop();
            // La fenêtre a pu être masquée pendant l'extinction — le badge disparaît de
            // lui-même au retour à `Idle` (§7.6). Sans ce second test, le fondu de retour
            // la ferait réapparaître et elle ne se masquerait plus jamais : `HideBadge`
            // ne pose `Visibility.Hidden` que si l'opacité est retombée.
            if (IsAlive?.Invoke() == false || !_window.IsVisible) return;

            _surface.RefreshBackdrop();
            _window.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(FadeMs)));
            _surface.Materialize(320);
        };
        settle.Start();
    }

    private void Animate(double to, double milliseconds, Action? onCompleted = null)
    {
        var animation = new DoubleAnimation(to, TimeSpan.FromMilliseconds(milliseconds))
        {
            EasingFunction = SpringEase.Morph(milliseconds / 1000.0),
        };
        if (onCompleted is not null)
        {
            // Le cache ne tombe qu'À LA FIN du ressort : le lâcher plus tôt rendrait au
            // flou de l'aura le droit de se recalculer par image, c'est-à-dire exactement
            // la saccade qu'on vient d'enlever. Une reprise de geste avant la fin le
            // remet en place, d'où le test sur `_held`.
            animation.Completed += (_, _) => { if (!_held) onCompleted(); };
        }
        _scale.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
        _scale.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
    }

    private void Snap(double value)
    {
        _scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        _scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        _scale.ScaleX = _scale.ScaleY = value;
    }
}
