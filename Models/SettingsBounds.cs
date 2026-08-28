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
}
