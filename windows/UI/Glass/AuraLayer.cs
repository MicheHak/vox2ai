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
//     ici, un point chaud qui orbite dans la roue conique ;
//   • le mouvement RACONTE l'état — écoute, parole, réflexion ont chacun leur
//     palette, leur vitesse et leur amplitude (voir GlassTheme.Aura).
//
// Contrainte de rendu : cette couche vit dans la MARGE transparente qui entoure le
// verre. Tout ce qu'elle dessine au-delà est coupé net par le bord de la fenêtre —
// d'où un budget de portée dérivé d'Inset et respecté À L'AMPLITUDE MAXIMALE de la
// respiration, jamais au repos seulement (§7.11.4).
//
// ─── DEUX PASSES : le contour NET et la brume (§7.11.4, Annexe D 136) ───────────
//
// La version précédente posait UN SEUL BlurEffect, de 13 unités, sur tout l'élément :
// les deux silhouettes qu'elle dessinait étaient donc floutées ENSEMBLE, et il ne
// restait aucune arête. D'où le verdict d'usage — « le glow est un peu large » : il
// n'était pas trop grand, il était intégralement diffus, et un nuage sans bord n'a
// pas de taille lisible.
//
// La recette de référence, identique chez Apple (halo Apple Intelligence) et dans les
// bordures animées en conic-gradient du web, est en DEUX couches du même dégradé :
//   • une couche NETTE, serrée contre la silhouette — c'est elle qu'on voit, elle
//     donne le bord et la saturation ;
//   • une copie FLOUTÉE et large dessous, à faible opacité — elle ne donne que
//     l'atmosphère et le décollement.
// Un Effect ne pouvant s'appliquer qu'à un élément entier (règle 13.3), les deux
// passes sont deux enfants visuels distincts de cette couche : la brume en premier,
// le contour par-dessus. AuraLayer elle-même ne dessine plus rien et ne porte donc
// aucun Effect.
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace VoxLocal.UI.Glass;

public sealed class AuraLayer : FrameworkElement
{
    /// <summary>Plafond du gonflement de respiration (voir <see cref="Swell"/>). Le
    /// budget de portée est calculé à CETTE valeur : dimensionner le halo au repos
    /// puis le laisser gonfler, c'était le faire trancher par le bord de la fenêtre
    /// une fois sur deux, au sommet de chaque inspiration.</summary>
    private const double SwellMax = 1.30;

    /// <summary>Facteur d'agrandissement de la roue dans son propre repère relatif.
    /// Une roue tournée autour du centre de sa boîte n'en couvre plus les COINS : à
    /// 45°, le carré unité tourné laisse quatre triangles de 0,293 de côté sans aucune
    /// peinture (TileMode.None ⇒ transparent), soit un trou qui fait le tour de la
    /// carte au rythme de la rotation. C'est ce que l'usage décrivait par « le glow ne
    /// tourne pas entièrement autour de la bulle ». √2 suffit à couvrir le carré unité
    /// quel que soit l'angle ; 1,45 laisse une marge. L'agrandissement est GRATUIT :
    /// un dégradé conique ne dépend que de l'angle, le dilater autour de son centre ne
    /// change pas une teinte.</summary>
    private const double Cover = 1.45;

    private static readonly Color[] Neutral = { Color.FromRgb(0x4C, 0x8D, 0xFF) };

    public static readonly DependencyProperty EnergyProperty = DependencyProperty.Register(
        nameof(Energy), typeof(double), typeof(AuraLayer),
        new PropertyMetadata(0.0, OnEnergyChanged));

    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(
        nameof(Level), typeof(double), typeof(AuraLayer),
        new PropertyMetadata(0.0));

    public static readonly DependencyProperty InsetProperty = DependencyProperty.Register(
        nameof(Inset), typeof(double), typeof(AuraLayer),
        new PropertyMetadata(14.0, OnGeometryChanged));

    public static readonly DependencyProperty CornerRadiusProperty = DependencyProperty.Register(
        nameof(CornerRadius), typeof(double), typeof(AuraLayer),
        new PropertyMetadata(999.0, OnRepaintNeeded));

