// UI/Glass/AuraLayer.cs — l'AURA (§7.11) : la couche d'ÉNERGIE.
//
// Liquid Glass (Apple) décrit une MATIÈRE : réfraction, biseau, épaisseur. Neural
// Expressive (Google, Gemini) décrit une ÉNERGIE : un dégradé multi-teintes qui
// respire, tourne et pulse pour rendre visible ce que la machine est en train de
// faire. Les deux ne se disputent pas la même couche — ils s'empilent :
//
//     AuraLayer   ← énergie (couleur, mouvement, état)   ← CE FICHIER
//     GlassSurface← matière (neutre, achromatique)
//
// La règle qui les tient ensemble, et qu'il ne faut jamais enfreindre : **le verre
// ne prend pas la couleur, c'est la lumière derrière lui qui change**. Teinter le
// matériau lui-même le transformerait en aplat coloré (anti-pattern règle 7.1) et
// détruirait la lecture du fond réfracté.
//
// Deux principes repris tels quels de la documentation de design de Gemini :
//   • le dégradé a une DIRECTION — « bord d'attaque net qui se diffuse en traîne » ;
//     ici, un point chaud qui orbite dans la brosse radiale ;
//   • le mouvement RACONTE l'état — écoute, parole, réflexion ont chacun leur
//     palette, leur vitesse et leur amplitude (voir GlassTheme.Aura).
//
// Contrainte de rendu : cette couche vit dans la MARGE transparente qui entoure le
// verre. Tout ce qu'elle dessine au-delà est coupé net par le bord de la fenêtre —
// d'où des halos construits par anneaux concentriques dont l'alpha tombe à zéro
// avant la limite, jamais par blobs libres qui montreraient une coupure droite.
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace VoxLocal.UI.Glass;

public sealed class AuraLayer : FrameworkElement
{
    /// <summary>Portée totale du halo = dilatation de la silhouette + rayon du flou.
    /// Le rapport vaut 1,95 (voir DrawWheel : la sous-couche est dilatée de 0,95 × R)
    /// et sert à borner le rayon pour que le halo s'éteigne AVANT le bord de la
    /// fenêtre, qui trancherait net (§7.11.4).</summary>
    private const double Reach = 1.95;

    private static readonly Color[] Neutral = { Color.FromRgb(0x4C, 0x8D, 0xFF) };

