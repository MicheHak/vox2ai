// Services/AiProvider.cs — le contrat d'un prestataire d'IA (§7.18.1, plan 27).
//
// Tout ce que le reste de l'application voit d'un prestataire tient ici, et rien
// d'autre : les trois usages (retouche §7.12/§7.13, question §7.13, correction
// §7.15), le bouton « Tester la clé » des Paramètres (§9.8), la disponibilité et
// les capacités. L'invariant de la section : AUCUN consommateur n'apprend jamais
// quel prestataire a répondu — le type de retour reste AiRewriteResult et ses neuf
// statuts, inchangés.
using System.Threading;
using System.Threading.Tasks;

namespace VoxLocal.Services;

/// <summary>
/// §7.18.1 — ce qu'un prestataire sait faire. Le code appelant demande une CAPACITÉ,
/// jamais « est-ce Anthropic ? » : un test par identifiant se périme au prestataire
/// suivant, une capacité se déclare une fois.
/// </summary>
/// <param name="SupportsPowerScale">L'échelle de puissance et la molette (§7.16)
/// s'appliquent. Faux sur le prestataire compatible, où le modèle est un champ SAISI
/// et où il n'existe aucun réglage d'effort à déplacer (§2.1.5 du plan).</param>
/// <param name="GuaranteedStructuredOutput">L'API garantit la forme de la sortie
/// (schéma JSON imposé). Faux ⇒ la consigne JSON passe par le prompt système et la
/// lecture doit être tolérante (§7.18.4) ; les gardes existantes
/// (<see cref="AiRewriteService.TryReadOutput"/>,
/// <see cref="AiRewriteService.IsPlausibleCorrection"/>) restent le dernier filet.</param>
/// <param name="KeyOptional">Une clé n'est pas obligatoire (§2.1.1 : Ollama local n'en
/// a pas). Vrai ⇒ l'en-tête d'autorisation ne part que si une clé existe.</param>
/// <param name="SupportsImages">§7.13.9 (plan 28, décision §2.4-14) — le prestataire
/// accepte une IMAGE jointe à la question. Vrai sur le prestataire de référence ; sur le
/// compatible, vrai au seul préréglage vérifié (§7.18.6), sinon porté par l'attestation de
/// l'utilisateur. Faux ⇒ aucun pixel ne quitte la machine : la question part en texte seul.
/// Sans valeur par défaut, et c'est délibéré : un prestataire ajouté demain DOIT trancher
/// — un défaut silencieux enverrait des pixels que personne n'a autorisés.</param>
/// <param name="SupportsSpeech">§7.20.1 (lot 30) — le prestataire sait LIRE une réponse
/// à voix haute. Faux sur le prestataire de référence : Anthropic ne publie aucune API de
/// synthèse vocale, ce qui est un fait vérifiable et non une prudence. Sur le compatible,
/// vrai au seul préréglage VÉRIFIÉ (§7.18.6), sans attestation possible — un endpoint
/// existe ou n'existe pas. Sans valeur par défaut, comme <c>SupportsImages</c> et pour la
/// même raison : un prestataire ajouté demain DOIT trancher.</param>
public sealed record AiProviderCapabilities(
    bool SupportsPowerScale,
    bool GuaranteedStructuredOutput,
    bool KeyOptional,
    bool SupportsImages,
    bool SupportsSpeech);

/// <summary>
/// §7.18.1 — un prestataire d'IA. Il ne porte que trois choses : le transport, le
/// mapping des erreurs (§7.18.5) et l'extraction du texte de la réponse. Les prompts,
/// les schémas et les fonctions pures restent sur la façade
/// <see cref="AiRewriteService"/>, partagés par tous (§7.18.2).
/// </summary>
public interface IAiProvider
{
    /// <summary>Identifiant stable, celui qu'écrit <c>ai.provider</c> dans
    /// <c>settings.json</c> et celui du fichier de clé (§7.18.7).</summary>
    string Id { get; }

    /// <summary>Nom montré à l'utilisateur — c'est lui qui apparaît dans les
    /// consentements (§7.18.8), jamais l'identifiant.</summary>
    string DisplayName { get; }

    /// <summary>Utilisable MAINTENANT : activé et configuré. Sans cela le bouton IA
    /// des bulles n'apparaît pas (§7.12.1).</summary>
    bool IsAvailable { get; }

    /// <summary>Ce qu'il sait faire — cf. <see cref="AiProviderCapabilities"/>.</summary>
    AiProviderCapabilities Capabilities { get; }

    /// <summary>
    /// §7.18.2 — la clé ou la base URL vient de changer : le transport mis en cache ne
    /// resservira jamais. Un prestataire qui tient un client HTTP le libère ici ; celui
    /// qui n'en tient pas n'a rien à faire, d'où l'implémentation VIDE par défaut. C'est
    /// bien le TRANSPORT qui est concerné, donc le prestataire — la façade se contente de
    /// lui relayer l'appel de ses porteurs (Paramètres, molette de puissance).
    /// </summary>
    void InvalidateClient() { }

    /// <summary>Retouche d'un texte selon une instruction (§7.12, §7.13).</summary>
    Task<AiRewriteResult> RewriteAsync(string text, string instruction, CancellationToken ct);

    /// <summary>
    /// Question sans texte d'entrée (§7.13.7). <paramref name="imageJpeg"/> porte la pièce
    /// jointe du §7.13.9 — déjà bornée, redimensionnée et encodée en JPEG par l'appelant —
    /// ou <c>null</c> quand la question part seule. C'est l'APPELANT qui a vérifié la
    /// capacité <see cref="AiProviderCapabilities.SupportsImages"/>, le réglage et le
    /// consentement : recevoir des octets ici vaut autorisation de les envoyer.
    /// </summary>
    Task<AiRewriteResult> AskAsync(string question, byte[]? imageJpeg, CancellationToken ct);

    /// <summary>Relecture mécanique d'une dictée (§7.15).</summary>
    Task<AiRewriteResult> CorrectAsync(string text, CancellationToken ct);

    /// <summary>« Tester la clé » des Paramètres (§9.8) : la clé et le modèle sont
    /// ceux de la SAISIE en cours, jamais ceux enregistrés.</summary>
    Task<AiRewriteResult> TestKeyAsync(string apiKey, string model, CancellationToken ct);
}