    public static readonly DependencyProperty SpreadProperty = DependencyProperty.Register(
        nameof(Spread), typeof(double), typeof(AuraLayer),
        new PropertyMetadata(17.0, OnGeometryChanged));

    public static readonly DependencyProperty SpeedProperty = DependencyProperty.Register(
        nameof(Speed), typeof(double), typeof(AuraLayer),
        new PropertyMetadata(1.0, OnRepaintNeeded));

    private readonly Pass _bloom;
    private readonly Pass _rim;

    private Color[] _palette = Neutral;
    private ImageSource? _wheel;
    private DispatcherTimer? _clock;
    private double _phase;
    private double _smoothLevel;
    private bool _motionSuspended;
    private bool _pulsing;

    // Budget de portée, recalculé par UpdateGeometry.
    private double _bloomBlur = 12;
    private double _bloomGrow = 8;
    private double _rimBlur = 2.5;
    private double _rimGrow = 2.5;
    private bool _bloomEnabled = true;

    public AuraLayer()
    {
        // Ordre = profondeur : la brume d'abord, le contour net par-dessus.
        _bloom = new Pass(this, sharp: false);
        _rim = new Pass(this, sharp: true);
        AddVisualChild(_bloom);
        AddVisualChild(_rim);

        // Purement décorative : elle ne doit intercepter aucun clic — le badge se
        // déplace en attrapant la souris sur le verre, qui est AU-DESSUS d'elle.
        IsHitTestVisible = false;
        Focusable = false;
        UpdateGeometry();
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
    /// Doit valoir exactement le Margin de la GlassSurface qu'elle accompagne : c'est
    /// à la fois le calage du halo et le budget dans lequel il doit tenir.</summary>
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

    /// <summary>Portée voulue du halo au-delà de la silhouette, en unités WPF. Elle est
    /// TOUJOURS rabotée pour tenir sous <see cref="Inset"/> — sinon la fenêtre coupe le
    /// dégradé au ras et l'on voit une arête droite. C'est bien un réglage et non une
    /// simple borne : jusqu'au correctif d'Annexe D 136 la portée valait toujours le
    /// maximum permis par Inset, et la propriété ne servait à rien.</summary>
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
        Repaint();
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

    /// <summary>
    /// §7.11.6 — BATTEMENT D'ATTENTE. La machine travaille et ne peut rien dire de son
    /// avancement : le halo bat à ~1,1 s, entre 44 % et 100 % de son intensité.
    ///
    /// Ce n'est **pas** une animation de plus. Une `DoubleAnimation` en
    /// `RepeatBehavior.Forever` sur <see cref="Energy"/> ferait tourner le rappel de
    /// propriété à la cadence de composition — 60 Hz — et chaque passage repeindrait
    /// les DEUX passes, donc rerait leurs deux `BlurEffect`. L'horloge de l'aura est à
    /// 20 Hz précisément parce que le flou se paie (§7.11.4). Le battement réutilise
    /// donc la sinusoïde de respiration qui tourne déjà sur cette horloge : à l'image
    /// près, c'est exactement le même nombre de rendus qu'un halo au repos.
    /// </summary>
    public void SetPulsing(bool pulsing)
    {
        if (_pulsing == pulsing) return;
        _pulsing = pulsing;
        if (pulsing && Energy > 0.005) StartClock();
        Repaint();
    }

    /// <summary>Le battement est-il armé ? En LECTURE SEULE et pour les tests
    /// (Annexe D 141) : c'est le seul état observable qui distingue « la machine
    /// travaille » de « le halo respire », et il se pose sans dépendre de
    /// <see cref="GlassEnvironment.AllowAura"/> — donc il est vérifiable partout.</summary>
    internal bool IsPulsing => _pulsing;

    /// <summary>§7.11.3 (P1) — l'horloge 20 Hz du halo tourne-t-elle ? Sonde de test :
    /// une bulle non-récente au repos doit l'avoir arrêtée (ses deux <c>BlurEffect</c> ne
    /// se recalculent plus). Pendant du <see cref="GlassSurface.IsPulseRunning"/>.</summary>
    internal bool IsClockRunning => _clock is { IsEnabled: true };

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

    // ─── Les deux passes ─────────────────────────────────────────────────────

    protected override int VisualChildrenCount => 2;

    protected override Visual GetVisualChild(int index) => index == 0 ? _bloom : _rim;

    /// <summary>Taille désirée NULLE, comme n'importe quel décor : la bulle est en
    /// SizeToContent, une aura qui réclamerait de la place ferait grandir la fenêtre
    /// qu'elle entoure. Le Grid parent l'étire de toute façon sur toute la cellule.</summary>
    protected override Size MeasureOverride(Size availableSize)
    {
        _bloom.Measure(availableSize);
        _rim.Measure(availableSize);
        return new Size();
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var box = new Rect(finalSize);
        _bloom.Arrange(box);
        _rim.Arrange(box);
        return finalSize;
    }

    /// <summary>Un enfant visuel par passe. Il ne porte aucun état : tout vient de
    /// l'AuraLayer propriétaire, il n'apporte que son propre Effect (règle 13.3).</summary>
    private sealed class Pass : FrameworkElement
    {
        private readonly AuraLayer _owner;
        private readonly bool _sharp;

        internal Pass(AuraLayer owner, bool sharp)
        {
            _owner = owner;
            _sharp = sharp;
            IsHitTestVisible = false;
            Focusable = false;
            // La roue est peinte en 256 px puis agrandie : l'interpolation bilinéaire
            // lisse le dégradé avant même le flou.
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.LowQuality);
        }

        protected override void OnRender(DrawingContext dc)
            => _owner.RenderPass(dc, RenderSize, _sharp);
    }

