// UI/Glass/GlassTheme.cs — jetons de couleur du langage Liquid Glass (§7.10.2).
// Une SEULE source de vérité pour les deux thèmes : les styles XAML ne référencent
// que des DynamicResource « Glass.* », dont la valeur est réécrite ici quand le thème
// système ou les réglages d'accessibilité changent (règles 3.2 et 11.8).
//
// Pourquoi en C# plutôt qu'en deux ResourceDictionary : un dictionnaire par thème
// duplique 40 clés et laisse dériver les deux copies. Ici, chaque jeton a ses deux
// valeurs côte à côte, sur la même ligne.
using System.Windows;
using System.Windows.Media;

namespace VoxLocal.UI.Glass;

internal static class GlassTheme
{
    /// <summary>Teinte de base du matériau (règle 7, « teinte de base »).</summary>
    internal static Color MaterialBase { get; private set; } = Color.FromRgb(0x11, 0x18, 0x22);

    internal static Color Accent { get; private set; } = Color.FromRgb(0x6E, 0xA8, 0xFF);

    internal static void Initialize()
    {
        GlassEnvironment.Initialize();
        Apply();
        GlassEnvironment.Changed += (_, _) => Apply();
    }

    /// <summary>Réécrit tous les jetons dans les ressources de l'application.</summary>
    internal static void Apply()
    {
        var app = Application.Current;
        if (app is null) return;

        bool dark = GlassEnvironment.IsDark;
        bool hc = GlassEnvironment.HighContrast;
        var r = app.Resources;

        MaterialBase = dark ? Rgb(0x11, 0x18, 0x22) : Rgb(0xF4, 0xF6, 0xFA);
        Accent = dark ? Rgb(0x6E, 0xA8, 0xFF) : Rgb(0x1D, 0x5F, 0xD6);

        // ─── Texte ───────────────────────────────────────────────────────────
        // Règle 11.1 : contraste ≥ 4,5:1 mesuré APRÈS flou. #F2F5F9 sur le matériau
        // sombre le plus clair admissible (opacité 60 % sur fond blanc) reste ≥ 7:1.
        // Le texte secondaire est la première victime d'un fond flouté : les valeurs
        // « grises élégantes » habituelles (#525E6D, #ADB8C6) tombent sous 4,5:1 dès
        // que la surface s'assombrit un peu. Resserrées vers le texte principal.
        Set(r, "Glass.Text.Primary", hc ? SystemColors.WindowTextColor : dark ? Rgb(0xF7, 0xF9, 0xFC) : Rgb(0x06, 0x0C, 0x16));
        // #2A3341 / #DCE3EC : valeurs MESURÉES, pas choisies à l'œil. Avec le scrim
        // ci-dessous au-dessus d'un fond d'écran sombre, la surface tombe à L ≈ 0,37 ;
        // #394453 n'y donnait que 4,00:1. Voir §7.10.10.
        Set(r, "Glass.Text.Secondary", hc ? SystemColors.GrayTextColor : dark ? Rgb(0xDC, 0xE3, 0xEC) : Rgb(0x2A, 0x33, 0x41));
        Set(r, "Glass.Text.Disabled", hc ? SystemColors.GrayTextColor : dark ? Rgb(0x8B, 0x95, 0xA3) : Rgb(0x7B, 0x85, 0x92));
        Set(r, "Glass.Text.OnAccent", hc ? SystemColors.HighlightTextColor : dark ? Rgb(0x0A, 0x10, 0x1A) : Colors.White);

        // ─── Accent (règle 7.3 : deux éléments teintés par écran, maximum) ────
        Set(r, "Glass.Accent", hc ? SystemColors.HighlightColor : Accent);
        Set(r, "Glass.Accent.Fill", hc ? SystemColors.HighlightColor : Argb(dark ? 0x5C : 0x33, Accent));
        Set(r, "Glass.Accent.Fill.Hover", hc ? SystemColors.HighlightColor : Argb(dark ? 0x7A : 0x4A, Accent));
        Set(r, "Glass.Accent.Fill.Press", hc ? SystemColors.HighlightColor : Argb(dark ? 0x99 : 0x63, Accent));

        // ─── Fills posés SUR le matériau (règle 1.2 : jamais de verre sur du verre) ─
        int v = dark ? 0xFF : 0x00;
        Set(r, "Glass.Fill.Subtle", hc ? SystemColors.ControlColor : Argb(dark ? 0x14 : 0x0D, v, v, v));
        Set(r, "Glass.Fill.Standard", hc ? SystemColors.ControlColor : Argb(dark ? 0x1F : 0x14, v, v, v));
        Set(r, "Glass.Fill.Strong", hc ? SystemColors.ControlColor : Argb(dark ? 0x2E : 0x1F, v, v, v));
        Set(r, "Glass.Fill.Hover", hc ? SystemColors.ControlLightColor : Argb(dark ? 0x2A : 0x1A, v, v, v));
        Set(r, "Glass.Fill.Press", hc ? SystemColors.ControlDarkColor : Argb(dark ? 0x3D : 0x26, v, v, v));

        // ─── Bordures : il en faut DEUX (règle 2.3) ──────────────────────────
        Set(r, "Glass.Stroke.Soft", hc ? SystemColors.WindowTextColor : Argb(dark ? 0x24 : 0x1A, v, v, v));
        Set(r, "Glass.Stroke.Strong", hc ? SystemColors.WindowTextColor : Argb(dark ? 0x47 : 0x33, v, v, v));
        Set(r, "Glass.Divider", hc ? SystemColors.WindowTextColor : Argb(dark ? 0x1C : 0x14, v, v, v));

        // ─── Surfaces de fenêtre ─────────────────────────────────────────────
        // Scrim : voile posé sur le backdrop DWM pour garantir le contraste du texte
        // quel que soit le fond d'écran (règle 11.1, « pire fond réel »).
        // Dégradé et non aplat : un voile uniforme aplatit l'Acrylic et donne la
        // fameuse « dalle grise ». Assez dense pour tenir 4,5:1 sur le pire fond
        // réel (règle 11.1), assez léger pour laisser vivre le matériau.
        SetGradient(r, "Glass.Window.Scrim",
            hc ? SystemColors.WindowColor : dark ? Argb(0xA8, 0x0A, 0x0F, 0x17) : Argb(0xB8, 0xFF, 0xFF, 0xFF),
            hc ? SystemColors.WindowColor : dark ? Argb(0xC8, 0x08, 0x0C, 0x14) : Argb(0xD8, 0xF4, 0xF7, 0xFC));
        // Repli quand le backdrop DWM est indisponible (Windows 10, RDP) — opaque.
        Set(r, "Glass.Window.Solid", hc ? SystemColors.WindowColor : dark ? Rgb(0x15, 0x1B, 0x25) : Rgb(0xF7, 0xF9, 0xFC));
        // Popups (menus déroulants) : fenêtres à part, sans backdrop → quasi opaques.
        Set(r, "Glass.Popup.Solid", hc ? SystemColors.WindowColor : dark ? Argb(0xF7, 0x1A, 0x21, 0x2D) : Argb(0xF7, 0xFB, 0xFC, 0xFE));

        // ─── Couleurs sémantiques (règle 7.6 : jamais la couleur SEULE) ──────
        Set(r, "Glass.State.Idle", Rgb(0x9C, 0xA3, 0xAF));
        Set(r, "Glass.State.Listening", Rgb(0xF5, 0xA5, 0x24));
        Set(r, "Glass.State.Speaking", Rgb(0xFF, 0x5A, 0x5F));
        Set(r, "Glass.State.Processing", Rgb(0x5B, 0x9B, 0xFF));
        Set(r, "Glass.State.Success", Rgb(0x30, 0xD1, 0x58));
        Set(r, "Glass.State.Error", Rgb(0xFF, 0x45, 0x3A));
        Set(r, "Glass.State.Warning", hc ? SystemColors.WindowTextColor : dark ? Rgb(0xFF, 0xB4, 0x6B) : Rgb(0xB4, 0x54, 0x09));

        // ─── Vumètre (§5.1.7) ────────────────────────────────────────────────
        Set(r, "Glass.Meter.Track", Argb(dark ? 0x33 : 0x24, v, v, v));

        // Pastille des curseurs : toujours claire, pour rester lisible sur les deux
        // thèmes (elle est posée sur un rail teinté, pas sur le fond).
        Set(r, "Glass.Knob", hc ? SystemColors.WindowTextColor : dark ? Rgb(0xEE, 0xF2, 0xF7) : Colors.White);
    }

