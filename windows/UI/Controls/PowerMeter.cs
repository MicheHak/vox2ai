// UI/Controls/PowerMeter.cs — indicateur de puissance de l'IA (§7.16.6)
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using VoxLocal.Services;
using VoxLocal.UI.Glass;

namespace VoxLocal.UI.Controls;

/// <summary>
/// Capsule qui se remplit avec le cran, PLEINE au cran 5. Calqué sur
/// <see cref="LevelMeter"/> : aucune allocation au rendu (§7.5), brosses figées, jamais
/// focusable (§7.2), capsule et non rond (§7.10.3).
///
/// UNE JAUGE CONTINUE PLUTÔT QUE CINQ BARRES (choix utilisateur du 28/07). La première
/// version dessinait cinq barres de hauteur croissante, dont N allumées — l'idiome de la
/// force d'un signal, choisi parce que cinq crans sont cinq choses et non une fraction.
/// À l'écran, l'escalier se lisait comme un objet composite là où le geste, lui, est
/// continu. La lecture discrète n'est pas perdue pour autant : elle est portée par le
/// « n/5 » et par le libellé du cran, qui accompagnent toujours la jauge (règle 7.6 — la
/// forme ne porte jamais l'information seule).
///
/// LA TEINTE NE VARIE PAS AVEC LE CRAN. Une rampe vert → rouge lirait « danger » sur le
/// cran 5, qui est justement le bon quand on le demande ; le §7.10.11 veut le matériau
/// achromatique — seule la lumière derrière lui change. Le signal, c'est le REMPLISSAGE.
/// </summary>
public sealed class PowerMeter : FrameworkElement
{
    /// <summary>Le cran affiché, 1..<see cref="AiPower.MaxLevel"/>. Reste un entier :
    /// c'est la valeur du modèle, et les tests s'y accrochent. Le remplissage, lui, est
    /// continu — voir <see cref="FillProperty"/>.</summary>
    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(
        nameof(Level), typeof(int), typeof(PowerMeter),
        new FrameworkPropertyMetadata(AiPower.DefaultLevel, OnLevelChanged));

    /// <summary>Remplissage RÉELLEMENT dessiné, 0..1. Privé et animé : c'est lui qui rend
    /// le geste — la jauge se remplit sous la molette au lieu de sauter d'un cran à
    /// l'autre. Une transition PONCTUELLE, jamais entretenue (règle 12.4).</summary>
    private static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        "Fill", typeof(double), typeof(PowerMeter),
        new FrameworkPropertyMetadata(FractionOf(AiPower.DefaultLevel),
            FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Assez pour qu'on voie la jauge courir, assez court pour qu'une rafale de
    /// crans ne prenne pas de retard sur le poignet.</summary>
    private const int FillMs = 220;

    public const double NaturalWidth = 64;
    public const double NaturalHeight = 8;

    public PowerMeter()
    {
        Focusable = false;
        Width = NaturalWidth;
        Height = NaturalHeight;
    }

    public int Level
    {
        get => (int)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    private double Fill => (double)GetValue(FillProperty);

    /// <summary>Le cran 1 n'est pas « vide » : l'échelle commence à 1, pas à 0. Un cran
    /// bas doit se voir comme un peu de puissance, pas comme une jauge éteinte.</summary>
    private static double FractionOf(int level)
        => Math.Clamp(level, AiPower.MinLevel, AiPower.MaxLevel) / (double)AiPower.MaxLevel;

    private static void OnLevelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var meter = (PowerMeter)d;
        var target = FractionOf((int)e.NewValue);

        // Règle 11.5 : en mouvement réduit on SUPPRIME l'animation, on ne la remplace pas
        // par un créneau — la valeur est posée directement.
        if (!GlassEnvironment.AllowMotion)
        {
            meter.BeginAnimation(FillProperty, null);
            meter.SetValue(FillProperty, target);
            return;
        }

        meter.BeginAnimation(FillProperty, new DoubleAnimation(target, TimeSpan.FromMilliseconds(FillMs))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        double radius = h / 2;
        drawingContext.DrawRoundedRectangle(GlassTheme.Brush("Glass.Meter.Track"), null,
            new Rect(0, 0, w, h), radius, radius);

        // Jamais plus court qu'un rond : une capsule tronquée est illisible. Même règle
        // que le vumètre, et même dégradé — les deux décrivent la même énergie.
        double filled = Math.Max(h, w * Math.Clamp(Fill, 0.0, 1.0));
        drawingContext.DrawRoundedRectangle(GlassTheme.EnergyFill, null,
            new Rect(0, 0, filled, h), radius, radius);
    }
}
