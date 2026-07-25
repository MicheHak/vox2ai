// UI/Glass/GlassEnvironment.cs — capacités machine et réglages d'accessibilité (§7.10.6).
// Règle 11 (non négociable) et règle 12.6 : détecter au démarrage, prévoir un chemin
// dégradé, et RÉAGIR À CHAUD (SystemParameters.StaticPropertyChanged + WM_SETTINGCHANGE
// relayé par SystemEvents).
//
// Correspondance Apple → Windows (tableau « Mapping des réglages système ») :
//   Reduce Transparency → HKCU\...\Themes\Personalize\EnableTransparency = 0
//   Increase Contrast   → SystemParameters.HighContrast
//   Reduce Motion       → SystemParameters.ClientAreaAnimation = false
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace VoxLocal.UI.Glass;

/// <summary>Réglage utilisateur des effets de verre (§9.4). « Auto » suit Windows,
/// ce qui est le comportement correct par défaut ; « Toujours » permet de garder le
/// matériau alors que les effets de transparence de Windows sont coupés — cas fréquent
/// sur les machines réglées pour les performances, où l'interface tomberait sinon
/// systématiquement en mode dégradé opaque. Le contraste élevé, lui, n'est jamais
/// contournable (règle 11.4).</summary>
internal enum GlassMode
{
    Auto,
    Always,
    Never,
}

internal static class GlassEnvironment
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    private static bool _initialized;

    /// <summary>Le matériau peut être rendu : GPU capable, transparence système active,
    /// contraste élevé inactif. Faux ⇒ chemin dégradé opaque (règle 11.7 : il doit
    /// rester BEAU, pas cassé).</summary>
    internal static bool AllowMaterial { get; private set; } = true;

    /// <summary>Reflets spéculaires et lueur d'appui — coupés en transparence réduite
    /// ou sur GPU faible (règle 12.6).</summary>
    internal static bool AllowLighting { get; private set; } = true;

    /// <summary>Ressorts et morphs — coupés en « mouvement réduit » (règle 11.5).</summary>
    internal static bool AllowMotion { get; private set; } = true;

    /// <summary>Thème système. Les grandes surfaces s'y adaptent sans basculer (règle 3.2).</summary>
    internal static bool IsDark { get; private set; } = true;

    internal static bool HighContrast { get; private set; }

    /// <summary>Arbitrage entre les réglages Windows et le choix explicite de
    /// l'utilisateur dans les paramètres de VoxLocal (§9.4).</summary>
    internal static GlassMode Mode { get; private set; } = GlassMode.Auto;

    /// <summary>Levé sur le thread UI quand l'un des réglages ci-dessus change.</summary>
    internal static event EventHandler? Changed;

    internal static void SetMode(GlassMode mode)
    {
        if (Mode == mode) return;
        Mode = mode;
        if (Refresh()) Changed?.Invoke(null, EventArgs.Empty);
    }

    internal static GlassMode ParseMode(string? value) => value switch
    {
        "Toujours" => GlassMode.Always,
        "Jamais" => GlassMode.Never,
        _ => GlassMode.Auto,
    };

    internal static void Initialize()
    {
        if (_initialized) return;
        _initialized = true;

        Refresh();

        SystemParameters.StaticPropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(SystemParameters.HighContrast)
                or nameof(SystemParameters.ClientAreaAnimation))
                Post();
        };

        // Thème clair/sombre et « effets de transparence » ne passent pas par
        // SystemParameters : c'est un WM_SETTINGCHANGE, relayé ici. L'événement
        // arrive sur un thread quelconque → repasser par le Dispatcher.
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color
                or UserPreferenceCategory.VisualStyle or UserPreferenceCategory.Accessibility)
                Post();
        };
    }

    private static void Post()
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null) return;
        dispatcher.BeginInvoke(new Action(() =>
        {
            if (!Refresh()) return;
            Changed?.Invoke(null, EventArgs.Empty);
        }));
    }

    /// <summary>Relit tout. Retourne vrai si quelque chose a changé.</summary>
    private static bool Refresh()
    {
        bool transparency = ReadDword("EnableTransparency", 1) != 0;
        bool highContrast = SystemParameters.HighContrast;
        bool dark = ReadDword("AppsUseLightTheme", 1) == 0;

        // Règle 13.2 : pas de pixel shader ici (aucun ShaderEffect), mais le niveau
        // de rendu conditionne les dégradés et l'ombre portée. Tier 0 = tout logiciel
        // (RDP, VM sans GPU) → matériau simplifié.
        int tier = RenderCapability.Tier >> 16;

        // Le contraste élevé l'emporte toujours : il n'est jamais contourné par le
        // réglage de l'application (règle 11.4).
        bool material = Mode switch
        {
            GlassMode.Always => !highContrast,
            GlassMode.Never => false,
            _ => transparency && !highContrast,
        };
        bool motion = Mode == GlassMode.Always
            ? !highContrast
            : SystemParameters.ClientAreaAnimation && !highContrast;
        bool lighting = material && tier >= 1;

        bool changed = material != AllowMaterial || lighting != AllowLighting
                       || motion != AllowMotion || dark != IsDark || highContrast != HighContrast;

        AllowMaterial = material;
        AllowLighting = lighting;
        AllowMotion = motion;
        IsDark = dark;
        HighContrast = highContrast;
        return changed;
    }

    private static int ReadDword(string name, int fallback)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            return key?.GetValue(name) is int value ? value : fallback;
        }
        catch
        {
            // Clé absente ou stratégie de groupe restrictive : on garde le défaut.
            return fallback;
        }
    }

    /// <summary>Résumé pour le journal au démarrage (jamais de texte transcrit — §10.3).</summary>
    internal static string Describe()
        => $"matériau={AllowMaterial}, éclairage={AllowLighting}, mouvement={AllowMotion}, " +
           $"thème={(IsDark ? "sombre" : "clair")}, contraste élevé={HighContrast}, " +
           $"tier de rendu={RenderCapability.Tier >> 16}";
}