    /// <summary>Gonflement de respiration, borné par <see cref="SwellMax"/> — c'est ce
    /// plafond qui rend le budget de portée honnête.</summary>
    private double Swell(double breath)
        => Math.Min(SwellMax, 0.90 + 0.10 * breath + 0.26 * _smoothLevel);

    private void RenderPass(DrawingContext dc, Size size, bool sharp)
    {
        double energy = Math.Clamp(Energy, 0, 1);
        if (energy < 0.01 || !GlassEnvironment.AllowAura) return;
        if (!sharp && !_bloomEnabled) return;

        double inset = Inset;
        double w = size.Width - 2 * inset;
        double h = size.Height - 2 * inset;
        if (w <= 2 || h <= 2) return;

        // Respiration lente, ~7 s le cycle : l'aura ne clignote pas, elle inspire.
        // En ATTENTE (§7.11.6), la même sinusoïde change d'amplitude et de cadence et
        // devient un battement de 1,1 s — c'est le seul écart, et il ne coûte rien.
        double breath = _pulsing
            ? 0.72 + 0.28 * Math.Sin(_phase * 1.85)
            : 0.82 + 0.18 * Math.Sin(_phase * 0.30);
        double drive = Math.Clamp(energy * breath * (1 + 0.45 * _smoothLevel), 0, 1);

        if (sharp)
        {
            DrawRim(dc, w, h, inset, drive);
            return;
        }

        // Brume : deux roues contra-rotatives, une seule géométrie mise à l'échelle —
        // aucune entrée supplémentaire dans le cache de Squircle, partagé par toute
        // l'interface et vidé quand il déborde (Annexe D 43).
        //
        // Sous-couche large et faible d'abord, roue principale par-dessus : dans la
        // frange extérieure seule la sous-couche subsiste, ce qui donne deux tons.
        double swell = Swell(breath);
        var body = Squircle.Get(w, h, CornerRadius);

        // 0,78 et non 1,00 : la brume n'est plus ce qu'on regarde, elle est ce qui
        // décolle la carte du fond. C'est le contour net qui porte la lecture.
        dc.PushOpacity(drive * 0.78);
        DrawWheel(dc, body, w, h, inset, _bloomGrow * swell, 0.42, pass: 1);
        DrawWheel(dc, body, w, h, inset, _bloomGrow * 0.58 * swell, 1.00, pass: 0);
        dc.Pop();
    }

