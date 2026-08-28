// Models/SettingsBounds.cs — bornes, formules et défauts déclarés UNE fois (§2-O3, audit du 29/07/2026).
namespace VoxLocal.Models;

/// <summary>
/// §2-O3 (audit du 29/07/2026) : les petites doubles sources de vérité regroupées en
/// un point unique greppable. Chaque borne, formule ou défaut ci-dessous vivait à
/// l'identique en deux ou trois exemplaires (<c>SettingsService.Sanitize</c>,
/// <c>SettingsWindow</c>, <c>NoteBubbleManager</c>, <c>BadgeWindow</c>, <c>Settings</c>) ;
/// un correctif appliqué à une copie et pas aux autres passait inaperçu.
///
/// <para>N'y mettre QUE les vrais doublons. Les divergences VOULUES restent locales et
/// ne rejoignent PAS ce fichier : opacité badge 0,40 (fichier) / 0,60 (UI) — Annexe D 65,
/// §9.4 ; <c>SelectionRewrite.MaxCharacters</c> 200 (fichier) / 5 000 (UI) —
/// commentaire de <c>SettingsWindow</c> ; <c>History.MaxEntries</c> 1..10 000 (fichier) /
/// 25..1 000 (UI) — §9.5.</para>
/// </summary>
internal static class SettingsBounds
{
    // §7.9.6 : plafond du nombre de bulles simultanées, détachées comprises.
    internal const int BubbleMaxVisibleMin = 1;
    internal const int BubbleMaxVisibleMax = 12;

    /// <summary>§7.9.6 : borne <c>Bubble.MaxVisible</c> — trois appelants
    /// (Sanitize, pas-à-pas de la fenêtre, EnforceCap du gestionnaire de bulles).</summary>
    internal static int ClampMaxVisible(int value)
        => Math.Clamp(value, BubbleMaxVisibleMin, BubbleMaxVisibleMax);

    // §4.4 : l'arrêt automatique doit rester strictement supérieur à la fin de segment,
    // plafonné à 5 s. Marge fixe de 600 ms quand l'utilisateur a posé un seuil trop bas.
    internal const int AutoStopMaxMs = 5000;
    internal const int AutoStopMarginMs = 600;

    /// <summary>§4.4 : plancher de l'arrêt automatique quand il descend au niveau (ou en
    /// dessous) du silence de fin de segment — deux appelants (Sanitize, sauvegarde audio
    /// de la fenêtre).</summary>
    internal static int AutoStopFloor(int silenceMs)
        => Math.Min(AutoStopMaxMs, silenceMs + AutoStopMarginMs);

    // §9.4 : taille de police du badge selon le libellé choisi dans les Paramètres.
    internal const double BadgeFontSmall = 12.0;
    internal const double BadgeFontMedium = 14.0;
    internal const double BadgeFontLarge = 16.0;

    /// <summary>§9.4 : mapping libellé → taille de police du badge — deux appelants
    /// (le badge lui-même, l'aperçu de l'onglet Apparence). Tout libellé inconnu retombe
    /// sur « Moyenne ».</summary>
    internal static double BadgeFontSize(string? sizeName) => sizeName switch
    {
        "Petite" => BadgeFontSmall,
        "Grande" => BadgeFontLarge,
        _ => BadgeFontMedium,
    };

    // §7.12/§7.15 : modèles par défaut — à la fois valeur initiale (Settings) et repli
    // d'un modèle inconnu (Sanitize). Les constantes privées de AiPower (échelle de
    // puissance §7.16) sont HORS du périmètre O3, qui ne liste que ces quatre sites.
    internal const string DefaultModel = "claude-sonnet-5";
    internal const string DefaultAutoCorrectModel = "claude-haiku-4-5";

    /// <summary>§7.18.2 : prestataire par défaut — valeur initiale ET repli d'un
    /// identifiant absent, vide, inconnu ou d'une casse inattendue. C'est la règle de
    /// non-régression écrite une fois : un settings.json qui ignore `ai.provider` est
    /// une installation Anthropic.</summary>
    internal const string DefaultProvider = "anthropic";

    /// <summary>§7.18.4.1 : le préréglage « Personnalisé » — le SEUL identifiant admis
    /// hors table, et le repli de tout ce qui n'y figure pas. C'est aussi le défaut :
    /// avec une base URL vide, il ne prétend rien, là où un préréglage par défaut
    /// écrirait l'URL d'un fournisseur tiers dans le settings.json de tout le parc.</summary>
    internal const string CompatPresetCustom = "custom";

    /// <summary>Libellé du préréglage « Personnalisé » — l'onglet IA (§9.8) le présente
    /// à la suite des cinq autres. Ici parce que la liste déroulante et la table ne
    /// doivent pas diverger d'un nom (§2-O3).</summary>
    internal const string CompatPresetCustomLabel = "Personnalisé";

    /// <summary>
    /// §7.18.4.1 (plan 27, §2.1.1 GELÉ) : les CINQ préréglages du prestataire compatible
    /// — identifiant, nom d'affichage, base URL. Un préréglage remplit <b>l'URL seule</b> :
    /// ni modèle, ni clé, ni réglage caché.
    ///
    /// <para>Aucun identifiant de MODÈLE n'apparaît ici, et c'est la décision §7.18.6 :
    /// les catalogues des fournisseurs bougent, le modèle est un champ texte saisi.
    /// Les base URL, elles, sont des racines d'API stables, vérifiables d'un coup d'œil
    /// et corrigibles par « Personnalisé ».</para>
    /// </summary>
    internal static readonly (string Id, string Label, string BaseUrl)[] CompatPresets =
    {
        ("openai",     "OpenAI",         "https://api.openai.com/v1"),
        ("mistral",    "Mistral",        "https://api.mistral.ai/v1"),
        ("groq",       "Groq",           "https://api.groq.com/openai/v1"),
        ("openrouter", "OpenRouter",     "https://openrouter.ai/api/v1"),
        ("ollama",     "Ollama (local)", "http://localhost:11434/v1"),
    };

    /// <summary>§7.18.4.1 : la base URL d'un préréglage, ou <c>null</c> si l'identifiant
    /// est « Personnalisé », inconnu, vide ou d'une casse inattendue. Deux appelants
    /// (Sanitize, l'onglet IA) : la table ne se relit pas à la main.</summary>
    internal static string? CompatPresetBaseUrl(string? preset)
    {
        foreach (var p in CompatPresets)
            if (string.Equals(p.Id, preset, StringComparison.Ordinal))
                return p.BaseUrl;
        return null;
    }

    /// <summary>§7.18.4 : longueur maximale d'un identifiant de modèle saisi. Généreuse —
    /// les noms d'OpenRouter portent l'éditeur (<c>fournisseur/modèle-date</c>) — mais
    /// bornée : au-delà, c'est un collage accidentel, pas un modèle.</summary>
    internal const int CompatModelMaxLength = 100;

    /// <summary>§7.18.4 : trim + plafond d'un identifiant de modèle — deux appelants
    /// (le modèle et le modèle rapide de Sanitize).</summary>
    internal static string ClampCompatModel(string? model)
    {
        var t = (model ?? "").Trim();
        return t.Length <= CompatModelMaxLength ? t : t[..CompatModelMaxLength];
    }
}