    public static readonly DependencyProperty EnergyProperty = DependencyProperty.Register(
        nameof(Energy), typeof(double), typeof(AuraLayer),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender, OnEnergyChanged));

    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(
        nameof(Level), typeof(double), typeof(AuraLayer),
        new PropertyMetadata(0.0));

    public static readonly DependencyProperty InsetProperty = DependencyProperty.Register(
        nameof(Inset), typeof(double), typeof(AuraLayer),
        new FrameworkPropertyMetadata(14.0, FrameworkPropertyMetadataOptions.AffectsRender, OnGeometryChanged));

    public static readonly DependencyProperty CornerRadiusProperty = DependencyProperty.Register(
        nameof(CornerRadius), typeof(double), typeof(AuraLayer),
        new FrameworkPropertyMetadata(999.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SpreadProperty = DependencyProperty.Register(
        nameof(Spread), typeof(double), typeof(AuraLayer),
        new FrameworkPropertyMetadata(17.0, FrameworkPropertyMetadataOptions.AffectsRender, OnGeometryChanged));

    public static readonly DependencyProperty SpeedProperty = DependencyProperty.Register(
        nameof(Speed), typeof(double), typeof(AuraLayer),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private Color[] _palette = Neutral;
    private ImageSource? _wheel;
    private DispatcherTimer? _clock;
    private double _phase;
    private double _smoothLevel;
    private double _blurRadius = 12;

    public AuraLayer()
    {
        // La roue conique est peinte en 128 px puis agrandie : l'interpolation
        // bilinéaire lisse déjà le dégradé avant même le flou.
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.LowQuality);
        // Purement décorative : elle ne doit intercepter aucun clic — le badge se
        // déplace en attrapant la souris sur le verre, qui est AU-DESSUS d'elle.
        IsHitTestVisible = false;
        Focusable = false;
        UpdateBlur();
        Loaded += (_, _) => GlassEnvironment.Changed += OnEnvironmentChanged;
        Unloaded += (_, _) =>
        {
            GlassEnvironment.Changed -= OnEnvironmentChanged;
            _clock?.Stop();
        };
    }

    /// <summary>Intensité globale, 0..1. Animée : une aura ne s'allume jamais d'un coup.</summary>
    public double Energy
    {
        get => (double)GetValue(EnergyProperty);
        set => SetValue(EnergyProperty, value);
    }

    /// <summary>Niveau audio instantané, 0..1 (§7.11.3). C'est lui qui fait « respirer »
    /// l'aura au rythme de la voix — le « rippling radial gradient for voice waves »
    /// de Gemini, alimenté ici par le vrai RMS du micro et non par une boucle décorative.</summary>
    public double Level
    {
        get => (double)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    /// <summary>Distance entre le bord de cette couche et la silhouette du verre.
    /// Doit valoir exactement le Margin de la GlassSurface qu'elle accompagne.</summary>
    public double Inset
    {
        get => (double)GetValue(InsetProperty);
        set => SetValue(InsetProperty, value);
    }

    public double CornerRadius
    {
        get => (double)GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    /// <summary>Portée du halo au-delà de la silhouette. Reste sous <see cref="Inset"/>,
    /// sinon la fenêtre coupe le dégradé au ras et l'on voit une arête droite.</summary>
    public double Spread
    {
        get => (double)GetValue(SpreadProperty);
        set => SetValue(SpreadProperty, value);
    }

    /// <summary>Multiplicateur de rotation. 1 = 9 s le tour, la cadence du modèle.
    /// L'écoute tourne un peu moins vite (0,85), le décodage 2,4 fois plus.</summary>
    public double Speed
    {
        get => (double)GetValue(SpeedProperty);
        set => SetValue(SpeedProperty, value);
    }

    /// <summary>Palette de l'état courant — trois à quatre teintes traversées par le
    /// dégradé. C'est le « cycle des couleurs » de Neural Expressive.</summary>
    public void SetPalette(params Color[] colors)
    {
        _palette = colors.Length > 0 ? colors : Neutral;
        _wheel = ConicWheel.Get(_palette);
        InvalidateVisual();
    }

    /// <summary>Allume ou éteint l'aura en douceur.</summary>
    public void Glow(double energy, double milliseconds = 520)
    {
        energy = Math.Clamp(energy, 0, 1);
        if (!GlassEnvironment.AllowAura) energy = 0;

        if (!GlassEnvironment.AllowMotion)
        {
            BeginAnimation(EnergyProperty, null);
            Energy = energy;
            return;
        }

        BeginAnimation(EnergyProperty,
            new DoubleAnimation(energy, TimeSpan.FromMilliseconds(milliseconds))
            {
                EasingFunction = SpringEase.Morph(milliseconds / 1000.0),
            });
    }

    /// <summary>Impulsion : l'énergie jaillit puis se dissipe. Transposition directe
    /// du « concentrating energy into a sharp point before allowing it to blossom
    /// outwards » — front franc, traîne longue.</summary>
    public void Burst(double peak = 0.85, double milliseconds = 1500)
    {
        if (!GlassEnvironment.AllowAura || !GlassEnvironment.AllowMotion)
        {
            BeginAnimation(EnergyProperty, null);
            Energy = 0;
            return;
        }

        BeginAnimation(EnergyProperty,
            new DoubleAnimation(Math.Clamp(peak, 0, 1), 0.0, TimeSpan.FromMilliseconds(milliseconds))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            });
    }

    protected override void OnRender(DrawingContext dc)
    {
        double energy = Math.Clamp(Energy, 0, 1);
        if (energy < 0.01 || !GlassEnvironment.AllowAura) return;

        var size = RenderSize;
        double inset = Inset;
        double w = size.Width - 2 * inset;
        double h = size.Height - 2 * inset;
        if (w <= 2 || h <= 2) return;

        // Respiration lente, ~7 s le cycle : l'aura ne clignote pas, elle inspire.
        double breath = 0.82 + 0.18 * Math.Sin(_phase * 0.30);
        double drive = Math.Clamp(energy * breath * (1 + 0.45 * _smoothLevel), 0, 1);
        double swell = 0.90 + 0.10 * breath + 0.26 * _smoothLevel;

        // Une SEULE géométrie, celle du verre, mise à l'échelle : aucune entrée
        // supplémentaire dans le cache de Squircle, partagé par toute l'interface
        // et vidé quand il déborde.
        var shape = Squircle.Get(w, h, CornerRadius);

        // La forme est peinte NETTE et c'est le BlurEffect qui en fait un halo.
        // Première version : une pile d'anneaux d'alpha croissant, sans flou. Elle
        // produisait des CERNES concentriques nettement visibles — c'est structurel,
        // des anneaux sont des marches, les affiner ne fait que les rapprocher.
        dc.PushOpacity(drive);
        // Sous-couche large et faible d'abord, roue principale par-dessus : dans la
        // frange extérieure seule la sous-couche subsiste, ce qui donne deux tons.
        //
        // Les silhouettes sont dilatées LARGEMENT (0,95 R et 0,55 R) et non juste
        // débordantes : mesuré, une dilatation courte laissait la bande visible du
        // halo tomber dans la QUEUE du flou, à ~0,10 d'alpha — un gris à peine teinté.
        // Il faut que le PLATEAU de couleur couvre la bande, et que le flou ne serve
        // qu'à éteindre le bord extérieur.
        DrawWheel(dc, shape, w, h, inset, _blurRadius * 0.95 * swell, 0.42, pass: 1);
        DrawWheel(dc, shape, w, h, inset, _blurRadius * 0.55 * swell, 1.00, pass: 0);
        dc.Pop();
    }

    /// <summary>Roue conique posée sur la silhouette dilatée de <paramref name="grow"/>.</summary>
    private void DrawWheel(DrawingContext dc, Geometry shape, double w, double h,
        double inset, double grow, double opacity, int pass)
    {
        double sx = (w + 2 * grow) / w;
        double sy = (h + 2 * grow) / h;
        double cx = inset + w / 2, cy = inset + h / 2;

        // Mise à l'échelle autour du centre, la forme étant tracée à l'origine :
        //   x' = cx + sx·((x + inset) − cx)
        var m = new MatrixTransform(sx, 0, 0, sy,
            sx * inset + cx * (1 - sx),
            sy * inset + cy * (1 - sy));
        m.Freeze();

        dc.PushOpacity(opacity);
        dc.PushTransform(m);
        dc.DrawGeometry(ConicBrush(pass), null, shape);
        dc.Pop();
        dc.Pop();
    }

    /// <summary>
    /// Le flou qui transforme deux silhouettes nettes en halo. C'est le seul Effect
    /// de cet élément — la règle 13.3 en autorise un par élément, et celui du verre
    /// (son ombre portée) est sur un autre élément.
    ///
    /// Le rayon est FIXE, dérivé de Spread : la respiration passe par l'échelle des
    /// silhouettes et par l'opacité, jamais par le rayon. Réaffecter un BlurEffect à
    /// chaque image invaliderait le rendu en boucle.
    ///
    /// Portée totale = grow + rayon, qui doit rester sous Inset, sinon le bord de la
    /// fenêtre tranche le halo et l'on voit une arête droite (§7.11.4).
    /// </summary>
    private void UpdateBlur()
    {
        if (!GlassEnvironment.AllowAura)
        {
            Effect = null;
            _blurRadius = 0;
            return;
        }

        // Tier 0 : tout est rendu en logiciel (RDP, machine virtuelle sans GPU).
        // Un flou gaussien par image y est hors budget — l'aura reste alors nette,
        // donc plus franche mais sans halo. Mieux que des saccades (règle 12.6).
        bool gpu = (RenderCapability.Tier >> 16) >= 2;
        _blurRadius = Math.Max(4, Math.Min(Spread, (Inset - 2) / Reach));

        Effect = gpu
            ? new BlurEffect
            {
                Radius = _blurRadius,
                KernelType = KernelType.Gaussian,
                RenderingBias = RenderingBias.Performance,
            }
            : null;
    }

    /// <summary>Roue conique posée sur la silhouette et mise en rotation.
    /// La passe 1 tourne à l'ENVERS, plus lentement et décalée d'un demi-tour : les
    /// deux roues se croisent et les teintes se recomposent en permanence, ce qui
    /// donne un nuage de couleurs plutôt qu'un gyrophare. C'est exactement le couple
    /// `auraSpin 9s` / `auraSpinRev 14s` du modèle.</summary>
    private Brush ConicBrush(int pass)
    {
        // Cadences calées sur le modèle : 9 s le tour pour la roue principale,
        // 14 s en sens inverse pour la sous-couche — d'où le rapport −9/14 = −0,643.
        // _phase avance de 3,0 par seconde (0,15 × 20 Hz), donc 13,3 × 3,0 = 40 °/s.
        double turn = pass == 0 ? 1.0 : -0.643;
        double degrees = _phase * 13.3 * Speed * turn + (pass == 0 ? 0 : 180);

        var rotate = new RotateTransform(degrees, 0.5, 0.5);
        rotate.Freeze();

        var brush = new ImageBrush(_wheel ?? ConicWheel.Get(_palette))
        {
            Stretch = Stretch.Fill,
            TileMode = TileMode.None,
            RelativeTransform = rotate,
        };
        brush.Freeze();
        return brush;
    }

    private static void OnEnergyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var aura = (AuraLayer)d;
        if ((double)e.NewValue > 0.005) aura.StartClock();
    }

    private static void OnGeometryChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((AuraLayer)d).UpdateBlur();

    /// <summary>
    /// §7.10.13, point 3 — gèle l'horloge le temps d'un déplacement de fenêtre. Le halo
    /// reste peint à sa phase courante ; c'est son `BlurEffect`, recalculé 20 fois par
    /// seconde, qu'on suspend. Il ne raconte rien pendant qu'on déplace la fenêtre.
    /// </summary>
    public void SetMotionSuspended(bool suspended)
    {
        if (_motionSuspended == suspended) return;
        _motionSuspended = suspended;

        if (suspended)
        {
            _clock?.Stop();
            return;
        }
        if (Energy > 0.005 || _smoothLevel > 0.01) StartClock();
    }

    private bool _motionSuspended;

    private void StartClock()
    {
        if (!GlassEnvironment.AllowMotion || _motionSuspended) return;

        if (_clock is null)
        {
            // 20 Hz et non 30 : le halo est flou et tourne lentement, la cadence ne se
            // voit pas — alors que le BlurEffect, lui, se paie. Mesuré sur cette
            // machine : 547 ms de CPU sur 3 s en écoute à 30 Hz, contre 188 ms pour la
            // version sans flou. Un tiers de rendus en moins pour un résultat
            // visuellement identique. L'ondulation du contour, elle, garde ses 30 Hz
            // sur l'horloge de GlassSurface : elle porte des arêtes, pas un dégradé.
            _clock = new DispatcherTimer(DispatcherPriority.Render)
            {
                Interval = TimeSpan.FromMilliseconds(50),
            };
            _clock.Tick += OnTick;
        }
        if (!_clock.IsEnabled) _clock.Start();
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (Energy < 0.005 && _smoothLevel < 0.01)
        {
            _clock!.Stop();
            _phase = 0;
            _smoothLevel = 0;
            InvalidateVisual();
            return;
        }

        // Attaque rapide, relâchement lent : la voix fait gonfler l'aura d'un coup,
        // elle redescend en douceur. Sans cette asymétrie, l'aura clignote au rythme
        // des syllabes et devient insupportable.
        // Coefficients par TICK : réglés pour 20 Hz. Les remonter en même temps que la
        // cadence, sinon les constantes de temps changent.
        double target = Math.Clamp(Level, 0, 1);
        _smoothLevel += (target - _smoothLevel) * (target > _smoothLevel ? 0.55 : 0.13);

        // Incrément compensé : 0,15 à 20 Hz = 0,10 à 30 Hz. Toutes les vitesses
        // dérivées de _phase (rotation des roues, respiration) restent inchangées.
        _phase += 0.15;
        InvalidateVisual();
    }

    private void OnEnvironmentChanged(object? sender, EventArgs e)
    {
        UpdateBlur();
        if (!GlassEnvironment.AllowAura)
        {
            BeginAnimation(EnergyProperty, null);
            Energy = 0;
            _clock?.Stop();
        }
        InvalidateVisual();
    }
}