    /// <summary>Brosse figée d'un jeton — pour le code de rendu (LevelMeter, GlassSurface).</summary>
    internal static SolidColorBrush Brush(string key)
        => Application.Current?.TryFindResource(key) as SolidColorBrush ?? Brushes.Gray;

    /// <summary>Couleur d'un jeton.</summary>
    internal static Color ColorOf(string key)
        => Application.Current?.TryFindResource(key) is SolidColorBrush b ? b.Color : Colors.Gray;

    private static void Set(ResourceDictionary r, string key, Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        r[key] = brush;
    }

    private static void SetGradient(ResourceDictionary r, string key, Color top, Color bottom)
    {
        var brush = new LinearGradientBrush(top, bottom, new Point(0.5, 0), new Point(0.5, 1));
        brush.Freeze();
        r[key] = brush;
    }

    // Paramètres en int : les valeurs viennent souvent d'un ternaire (dark ? … : …),
    // qui n'est pas une constante et ne se convertit donc pas implicitement en byte.
    private static Color Rgb(int r, int g, int b) => Color.FromRgb((byte)r, (byte)g, (byte)b);

    private static Color Argb(int a, int r, int g, int b) => Color.FromArgb((byte)a, (byte)r, (byte)g, (byte)b);

    private static Color Argb(int a, Color c) => Color.FromArgb((byte)a, c.R, c.G, c.B);
}
