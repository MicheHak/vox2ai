// UI/Glass/GlassSurface.cs — LE matériau (§7.10.4). Réservé à la couche navigation :
// badge flottant et bulles de notes. Jamais sur du contenu, jamais empilé sur lui-même
// (règles 1.1 et 1.2) — tout le reste utilise des fills translucides (SquircleBorder).
//
// Ce que WPF permet, et comment on obtient quand même le vrai effet :
//   • Niveau A (backdrop DWM Mica/Acrylic) est INDISPONIBLE ici : ces fenêtres sont
//     des fenêtres à couches (AllowsTransparency=True), que DWM refuse de flouter.
//     Il sert aux fenêtres classiques — voir WindowBackdrop.
//   • Niveau B : on échantillonne nous-mêmes ce qu'il y a derrière (BackdropSampler),
//     on le floute, on le sature, puis :
//        – au CENTRE, l'image est posée telle quelle (aucune déformation, règle 2.1) ;
//        – sur les BORDS, la même image est redessinée AGRANDIE dans deux anneaux
//          concentriques : les pixels sont poussés vers l'extérieur, exactement ce
//          que fait une lentille. C'est la signature du matériau (règle cardinale n° 1).
//   • Niveau C (dégradé) : si la transparence système est coupée ou la capture
//     impossible, la surface devient opaque MAIS garde tout le reste — biseau, double
//     bordure, spéculaire. Le mode dégradé doit être beau, pas cassé (règle 11.7).
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace VoxLocal.UI.Glass;

/// <summary>Règle 3.1 : la taille change la matière. Un petit élément est plus
/// transparent et plus dynamique ; un grand simule un matériau plus épais.</summary>
public enum GlassDensity
{
    Thin,
    Thick,
}

public sealed class GlassSurface : SquircleBorder
{
    private static readonly Point NoLight = new(double.NaN, double.NaN);

    public static readonly DependencyProperty DensityProperty = DependencyProperty.Register(
        nameof(Density), typeof(GlassDensity), typeof(GlassSurface),
        new FrameworkPropertyMetadata(GlassDensity.Thin,
            FrameworkPropertyMetadataOptions.AffectsRender, OnMaterialChanged));