    /// <summary>
    /// Le contour NET, serré contre la silhouette. C'est la couche qui manquait.
    ///
    /// Sa dilatation est un VRAI décalage — <c>Squircle.Get(w + 2g, h + 2g, r + g)</c>
    /// — et non une mise à l'échelle comme la brume : à l'échelle, un rayon de 26 sur
    /// une carte de 320 devient 26,5 au lieu de 29, et le liseré s'amincit dans les
    /// coins d'un sixième de son épaisseur. Invisible sous 13 unités de flou, très
    /// visible sur une arête. Le coût en cache reste d'une géométrie par taille de
    /// surface parce que <see cref="_rimGrow"/> est CONSTANT : la respiration passe
    /// par l'opacité et par la brume, jamais par l'épaisseur du contour.
    /// </summary>
    private void DrawRim(DrawingContext dc, double w, double h, double inset, double drive)
    {
        double g = _rimGrow;
        var shape = Squircle.Get(w + 2 * g, h + 2 * g, CornerRadius + g);

        var move = new TranslateTransform(inset - g, inset - g);
        move.Freeze();

        dc.PushOpacity(drive * 0.92);
        dc.PushTransform(move);
        dc.DrawGeometry(ConicBrush(0), null, shape);
        dc.Pop();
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
    /// Budget de portée et flous des deux passes.
    ///
    /// Tout ce que l'aura peint doit tenir dans <see cref="Inset"/>, sinon le bord de
    /// la fenêtre tranche le halo et l'on voit une arête droite (§7.11.4). Le budget
    /// est donc réparti explicitement, et vérifié à l'amplitude MAXIMALE de la
    /// respiration :
    ///
    ///     brume  : _bloomGrow × SwellMax + _bloomBlur ≤ budget
    ///     contour: _rimGrow            + _rimBlur     ≪ budget
    ///
    /// Les rayons sont FIXES : la respiration passe par l'échelle des silhouettes et
    /// par l'opacité, jamais par le rayon. Réaffecter un BlurEffect à chaque image
    /// invaliderait le rendu en boucle.
    /// </summary>
    private void UpdateGeometry()
    {
        // 1,5 unité de garde : le flou gaussien de WPF déborde légèrement du rayon
        // annoncé, et l'anticrénelage de la silhouette mange un demi-pixel.
        double budget = Math.Max(4, Math.Min(Spread, Inset - 1.5));

        _bloomBlur = budget * 0.50;
        _bloomGrow = budget * 0.50 / SwellMax;

        // Le contour vit dans le premier cinquième du budget : c'est ce qui fait la
        // différence entre un liseré lumineux et un nuage. Borné en absolu pour qu'il
        // reste un liseré même sur une grande carte.
        _rimGrow = Math.Clamp(budget * 0.115, 1.25, 4.0);
        _rimBlur = Math.Clamp(budget * 0.105, 1.25, 4.0);

        if (!GlassEnvironment.AllowAura)
        {
            _bloom.Effect = null;
            _rim.Effect = null;
            _bloomEnabled = false;
            return;
        }

        // Tier 0 : tout est rendu en logiciel (RDP, machine virtuelle sans GPU).
        // Deux flous gaussiens par image y sont hors budget. On garde alors le seul
        // contour, NET — un liseré franc reste juste, alors qu'une brume de 20 unités
        // sans flou serait une bande de couleur à bord dur. Mieux vaut moins que faux
        // (règle 12.6).
        bool gpu = (RenderCapability.Tier >> 16) >= 2;
        _bloomEnabled = gpu;
        _bloom.Effect = gpu ? Blur(_bloomBlur) : null;
        _rim.Effect = gpu ? Blur(_rimBlur) : null;
    }

    private static BlurEffect Blur(double radius) => new()
    {
        Radius = radius,
        KernelType = KernelType.Gaussian,
        RenderingBias = RenderingBias.Performance,
    };

    /// <summary>Roue conique posée sur la silhouette et mise en rotation.
    /// La passe 1 tourne à l'ENVERS, plus lentement et décalée d'un demi-tour : les
    /// deux roues se croisent et les teintes se recomposent en permanence, ce qui
    /// donne un nuage de couleurs plutôt qu'un gyrophare. C'est exactement le couple
    /// `auraSpin 9s` / `auraSpinRev 14s` du modèle.</summary>
    private ImageBrush ConicBrush(int pass)
    {
        // Cadences calées sur le modèle : 9 s le tour pour la roue principale,
        // 14 s en sens inverse pour la sous-couche — d'où le rapport −9/14 = −0,643.
        // _phase avance de 3,0 par seconde (0,15 × 20 Hz), donc 13,3 × 3,0 = 40 °/s.
        double turn = pass == 0 ? 1.0 : -0.643;
        double degrees = _phase * 13.3 * Speed * turn + (pass == 0 ? 0 : 180);

        // L'agrandissement précède la rotation, tous deux autour du centre relatif :
        // sans lui, la roue tournée laisse les coins de la boîte SANS PEINTURE (voir
        // Cover). Les deux transformations commutent, l'ordre n'est que déclaratif.
        var spin = new TransformGroup();
        spin.Children.Add(new ScaleTransform(Cover, Cover, 0.5, 0.5));
        spin.Children.Add(new RotateTransform(degrees, 0.5, 0.5));
        spin.Freeze();

        var brush = new ImageBrush(_wheel ?? ConicWheel.Get(_palette))
        {
            Stretch = Stretch.Fill,
            TileMode = TileMode.None,
            RelativeTransform = spin,
        };
        brush.Freeze();
        return brush;
    }

    /// <summary>Invalide les DEUX passes. AuraLayer ne dessinant plus rien elle-même,
    /// `InvalidateVisual()` sur elle seule ne repeindrait strictement rien — d'où le
    /// remplacement de tous les `AffectsRender` par des rappels explicites.</summary>
    private void Repaint()
    {
        _bloom.InvalidateVisual();
        _rim.InvalidateVisual();
    }

    /// <summary>Fige la phase de rotation des roues et le niveau audio lissé.
    /// RÉSERVÉ AUX TESTS (§7.11.4). Les deux ne sont écrits que par l'horloge, qui est
    /// un DispatcherTimer : hors application, la seule phase atteignable serait 0 —
    /// exactement l'angle où la roue tournée couvre encore toute sa boîte, donc le seul
    /// où le défaut de couverture d'Annexe D 136 ne se voit PAS. Et le seul niveau
    /// atteignable serait 0, donc jamais le gonflement maximal que le budget de portée
    /// doit précisément encaisser.</summary>
    internal void SetPhaseForTest(double phase, double smoothLevel = 0)
    {
        _phase = phase;
        _smoothLevel = Math.Clamp(smoothLevel, 0, 1);
        Repaint();
    }

    private static void OnEnergyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var aura = (AuraLayer)d;
        if ((double)e.NewValue > 0.005) aura.StartClock();
        aura.Repaint();
    }

    private static void OnGeometryChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var aura = (AuraLayer)d;
        aura.UpdateGeometry();
        aura.Repaint();
    }

    private static void OnRepaintNeeded(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((AuraLayer)d).Repaint();

    /// <summary>
    /// §7.10.13, point 3 — gèle l'horloge le temps d'un déplacement de fenêtre. Le halo
    /// reste peint à sa phase courante ; ce sont ses deux `BlurEffect`, recalculés 20 fois
    /// par seconde, qu'on suspend. Il ne raconte rien pendant qu'on déplace la fenêtre.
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
            Repaint();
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
        Repaint();
    }

    private void OnEnvironmentChanged(object? sender, EventArgs e)
    {
        UpdateGeometry();
        if (!GlassEnvironment.AllowAura)
        {
            BeginAnimation(EnergyProperty, null);
            Energy = 0;
            _clock?.Stop();
        }
        Repaint();
    }
}
