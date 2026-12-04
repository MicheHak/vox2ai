// Services/SelfTestGuard.cs — les auto-tests facturés restent Anthropic (§7.18.8).
//
// POURQUOI CE FICHIER EXISTE. `--selftest-correction` (§7.15.7) et `--selftest-puissance`
// (§7.16.10) ne sont pas des diagnostics génériques : ils déroulent des CRANS et des
// MODÈLES Claude, et leurs seuils (médiane sous 2 500 ms, compression au cran 1) ont été
// mesurés sur eux. Sur un autre prestataire ils factureraient des appels réels pour
// produire un rapport dont aucune ligne ne voudrait rien dire — d'où la décision §2.1.8
// du plan 27 : on s'arrête AVANT le réseau, avec une ligne et un code de sortie non nul.
//
// La garde est une fonction PURE, testée : ce qui décide d'un envoi réseau ne se vérifie
// pas à l'œil (doctrine `BuildInvocation` / `ShouldAutoCorrect`, Annexe D 92-93).
using VoxLocal.Models;

namespace VoxLocal.Services;

/// <summary>
/// §7.18.8 — la garde commune aux deux harnais d'auto-test facturés. Elle interroge le
/// prestataire CHOISI, pas une capacité : il ne s'agit pas de savoir si l'API sait
/// répondre, mais si le protocole de mesure a un sens — et il n'en a un que sur les
/// modèles Claude pour lesquels il a été calibré.
/// </summary>
public static class SelfTestGuard
{
    /// <summary>La ligne unique du rapport quand la garde refuse. Ici et pas dans les
    /// deux harnais : un message dupliqué diverge au premier reformulage.</summary>
    public const string RefusalMessage =
        "Auto-test réservé au prestataire Anthropic (§7.18.8) : "
        + "Paramètres → IA → Prestataire.";

    /// <summary>
    /// Vrai si l'auto-test peut être déroulé, c'est-à-dire seulement sur le prestataire
    /// <c>anthropic</c>. Comparaison ORDINALE, comme la borne de
    /// <see cref="SettingsService"/> : après Sanitize l'identifiant est exactement l'un
    /// des <see cref="AiSettings.AvailableProviders"/>, et tout le reste — absent, vide,
    /// casse inattendue — a déjà reflué sur le défaut.
    /// </summary>
    public static bool IsSupported(Settings settings) =>
        string.Equals(settings.Ai.Provider, AnthropicApiProvider.ProviderId,
                      StringComparison.Ordinal);
}