    public static readonly DependencyProperty MaterialOpacityProperty = DependencyProperty.Register(
        nameof(MaterialOpacity), typeof(double), typeof(GlassSurface),
        new FrameworkPropertyMetadata(0.72, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TintProperty = DependencyProperty.Register(
        nameof(Tint), typeof(Color), typeof(GlassSurface),
        new FrameworkPropertyMetadata(Colors.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty RefractionProperty = DependencyProperty.Register(
        nameof(Refraction), typeof(double), typeof(GlassSurface),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty GlowProperty = DependencyProperty.Register(
        nameof(Glow), typeof(double), typeof(GlassSurface),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty GlowOriginProperty = DependencyProperty.Register(
        nameof(GlowOrigin), typeof(Point), typeof(GlassSurface),
        new FrameworkPropertyMetadata(NoLight, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SpecularProperty = DependencyProperty.Register(
        nameof(Specular), typeof(Point), typeof(GlassSurface),
        new FrameworkPropertyMetadata(NoLight, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty InteractiveLightProperty = DependencyProperty.Register(
        nameof(InteractiveLight), typeof(bool), typeof(GlassSurface),
        new PropertyMetadata(false));

    public static readonly DependencyProperty ElevatedProperty = DependencyProperty.Register(
        nameof(Elevated), typeof(bool), typeof(GlassSurface),
        new PropertyMetadata(true, OnMaterialChanged));

    /// <summary>Amplitude d'ondulation de la silhouette, en unités WPF (§7.10.9).</summary>
    public static readonly DependencyProperty WobbleProperty = DependencyProperty.Register(
        nameof(Wobble), typeof(double), typeof(GlassSurface),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Intensité du balayage d'énergie vu À TRAVERS le verre (§7.11.4).</summary>
    public static readonly DependencyProperty AuraEnergyProperty = DependencyProperty.Register(
        nameof(AuraEnergy), typeof(double), typeof(GlassSurface),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private long _lastLightTick;
    private BackdropCapture? _backdrop;
    private System.Windows.Threading.DispatcherTimer? _pulse;
    private double _phase;
    private double _sustained;
    private Color _auraPrimary = Colors.Transparent;
    private Color _auraSecondary = Colors.Transparent;
    private double _auraSpeed = 1.0;

    // Couches mises en cache : reconstruites seulement quand la « clé » change.
    private (bool Dark, bool Material, bool Backdrop, GlassDensity Density,
        int Opacity, int Refraction, int Width, int Height, uint Tint) _key;
    private bool _hasLayers;
    private double _ringWidth = 1;
    private Brush _baseBrush = Brushes.Transparent;
    private Brush _veilBrush = Brushes.Transparent;
    private Brush _sheenBrush = Brushes.Transparent;
    private Brush _depthBrush = Brushes.Transparent;
    private Brush? _tintBrush;
    private Pen _rimPen = new(Brushes.Transparent, 0.75);
    private Pen _highlightPen = new(Brushes.Transparent, 1.0);
    private readonly Pen[] _bandPens = new Pen[3];
    private Brush? _auraBrush;
    private Brush? _sweepBrush;
    private Brush? _backdropBrush;
    private Pen? _outerLensPen;
    private Pen? _innerLensPen;
    private double _outerLensInset;
    private double _innerLensInset;

    public GlassSurface()
    {
        // Remise à l'échelle bilinéaire de l'image échantillonnée : c'est elle qui
        // transforme la copie réduite en flou continu (règle 12.5).
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.LowQuality);
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        UpdateShadow();
    }

    public GlassDensity Density
    {
        get => (GlassDensity)GetValue(DensityProperty);
        set => SetValue(DensityProperty, value);
    }

    /// <summary>Opacité du matériau, exposée à l'utilisateur (règle 11.6, §9.4).</summary>
    public double MaterialOpacity
    {
        get => (double)GetValue(MaterialOpacityProperty);
        set => SetValue(MaterialOpacityProperty, value);
    }

    /// <summary>Teinte du verre (règle 7.2) — Transparent = matériau neutre.</summary>
    public Color Tint
    {
        get => (Color)GetValue(TintProperty);
        set => SetValue(TintProperty, value);
    }

    /// <summary>Amplitude de la réfraction de bord, 0..1. C'est ce paramètre — et non
    /// l'opacité — qui porte l'apparition et la disparition (règle 2.7).</summary>
    public double Refraction
    {
        get => (double)GetValue(RefractionProperty);
        set => SetValue(RefractionProperty, value);
    }

    /// <summary>Illumination interne au clic (règle 2.6), 0..1.</summary>
    public double Glow
    {
        get => (double)GetValue(GlowProperty);
        set => SetValue(GlowProperty, value);
    }

    public Point GlowOrigin
    {
        get => (Point)GetValue(GlowOriginProperty);
        set => SetValue(GlowOriginProperty, value);
    }

    /// <summary>Position du reflet spéculaire. Sur mobile il répond au mouvement de
    /// l'appareil ; sur desktop, au curseur (règle 2.4).</summary>
    public Point Specular
    {
        get => (Point)GetValue(SpecularProperty);
        set => SetValue(SpecularProperty, value);
    }

    public bool InteractiveLight
    {
        get => (bool)GetValue(InteractiveLightProperty);
        set => SetValue(InteractiveLightProperty, value);
    }

    /// <summary>Ombre portée adaptative (règle 2.5). Faux pour une surface posée à plat.</summary>
    public bool Elevated
    {
        get => (bool)GetValue(ElevatedProperty);
        set => SetValue(ElevatedProperty, value);
    }

    /// <summary>Amplitude d'ondulation du contour (§7.10.9).</summary>
    public double Wobble
    {
        get => (double)GetValue(WobbleProperty);
        set => SetValue(WobbleProperty, value);
    }

    /// <summary>Intensité du balayage d'énergie, 0..1 (§7.11.4).</summary>
    public double AuraEnergy
    {
        get => (double)GetValue(AuraEnergyProperty);
        set => SetValue(AuraEnergyProperty, value);
    }

    /// <summary>
    /// Énergie vue À TRAVERS le verre (§7.11.4) — la moitié intérieure du mix.
    /// L'AuraLayer fait rayonner la couleur AUTOUR de la surface ; ici une bande
    /// lumineuse la traverse, comme si la source était derrière la plaque.
    /// Sans elle, le halo extérieur a l'air collé sur un objet mort.
    ///
    /// Ce n'est PAS une teinte du matériau : c'est un dégradé mobile, plafonné très
    /// bas en alpha, posé au-dessus du givre. Le verre reste achromatique (règle 7.1)
    /// et le plancher de contraste du §7.10.10 n'est pas touché.
    /// </summary>
    public void SetAura(Color primary, Color secondary, double energy, double speed = 1.0,
        double milliseconds = 520)
    {
        _auraPrimary = primary;
        _auraSecondary = secondary;
        _auraSpeed = speed;

        energy = GlassEnvironment.AllowAura ? Math.Clamp(energy, 0, 1) : 0;

        if (!GlassEnvironment.AllowMotion)
        {
            // §7.11.5 (P2, Annexe D 143) — en « mouvement réduit », « aura figée » veut
            // dire SANS horloge : on pose l'énergie une fois et l'on sort AVANT
            // StartPulse(). L'ordre inverse laissait tourner l'impulsion 24 Hz en
            // permanence sur un halo qui, lui, ne bougeait pas — précisément
            // l'utilisateur que la règle 11.5 protège. AuraLayer.StartClock testait déjà
            // AllowMotion en première ligne : l'asymétrie était l'oubli.
            BeginAnimation(AuraEnergyProperty, null);
            AuraEnergy = energy;
            return;
        }

        if (energy > 0.01) StartPulse();

        BeginAnimation(AuraEnergyProperty,
            new DoubleAnimation(energy, TimeSpan.FromMilliseconds(milliseconds))
            {
                EasingFunction = SpringEase.Morph(milliseconds / 1000.0),
            });
    }

    /// <summary>Extinction du balayage EN CONSERVANT ses teintes — les remettre à
    /// Transparent ferait disparaître la couleur avant la fin du fondu.</summary>
    public void FadeAura(double milliseconds = 520)
        => SetAura(_auraPrimary, _auraSecondary, 0, _auraSpeed, milliseconds);

    /// <summary>Balayage d'énergie en impulsion : front franc, traîne longue.</summary>
    public void BurstAura(Color primary, Color secondary, double peak = 0.9,
        double milliseconds = 1500, double speed = 1.6)
    {
        _auraPrimary = primary;
        _auraSecondary = secondary;
        _auraSpeed = speed;

        if (!GlassEnvironment.AllowAura || !GlassEnvironment.AllowMotion)
        {
            BeginAnimation(AuraEnergyProperty, null);
            AuraEnergy = 0;
            return;
        }

        StartPulse();
        BeginAnimation(AuraEnergyProperty,
            new DoubleAnimation(Math.Clamp(peak, 0, 1), 0.0, TimeSpan.FromMilliseconds(milliseconds))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            });
    }

    /// <summary>Onde amortie : la surface se déforme puis se repose. Employée à
    /// l'apparition et à chaque contact — c'est le « liquide » de Liquid Glass.</summary>
    public void Ripple(double amplitude = 2.2, double milliseconds = 1500)
    {
        if (!GlassEnvironment.AllowMotion) return;
        StartPulse();
        BeginAnimation(WobbleProperty,
            new DoubleAnimation(amplitude, 0.0, TimeSpan.FromMilliseconds(milliseconds))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            });
    }

    /// <summary>Ondulation entretenue, pour un élément VIVANT (badge pendant la
    /// dictée, surface survolée). Coûte un rendu à 30 Hz : à n'activer que sur une
    /// surface à la fois et jamais au repos (règle 12.4).</summary>
    public void SetLiquid(bool active, double amplitude = 1.5)
    {
        _sustained = active ? amplitude : 0;
        ApplyWobble(_sustained);
    }

    private void ApplyWobble(double target)
    {
        if (!GlassEnvironment.AllowMotion)
        {
            BeginAnimation(WobbleProperty, null);
            Wobble = 0;
            return;
        }

        if (target > 0) StartPulse();
        BeginAnimation(WobbleProperty,
            new DoubleAnimation(target, TimeSpan.FromMilliseconds(target > 0 ? 600 : 800))
            {
                EasingFunction = SpringEase.Morph(target > 0 ? 0.6 : 0.8),
            });
    }

    /// <summary>
    /// §7.10.13, point 3 — gèle l'horloge de rendu le temps d'un déplacement de fenêtre.
    /// La phase courante est CONSERVÉE : le contour et le balayage restent où ils en sont,
    /// donc rien ne disparaît, mais plus rien n'est recalculé. C'est le poste le plus
    /// lourd du matériau (huit silhouettes par image, §7.10.9) et il ne raconte rien
    /// pendant un déplacement — la fenêtre bouge déjà.
    /// </summary>
    public void SetMotionSuspended(bool suspended)
    {
        if (_motionSuspended == suspended) return;
        _motionSuspended = suspended;

        if (suspended)
        {
            _pulse?.Stop();
            return;
        }
        if (Wobble > 0.03 || AuraEnergy > 0.01) StartPulse();
    }

    private bool _motionSuspended;

    /// <summary>L'horloge de rendu 24 Hz tourne-t-elle ? Sonde de test (§7.11.5, P2) :
    /// en « mouvement réduit » elle doit rester à l'arrêt après <see cref="SetAura"/>.</summary>
    internal bool IsPulseRunning => _pulse is { IsEnabled: true };

    private void StartPulse()
    {
        if (_motionSuspended) return;

        if (_pulse is null)
        {
            // 24 Hz. La règle 12.4 plafonne à 30, mais chaque rendu reconstruit HUIT
            // silhouettes ondulantes (le contour, deux anneaux de réfraction, trois
            // bandes de biseau, deux bordures) : ce sont autant de StreamGeometry
            // bâties point par point, et c'est le poste le plus lourd du matériau.
            // À 24 Hz l'ondulation reste continue à l'œil pour un cinquième de rendus
            // en moins.
            _pulse = new System.Windows.Threading.DispatcherTimer(
                System.Windows.Threading.DispatcherPriority.Render)
            {
                Interval = TimeSpan.FromMilliseconds(42),
            };
            _pulse.Tick += OnPulse;
        }
        if (!_pulse.IsEnabled) _pulse.Start();
    }

    private void OnPulse(object? sender, EventArgs e)
    {
        // La même horloge sert à l'ondulation du contour ET au balayage d'énergie :
        // deux timers à 30 Hz sur la même surface seraient du gaspillage (règle 12.4).
        if (Wobble < 0.03 && AuraEnergy < 0.01)
        {
            _pulse!.Stop();
            _phase = 0;
            InvalidateVisual();
            return;
        }
        // Une dérive lente : ~0,5 tour/s sur la composante à trois lobes.
        // Incrément compensé pour 24 Hz (0,125 à 24 Hz = 0,10 à 30 Hz) : ondulation,
        // balayage d'énergie et brillance gardent exactement les mêmes vitesses.
        _phase += 0.125;
        InvalidateVisual();
    }

    /// <summary>
    /// Échantillonne ce qui se trouve derrière la surface. À appeler quand la fenêtre
    /// est affichée mais encore transparente (voir BackdropSampler.Capture).
    /// </summary>
    public void RefreshBackdrop()
    {
        var fresh = BackdropSampler.Capture(this);

        // Un refus d'échantillonnage sur une fenêtre VISIBLE (exclusion de capture
        // indisponible, §7.10.8) ne doit pas effacer l'image précédente : un fond périmé
        // reste du verre, un fond absent fait retomber la surface en mode dépoli opaque.
        // Le cas « matériau désactivé » doit en revanche bien effacer.
        if (fresh is null && _backdrop is not null && GlassEnvironment.AllowMaterial) return;

        _backdrop = fresh;
        _hasLayers = false;
        UpdateShadow();
        InvalidateVisual();
    }

    /// <summary>Apparition par MODULATION DE RÉFRACTION (règle 2.7 / anti-pattern
    /// « apparition par fondu d'opacité »).</summary>
    public void Materialize(double milliseconds = 380)
    {
        if (!GlassEnvironment.AllowMotion)
        {
            BeginAnimation(RefractionProperty, null);
            Refraction = 1.0;
            return;
        }
        BeginAnimation(RefractionProperty,
            new DoubleAnimation(0.15, 1.0, TimeSpan.FromMilliseconds(milliseconds))
            {
                EasingFunction = SpringEase.Morph(milliseconds / 1000.0),
            });
    }

    /// <summary>Lueur partant du point de contact (règle 2.6).</summary>
    public void Illuminate(Point origin)
    {
        if (!GlassEnvironment.AllowLighting) return;
        GlowOrigin = origin;
        BeginAnimation(GlowProperty,
            new DoubleAnimation(0.85, 0.0, TimeSpan.FromMilliseconds(620))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            });
    }

    /// <summary>Le verre réagit au survol : la lumière le parcourt et le contour
    /// s'anime légèrement (règles 2.4 et 10.7).</summary>
    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        if (InteractiveLight) ApplyWobble(Math.Max(_sustained, 1.7));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!InteractiveLight || !GlassEnvironment.AllowLighting) return;

        // §7.10.13, point 3 — le spéculaire est une TROISIÈME source de rendu, et la plus
        // facile à oublier : `Specular` est `AffectsRender`, donc chaque mouvement de
        // souris reconstruit toute la pile optique, à 30 Hz, exactement pendant que
        // l'utilisateur survole. Il suit donc les horloges quand elles sont suspendues.
        if (_motionSuspended) return;

        // Règle 12.4 : invalidation throttlée (~30 Hz), jamais à chaque frame.
        long now = Environment.TickCount64;
        if (now - _lastLightTick < 33) return;
        _lastLightTick = now;
        Specular = e.GetPosition(this);
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (!InteractiveLight) return;
        Specular = NoLight;
        ApplyWobble(_sustained);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var size = RenderSize;
        double w = size.Width, h = size.Height;
        if (w <= 1 || h <= 1) return;

        var geometry = Outline(size, 0);

        // Règle 11.4 : contraste élevé → éléments franchement opaques, bordure visible.
        if (GlassEnvironment.HighContrast)
        {
            drawingContext.DrawGeometry(SystemColors.WindowBrush, null, geometry);
            StrokeInset(drawingContext, size, SystemColors.WindowTextBrush, 0.75, 1.5);
            return;
        }

        EnsureLayers(w, h);
        // Hors cache : cette brosse tourne à chaque image (§7.11.4). Une brosse à
        // quatre arrêts par image est négligeable ; la reconstruire via EnsureLayers
        // invaliderait au contraire les trois ImageBrush de réfraction.
        _auraBrush = BuildAuraBrush();
        _sweepBrush = BuildSweepBrush();

        // 1. Ce qu'il y a derrière, flouté et saturé — le centre reste NET (règle 2.1).
        if (_backdropBrush is not null) drawingContext.DrawGeometry(_backdropBrush, null, geometry);

        // 2. RÉFRACTION : la même image, agrandie, REMPLACE l'image nette dans deux
        //    anneaux de bord. Les pixels sont poussés le long de la normale — le profil
        //    d'un biseau arrondi. Ces anneaux passent AVANT le givre : sinon le bord
        //    afficherait le décor brut et se lirait comme un cadre sombre, pas comme
        //    une déformation.
        //    Les anneaux sont des TRAITS épais et non des géométries booléennes :
        //    une soustraction de formes par image serait hors budget quand le contour
        //    ondule (§7.10.9).
        if (_outerLensPen is not null) Stroke(drawingContext, size, _outerLensPen, _outerLensInset);
        if (_innerLensPen is not null) Stroke(drawingContext, size, _innerLensPen, _innerLensInset);

        // 3. Givre + voile lumineux, sur TOUTE la surface (« teinte de base du
        //    matériau », règle 7) — le bord et le centre appartiennent au même verre.
        //    Le givre est un DÉGRADÉ : une plaque de verre n'a pas la même densité en
        //    haut, où la lumière entre, et en bas, où elle s'accumule.
        drawingContext.DrawGeometry(_baseBrush, null, geometry);
        drawingContext.DrawGeometry(_veilBrush, null, geometry);

        // 3b. Brillance diagonale permanente — la lumière qui traverse la plaque.
        //     C'est elle qui distingue une vitre d'un aplat translucide (règle 2.4) ;
        //     elle ne dépend pas du curseur, contrairement au spéculaire du §6.
        drawingContext.DrawGeometry(_sheenBrush, null, geometry);
        //     Et, tant que la surface est ACTIVE, un éclat étroit qui la traverse en
        //     diagonale toutes les ~5 s. Une plaque de verre immobile sous une source
        //     immobile ne scintille pas ; celle-ci, si — c'est le seul endroit où la
        //     maquette s'écarte du réalisme optique, et elle a raison : le reflet qui
        //     passe est ce qui fait lire « verre » en un coup d'œil.
        if (_sweepBrush is not null) drawingContext.DrawGeometry(_sweepBrush, null, geometry);
        // 3c. Épaisseur : ombre interne en pied de surface.
        drawingContext.DrawGeometry(_depthBrush, null, geometry);
        if (_tintBrush is not null) drawingContext.DrawGeometry(_tintBrush, null, geometry);

        // 3d. ÉNERGIE traversant la plaque (§7.11.4). Après le givre — donc filtrée
        //     par lui, comme une source placée derrière le verre — mais AVANT le
        //     biseau et les bordures, qui doivent rester la lecture dominante du bord.
        if (_auraBrush is not null) drawingContext.DrawGeometry(_auraBrush, null, geometry);

        // 4. Biseau lumineux par-dessus la réfraction : trois anneaux d'alpha
        //    décroissant vers l'intérieur. Conservé même en mode dégradé (règle 11.7).
        for (int i = 0; i < 3; i++)
            Stroke(drawingContext, size, _bandPens[i], 1.75 + _ringWidth * i + _ringWidth / 2);

        // 5. Les DEUX bordures (règle 2.3) : liseré externe sombre, highlight interne.
        Stroke(drawingContext, size, _rimPen, 0.375);
        Stroke(drawingContext, size, _highlightPen, 1.4);

        // 6. Lumière (règles 2.4 et 2.6).
        if (!GlassEnvironment.AllowLighting) return;

        var specular = Specular;
        if (!double.IsNaN(specular.X))
            DrawLight(drawingContext, geometry, specular, Math.Max(w, h) * 0.60, 0x22);

        double glow = Math.Clamp(Glow, 0, 1);
        var origin = GlowOrigin;
        if (glow > 0.01 && !double.IsNaN(origin.X))
            DrawLight(drawingContext, geometry, origin, Math.Max(w, h) * (0.35 + 0.65 * glow), (byte)(0x3A * glow));
    }

    /// <summary>
    /// Bande d'énergie qui TRAVERSE la plaque (§7.11.4).
    ///
    /// Reprise littérale du dégradé directionnel de Neural Expressive : « bord
    /// d'attaque net, presque opaque, qui se diffuse en traîne ». D'où des arrêts
    /// asymétriques — montée brève sur 20 % de la course, décroissance sur les 50 %
    /// suivants — et un axe qui tourne lentement autour du centre.
    ///
    /// Alpha plafonné à 0x2E (18 %) : au-delà, le verre cesse d'être achromatique et
    /// devient une pastille colorée (anti-pattern règle 7.1). À cette valeur, un
    /// matériau clair passe de L ≈ 0,90 à L ≈ 0,79 — le texte principal y garde
    /// plus de 13:1, très au-dessus du plancher du §7.10.10.
    /// </summary>
    private LinearGradientBrush? BuildAuraBrush()
    {
        double energy = Math.Clamp(AuraEnergy, 0, 1);
        if (energy < 0.01 || !GlassEnvironment.AllowAura) return null;

        double angle = _phase * 0.14 * _auraSpeed;
        double dx = Math.Cos(angle) * 0.72, dy = Math.Sin(angle) * 0.72;

        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0.5 - dx, 0.5 - dy),
            EndPoint = new Point(0.5 + dx, 0.5 + dy),
        };
        var a = _auraPrimary;
        var b = _auraSecondary;
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, a.R, a.G, a.B), 0.00));
        brush.GradientStops.Add(new GradientStop(Alpha(a, 0x20 * energy), 0.20));
        brush.GradientStops.Add(new GradientStop(Alpha(b, 0x2E * energy), 0.38));
        brush.GradientStops.Add(new GradientStop(Alpha(b, 0x12 * energy), 0.70));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, b.R, b.G, b.B), 1.00));
        brush.Freeze();
        return brush;
    }

    private static Color Alpha(Color color, double alpha)
        => Color.FromArgb((byte)Math.Clamp(alpha, 0, 255), color.R, color.G, color.B);

    /// <summary>
    /// Éclat étroit qui traverse la plaque en diagonale, ~5 s le passage. N'existe
    /// que pendant que l'horloge tourne, c'est-à-dire quand la surface est active :
    /// une brillance qui balaie un badge au repos serait du bruit (règle 12.4).
    /// Les arrêts sortent volontairement de [0,1] pendant l'entrée et la sortie —
    /// WPF les borne au rendu, ce qui donne l'apparition et la disparition gratuites.
    /// </summary>
    private LinearGradientBrush? BuildSweepBrush()
    {
        if (_pulse is null || !_pulse.IsEnabled || !GlassEnvironment.AllowLighting) return null;

        // Période ≈ 5,2 s à 30 Hz, plus une longue pause hors champ entre deux passages.
        double t = (_phase * 0.10) % 3.2 / 3.2;
        double head = -0.35 + t * 1.75;

        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 255, 255, 255), head - 0.22));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x2E, 255, 255, 255), head));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 255, 255, 255), head + 0.22));
        brush.Freeze();
        return brush;
    }

    /// <summary>Silhouette à un retrait donné du bord, ondulation comprise.</summary>
    private Geometry Outline(Size size, double inset)
        => Squircle.Outline(size.Width - 2 * inset, size.Height - 2 * inset,
            Math.Max(0, CornerRadius - inset), _phase, Wobble);

    /// <summary>Trait suivant la silhouette, à <paramref name="inset"/> du bord.</summary>
    private void Stroke(DrawingContext dc, Size size, Pen pen, double inset)
    {
        if (size.Width - 2 * inset <= 0 || size.Height - 2 * inset <= 0) return;
        dc.PushTransform(OffsetOf(inset));
        dc.DrawGeometry(null, pen, Outline(size, inset));
        dc.Pop();
    }

    private static void DrawLight(DrawingContext dc, Geometry geometry, Point center, double radius, byte alpha)
    {
        if (alpha == 0 || radius <= 0) return;
        var brush = new RadialGradientBrush(Color.FromArgb(alpha, 0xFF, 0xFF, 0xFF), Colors.Transparent)
        {
            MappingMode = BrushMappingMode.Absolute,
            Center = center,
            GradientOrigin = center,
            RadiusX = radius,
            RadiusY = radius,
        };
        brush.Freeze();
        dc.DrawGeometry(brush, null, geometry);
    }

    private void EnsureLayers(double width, double height)
    {
        // §7.10.11 : le matériau est TOUJOURS clair, quel que soit le thème système.
        // Ce booléen reste pour que la structure des couches soit lisible et qu'un
        // retour en arrière soit trivial, mais il ne varie plus.
        const bool dark = false;
        bool material = GlassEnvironment.AllowMaterial;
        var backdrop = material ? _backdrop : null;
        var tint = Tint;

        var key = (Dark: dark, material, backdrop is not null, Density,
            (int)Math.Round(Math.Clamp(MaterialOpacity, 0.30, 1.0) * 100),
            (int)Math.Round(Math.Clamp(Refraction, 0, 1) * 20),
            // Taille quantifiée à 8 unités : la clé incluait la largeur au pixel près,
            // si bien qu'un badge qui s'élargit mot après mot reconstruisait TOUTE la
            // pile — givre, voile, biseau, et les trois ImageBrush de réfraction — à
            // chaque image. Aucune de ces couches n'a besoin de cette précision.
            (int)Math.Round(width / 8), (int)Math.Round(height / 8),
            (uint)((tint.A << 24) | (tint.R << 16) | (tint.G << 8) | tint.B));

        if (_hasLayers && _key == key) return;
        _key = key;
        _hasLayers = true;

        bool thick = Density == GlassDensity.Thick;
        double refraction = Math.Clamp(Refraction, 0, 1);

        // Zone de déformation : 10 à 13 % du plus petit côté, depuis le bord (règle 2.1).
        double band = Math.Clamp(Math.Min(width, height) * (thick ? 0.13 : 0.10), 4, 16);
        _ringWidth = Math.Max(0.75, band / 3);

        // Sans image de fond, la surface DOIT être opaque : une couleur unie à 40 %
        // sur un fond quelconque est illisible et ne ressemble à rien (règle 11.3).
        //
        // Avec image, le givre était jusqu'ici MINORITAIRE (~0,33 au réglage par
        // défaut), au nom du « une vitre n'est pas un calque blanchâtre ». Constaté à
        // l'écran : au-dessus d'une interface dense — VS Code, une page web — on LIT
        // le décor à travers la carte et le texte de la note devient illisible. Le
        // ratio de contraste était pourtant tenu : 4,5:1 se mesure sur une luminance
        // moyenne et ne dit rien du détail haute fréquence qui transparaît.
        //
        // La maquette de référence tranche : sa carte est à 0,76-0,92 d'alpha. Les
        // trois arrêts ci-dessous en reprennent les couleurs exactes, rapportées au
        // réglage utilisateur (0,72 par défaut ⇒ 0,92 / 0,80 / 0,76). Le verre reste
        // du verre : ce sont les anneaux de réfraction, le biseau et le halo qui le
        // disent — pas la quantité de décor qu'on voit au travers.
        double setting = Math.Clamp(MaterialOpacity, 0.30, 1.0);
        double frostTop = backdrop is null ? 1.0 : Math.Clamp(setting * (thick ? 1.28 : 1.25), 0, 1);
        double frostMid = backdrop is null ? 1.0 : Math.Clamp(setting * (thick ? 1.11 : 1.08), 0, 1);
        double frostBottom = backdrop is null ? 1.0 : Math.Clamp(setting * (thick ? 1.06 : 1.03), 0, 1);

        // Règle 11.1, non négociable : 4,5:1 mesuré APRÈS flou, sur le fond RÉEL.
        // Apple fait basculer le matériau clair ↔ sombre selon ce qui défile dessous ;
        // faire de même retournerait aussi la couleur de tous les textes et contrôles
        // portés par la surface, pilotés par des jetons globaux. On atteint le même
        // objectif en poussant le givre : la surface reste du côté du thème, mais
        // assez loin de la couleur du texte pour tenir le ratio. Le réglage
        // utilisateur devient donc un PLANCHER, jamais un plafond.
        if (backdrop is not null)
        {
            double floorFrost = RequiredFrost(backdrop.Luminance, dark);
            frostTop = Math.Max(frostTop, floorFrost);
            frostMid = Math.Max(frostMid, floorFrost);
            frostBottom = Math.Max(frostBottom, floorFrost);
        }

        // Trois arrêts, et les TEINTES changent avec l'alpha : blanc en haut, où la
        // lumière entre, gris-bleu en bas, où l'épaisseur du verre l'absorbe. Un seul
        // ton dégradé en alpha ne donne que de la transparence, pas de l'épaisseur.
        var frost = new LinearGradientBrush { StartPoint = new Point(0.5, 0), EndPoint = new Point(0.5, 1) };
        frost.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(frostTop * 255), 0xFF, 0xFF, 0xFF), 0.00));
        frost.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(frostMid * 255), 0xF0, 0xF4, 0xFA), 0.46));
        frost.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(frostBottom * 255), 0xCE, 0xD7, 0xE7), 1.00));
        _baseBrush = Frozen(frost);

        // Voile blanc, désormais discret : le dégradé de givre porte déjà la lumière.
        _veilBrush = Frozen(VerticalGradient(Colors.White, 0x12, 0x06));

        // Brillance : bande diagonale qui traverse le coin supérieur gauche et
        // s'éteint au milieu, plus un rappel discret en bas à droite (la lumière
        // rebondit dans l'épaisseur). iOS 27 a augmenté la luminosité des speculars.
        var sheen = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        sheen.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(0x30 * refraction), 255, 255, 255), 0.00));
        sheen.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(0x16 * refraction), 255, 255, 255), 0.22));
        sheen.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 255, 255, 255), 0.55));
        sheen.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(0x10 * refraction), 255, 255, 255), 1.00));
        _sheenBrush = Frozen(sheen);

        // Épaisseur. J'avais mis une ombre interne en pied de plaque ; la maquette
        // fait l'INVERSE — `0 -14px 26px rgba(255,255,255,.22) inset`, un décalage
        // vertical négatif, donc une lueur BLANCHE qui remonte du bas. Et elle a
        // raison : le dégradé de givre assombrit déjà le pied (#CED7E7), y ajouter du
        // noir donnait une carte sale. La lumière rebondit dans l'épaisseur.
        var depth = new LinearGradientBrush { StartPoint = new Point(0.5, 1), EndPoint = new Point(0.5, 0.55) };
        depth.GradientStops.Add(new GradientStop(Color.FromArgb(0x38, 255, 255, 255), 0.0));
        depth.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 255, 255, 255), 1.0));
        _depthBrush = Frozen(depth);

        _tintBrush = tint.A == 0
            ? null
            // Règle 7.1/7.2 : jamais d'aplat opaque — une gamme de tons, pas une couleur.
            : Frozen(VerticalGradient(tint, (byte)(tint.A * 0.85), (byte)(tint.A * 0.45)));

        // Règle 2.3 : liseré externe sombre (noir ~15 %) + highlight interne blanc ~50 %.
        // iOS 27 a ajouté le bord assombri : c'est lui qui apporte l'essentiel de la
        // séparation, y compris sur une surface posée sur du blanc.
        _rimPen = FrozenPen(Frozen(new SolidColorBrush(Color.FromArgb(dark ? (byte)0x3D : (byte)0x2E, 0, 0, 0))), 0.75);

        // Le highlight interne suit la DIAGONALE, pas la verticale : la lumière entre
        // par le coin supérieur gauche, s'éteint au milieu, et rebondit faiblement en
        // bas à droite. C'est ce liseré qui « allume » la tranche du verre.
        double lit = 0.55 + 0.45 * refraction;
        var highlight = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        highlight.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(0xD8 * lit), 255, 255, 255), 0.00));
        highlight.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(0x60 * lit), 255, 255, 255), 0.30));
        highlight.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(0x14 * lit), 255, 255, 255), 0.55));
        highlight.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(0x7A * lit), 255, 255, 255), 1.00));
        _highlightPen = FrozenPen(Frozen(highlight), 1.3);

        byte[] ringAlpha = thick ? new byte[] { 0x2A, 0x14, 0x09 } : new byte[] { 0x24, 0x11, 0x07 };
        for (int i = 0; i < 3; i++)
        {
            byte a = (byte)(ringAlpha[i] * refraction);
            _bandPens[i] = FrozenPen(Frozen(VerticalGradient(Colors.White, a, (byte)(a * 0.45))), _ringWidth);
        }

        BuildLensLayers(backdrop, width, height, band, refraction);
    }

    /// <summary>
    /// Part de givre nécessaire pour que la surface atteigne une luminance qui garantit
    /// 4,5:1 avec la couleur de texte du thème (règle 11.1).
    /// Repère : texte #0B1220 (L ≈ 0,06) ⇒ il faut L ≥ 4,5 × 0,11 − 0,05 ≈ 0,45.
    /// La cible retenue, 0,56, laisse la marge du voile et de la brillance qui
    /// s'ajoutent par-dessus, et évite d'opacifier la surface plus que nécessaire.
    /// </summary>
    private static double RequiredFrost(double backdropLuminance, bool dark)
    {
        const double LightTarget = 0.56;   // surface claire, texte sombre
        const double DarkTarget = 0.20;    // surface sombre, texte clair
        double baseLuminance = dark ? 0.08 : 0.95;
        double bg = Math.Clamp(backdropLuminance, 0, 1);

        double needed = dark
            ? (bg - DarkTarget) / Math.Max(0.05, bg - baseLuminance)
            : (LightTarget - bg) / Math.Max(0.05, baseLuminance - bg);

        return Math.Clamp(needed, 0, 1);
    }

    /// <summary>Les trois usages de l'image échantillonnée : le fond net au centre,
    /// puis deux anneaux agrandis qui simulent la courbure du bord.</summary>
    private void BuildLensLayers(BackdropCapture? backdrop, double width, double height,
        double band, double refraction)
    {
        if (backdrop is null)
        {
            _backdropBrush = null;
            _outerLensPen = _innerLensPen = null;
            return;
        }

        var size = new Size(width, height);
        _backdropBrush = LensBrush(backdrop, size, 1.0, 0);

        // Amplitude proportionnelle à l'« épaisseur » perçue (règle 2.1) et modulée
        // par Refraction, ce qui donne la matérialisation (règle 2.7).
        double ring = band / 2;
        _outerLensInset = ring / 2;
        _innerLensInset = ring + ring / 2;
        _outerLensPen = FrozenPen(LensBrush(backdrop, size, 1.0 + 0.30 * refraction, _outerLensInset), ring);
        _innerLensPen = FrozenPen(LensBrush(backdrop, size, 1.0 + 0.12 * refraction, _innerLensInset), ring);
    }

    /// <summary>Image de fond posée dans un cadre agrandi : les pixels s'écartent du
    /// centre, ce qui déplace le décor vu au travers du bord. C'est la réfraction.
    /// <paramref name="inset"/> compense la translation appliquée au tracé.</summary>
    private static ImageBrush LensBrush(BackdropCapture backdrop, Size size, double zoom, double inset)
    {
        var v = backdrop.Viewport;

        // La surface a pu changer de taille depuis la capture — le badge s'élargit au
        // fil de la dictée. Le cadrage est donc RAMENÉ À L'ÉCHELLE de la surface
        // actuelle, chaque axe indépendamment. Sans cela, la zone gagnée n'est peinte
        // par aucune image (TileMode.None) et une arête verticale nette traverse la
        // capsule, exactement à la largeur qu'elle avait à la capture.
        //
        // Piège : une première version se contentait de gonfler le facteur de zoom.
        // Faux — le zoom est appliqué autour du centre COURANT, alors que le cadrage
        // enregistré est centré sur l'ANCIEN centre. Agrandir un rectangle centré en
        // 93 autour du point 184 le déporte vers la gauche : il couvrait toujours
        // aussi mal la moitié droite, et l'arête restait, au pixel près, au même
        // endroit. Mesuré à x = 187 pour une capture faite à 187 unités de large.
        //
        // Les dix unités de marge couvrent la quantification du cache de couches
        // (§7.10.4) : les brosses ne sont reconstruites que tous les 8 unités, il faut
        // donc de la matière d'avance. L'étirement est invisible — l'image est un flou
        // fortement réduit, recouvert à plus de 75 % par le givre.
        double kx = backdrop.Surface.Width > 1 ? (size.Width + 10) / backdrop.Surface.Width : 1;
        double ky = backdrop.Surface.Height > 1 ? (size.Height + 10) / backdrop.Surface.Height : 1;
        var scaled = new Rect(v.X * kx, v.Y * ky, v.Width * kx, v.Height * ky);

        double cx = size.Width / 2, cy = size.Height / 2;
        var viewport = new Rect(
            cx + (scaled.X - cx) * zoom - inset,
            cy + (scaled.Y - cy) * zoom - inset,
            scaled.Width * zoom,
            scaled.Height * zoom);

        var brush = new ImageBrush(backdrop.Image)
        {
            Stretch = Stretch.Fill,
            TileMode = TileMode.None,
            ViewportUnits = BrushMappingMode.Absolute,
            Viewport = viewport,
        };
        brush.Freeze();
        return brush;
    }

    private static LinearGradientBrush VerticalGradient(Color color, byte topAlpha, byte bottomAlpha)
        => new(Color.FromArgb(topAlpha, color.R, color.G, color.B),
               Color.FromArgb(bottomAlpha, color.R, color.G, color.B),
               new Point(0.5, 0), new Point(0.5, 1));

    private static T Frozen<T>(T freezable) where T : Freezable
    {
        if (freezable.CanFreeze) freezable.Freeze();
        return freezable;
    }

    private static Pen FrozenPen(Brush brush, double thickness)
    {
        var pen = new Pen(brush, thickness);
        if (pen.CanFreeze) pen.Freeze();
        return pen;
    }

    private static void OnMaterialChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((GlassSurface)d).UpdateShadow();

    /// <summary>Règles 2.5 et 3.1 : plus la surface est grande, plus l'ombre est
    /// profonde ; et plus le fond est clair, plus elle doit se voir pour séparer.
    /// Un seul Effect par élément (règle 13.3) — c'est celui-là.</summary>
    private void UpdateShadow()
    {
        if (!Elevated)
        {
            Effect = null;
            return;
        }

        bool thick = Density == GlassDensity.Thick;
        double luminance = _backdrop?.Luminance ?? 0.5;
        double opacity = (thick ? 0.34 : 0.27) * (0.65 + 0.75 * luminance);

        // L'ombre doit rester SERRÉE, et c'est contre-intuitif : le modèle CSS utilise
        // `0 22px 44px -16px`, dont le -16px est un SPREAD NÉGATIF qui reprend seize
        // pixels à l'ombre — elle est donc très floue mais très contenue.
        // DropShadowEffect n'a pas de spread : monter le flou à 32 étale un nuage
        // sombre bien plus large, et comme le verre est AU-DESSUS de l'aura dans
        // l'arbre visuel, ce nuage se compose PAR-DESSUS le halo et le ternit. Essayé,
        // mesuré, annulé : le halo perdait les deux tiers de sa saturation.
        // C'est désormais l'aura qui porte le décollement ; l'ombre ne fait plus que
        // poser le contact, et le liseré sombre du §2.3 détache le bord.
        //
        // Annexe D 138 — la moitié de ce constat était encore en place, et c'était
        // celle qui se voyait. Le nuage n'était pas seulement large, il était DÉCENTRÉ :
        // `Direction = 270` le décale vers le bas de ShadowDepth. À 6 unités de
        // décalage et 22 de flou, il couvrait 28 unités SOUS la carte, c'est-à-dire
        // exactement la portée de l'aura (Inset = 28) — le halo était intégralement
        // effacé en pied et intact en tête. D'où le verdict d'usage « le glow ne tourne
        // pas entièrement autour de la bulle » : la moitié du phénomène venait de la
        // couverture de la roue (AuraLayer.Cover), l'autre moitié d'ici.
        //
        // Le décalage est donc réduit à un rappel de gravité et le flou resserré. La
        // correction STRUCTURELLE serait de sortir l'ombre du verre pour la poser sous
        // l'aura, mais une silhouette noire sous une plaque translucide traverse le
        // givre et modifie la luminance sur laquelle repose le plancher de contraste
        // du §7.10.10 : ce n'est pas un réglage de halo, c'est une reprise du matériau.
        Effect = new DropShadowEffect
        {
            Color = Colors.Black,
            Direction = 270,
            ShadowDepth = thick ? 3 : 2,
            BlurRadius = thick ? 15 : 11,
            Opacity = Math.Clamp(opacity, 0.10, 0.46),
            RenderingBias = RenderingBias.Performance,
        };
    }

    private void OnLoaded(object sender, RoutedEventArgs e) => GlassEnvironment.Changed += OnEnvironmentChanged;

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        GlassEnvironment.Changed -= OnEnvironmentChanged;
        _pulse?.Stop();
    }

    private void OnEnvironmentChanged(object? sender, EventArgs e)
    {
        _hasLayers = false;
        UpdateShadow();
        InvalidateVisual();
    }
}
