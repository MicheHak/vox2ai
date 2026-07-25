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

    private long _lastLightTick;
    private BackdropCapture? _backdrop;
    private System.Windows.Threading.DispatcherTimer? _pulse;
    private double _phase;
    private double _sustained;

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

    private void StartPulse()
    {
        if (_pulse is null)
        {
            // 30 Hz : cadence d'invalidation plafonnée par la règle 12.4.
            _pulse = new System.Windows.Threading.DispatcherTimer(
                System.Windows.Threading.DispatcherPriority.Render)
            {
                Interval = TimeSpan.FromMilliseconds(33),
            };
            _pulse.Tick += OnPulse;
        }
        if (!_pulse.IsEnabled) _pulse.Start();
    }

    private void OnPulse(object? sender, EventArgs e)
    {
        if (Wobble < 0.03)
        {
            _pulse!.Stop();
            _phase = 0;
            InvalidateVisual();
            return;
        }
        // Une dérive lente : ~0,5 tour/s sur la composante à trois lobes.
        _phase += 0.10;
        InvalidateVisual();
    }

    /// <summary>
    /// Échantillonne ce qui se trouve derrière la surface. À appeler quand la fenêtre
    /// est affichée mais encore transparente (voir BackdropSampler.Capture).
    /// </summary>
    public void RefreshBackdrop()
    {
        _backdrop = BackdropSampler.Capture(this);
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

    protected override void OnRender(DrawingContext dc)
    {
        var size = RenderSize;
        double w = size.Width, h = size.Height;
        if (w <= 1 || h <= 1) return;

        var geometry = Outline(size, 0);

        // Règle 11.4 : contraste élevé → éléments franchement opaques, bordure visible.
        if (GlassEnvironment.HighContrast)
        {
            dc.DrawGeometry(SystemColors.WindowBrush, null, geometry);
            StrokeInset(dc, size, SystemColors.WindowTextBrush, 0.75, 1.5);
            return;
        }

        EnsureLayers(w, h);

        // 1. Ce qu'il y a derrière, flouté et saturé — le centre reste NET (règle 2.1).
        if (_backdropBrush is not null) dc.DrawGeometry(_backdropBrush, null, geometry);

        // 2. RÉFRACTION : la même image, agrandie, REMPLACE l'image nette dans deux
        //    anneaux de bord. Les pixels sont poussés le long de la normale — le profil
        //    d'un biseau arrondi. Ces anneaux passent AVANT le givre : sinon le bord
        //    afficherait le décor brut et se lirait comme un cadre sombre, pas comme
        //    une déformation.
        //    Les anneaux sont des TRAITS épais et non des géométries booléennes :
        //    une soustraction de formes par image serait hors budget quand le contour
        //    ondule (§7.10.9).
        if (_outerLensPen is not null) Stroke(dc, size, _outerLensPen, _outerLensInset);
        if (_innerLensPen is not null) Stroke(dc, size, _innerLensPen, _innerLensInset);

        // 3. Givre + voile lumineux, sur TOUTE la surface (« teinte de base du
        //    matériau », règle 7) — le bord et le centre appartiennent au même verre.
        //    Le givre est un DÉGRADÉ : une plaque de verre n'a pas la même densité en
        //    haut, où la lumière entre, et en bas, où elle s'accumule.
        dc.DrawGeometry(_baseBrush, null, geometry);
        dc.DrawGeometry(_veilBrush, null, geometry);

        // 3b. Brillance diagonale permanente — la lumière qui traverse la plaque.
        //     C'est elle qui distingue une vitre d'un aplat translucide (règle 2.4) ;
        //     elle ne dépend pas du curseur, contrairement au spéculaire du §6.
        dc.DrawGeometry(_sheenBrush, null, geometry);
        // 3c. Épaisseur : ombre interne en pied de surface.
        dc.DrawGeometry(_depthBrush, null, geometry);
        if (_tintBrush is not null) dc.DrawGeometry(_tintBrush, null, geometry);

        // 4. Biseau lumineux par-dessus la réfraction : trois anneaux d'alpha
        //    décroissant vers l'intérieur. Conservé même en mode dégradé (règle 11.7).
        for (int i = 0; i < 3; i++)
            Stroke(dc, size, _bandPens[i], 1.75 + _ringWidth * i + _ringWidth / 2);

        // 5. Les DEUX bordures (règle 2.3) : liseré externe sombre, highlight interne.
        Stroke(dc, size, _rimPen, 0.375);
        Stroke(dc, size, _highlightPen, 1.4);

        // 6. Lumière (règles 2.4 et 2.6).
        if (!GlassEnvironment.AllowLighting) return;

        var specular = Specular;
        if (!double.IsNaN(specular.X))
            DrawLight(dc, geometry, specular, Math.Max(w, h) * 0.60, 0x22);

        double glow = Math.Clamp(Glow, 0, 1);
        var origin = GlowOrigin;
        if (glow > 0.01 && !double.IsNaN(origin.X))
            DrawLight(dc, geometry, origin, Math.Max(w, h) * (0.35 + 0.65 * glow), (byte)(0x3A * glow));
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
        bool dark = GlassEnvironment.IsDark;
        bool material = GlassEnvironment.AllowMaterial;
        var backdrop = material ? _backdrop : null;
        var tint = Tint;

        var key = (dark, material, backdrop is not null, Density,
            (int)Math.Round(Math.Clamp(MaterialOpacity, 0.30, 1.0) * 100),
            (int)Math.Round(Math.Clamp(Refraction, 0, 1) * 20),
            (int)Math.Round(width), (int)Math.Round(height),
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
        // Avec image, le givre reste MINORITAIRE — c'est ce qui sépare une vitre d'un
        // calque blanchâtre. Le dégradé haut → bas donne l'épaisseur (règle 3.1).
        double setting = Math.Clamp(MaterialOpacity, 0.30, 1.0);
        double frostTop = backdrop is null ? 1.0 : setting * (thick ? 0.52 : 0.46);
        double frostBottom = backdrop is null ? 1.0 : setting * (thick ? 0.70 : 0.62);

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
            frostBottom = Math.Max(frostBottom, Math.Min(1.0, floorFrost + 0.12));
        }

        var baseColor = GlassTheme.MaterialBase;
        _baseBrush = Frozen(VerticalGradient(baseColor, (byte)(frostTop * 255), (byte)(frostBottom * 255)));

        // Voile blanc : rgba(255,255,255, 0.10-0.18) en clair, 0.06 en sombre (règle 7).
        byte veilTop = dark ? (byte)0x14 : (byte)0x2E;
        byte veilBottom = dark ? (byte)0x06 : (byte)0x12;
        _veilBrush = Frozen(VerticalGradient(Colors.White, veilTop, veilBottom));

        // Brillance : bande diagonale qui traverse le coin supérieur gauche et
        // s'éteint au milieu, plus un rappel discret en bas à droite (la lumière
        // rebondit dans l'épaisseur). iOS 27 a augmenté la luminosité des speculars.
        var sheen = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        sheen.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(0x30 * refraction), 255, 255, 255), 0.00));
        sheen.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(0x16 * refraction), 255, 255, 255), 0.22));
        sheen.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 255, 255, 255), 0.55));
        sheen.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(0x10 * refraction), 255, 255, 255), 1.00));
        _sheenBrush = Frozen(sheen);

        // Épaisseur : la lumière manque en pied de plaque (règle 2.5, appliquée à
        // l'intérieur de la surface plutôt qu'à son ombre portée).
        var depth = new LinearGradientBrush { StartPoint = new Point(0.5, 0.55), EndPoint = new Point(0.5, 1) };
        depth.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0, 0, 0), 0.0));
        depth.GradientStops.Add(new GradientStop(Color.FromArgb(dark ? (byte)0x24 : (byte)0x16, 0, 0, 0), 1.0));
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
    private static Brush LensBrush(BackdropCapture backdrop, Size size, double zoom, double inset)
    {
        var v = backdrop.Viewport;
        double cx = size.Width / 2, cy = size.Height / 2;
        var viewport = new Rect(
            cx + (v.X - cx) * zoom - inset,
            cy + (v.Y - cy) * zoom - inset,
            v.Width * zoom,
            v.Height * zoom);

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
        double opacity = (thick ? 0.40 : 0.30) * (0.65 + 0.75 * luminance);

        Effect = new DropShadowEffect
        {
            Color = Colors.Black,
            Direction = 270,
            ShadowDepth = thick ? 6 : 4,
            BlurRadius = thick ? 34 : 24,
            Opacity = Math.Clamp(opacity, 0.12, 0.55),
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
