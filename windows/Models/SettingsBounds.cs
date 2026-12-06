// Models/SettingsBounds.cs — bornes, formules et défauts déclarés UNE fois (§2-O3, audit du 29/07/2026).
using VoxLocal.Resources;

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

    // §17.1/§17.7 (plan 31) : `onboarding.step` est l'écran atteint parmi les SEPT écrans
    // NOMINAUX — 0 (Bonjour et langue) à 6 (C'est prêt). L'écran d'attente est conditionnel
    // et les trois écrans de panne se déduisent de l'état : ils ne sont pas des points de
    // reprise, donc pas des valeurs de `step`.
    internal const int OnboardingStepMin = 0;
    internal const int OnboardingStepMax = 6;

    /// <summary>
    /// §10.1 point 2 : borne <c>onboarding.step</c>. Un fichier édité à la main, ou écrit
    /// par une version qui aurait eu un écran de plus, ne doit pas donner une étape que le
    /// parcours ne sait pas afficher — jamais une exception.
    ///
    /// <para>Révision du 14/09/2026 (§17.10 point 14) : hors bornes ramène au PREMIER
    /// écran, en dessous de 0 comme au-dessus de 6. Saturer à 6 envoyait droit à « C'est
    /// prêt » — c'est-à-dire faisait sauter tout le parcours en silence, sur la foi d'une
    /// valeur que cette version ne sait justement pas lire. C'est la lecture du §17.3
    /// (« bornée au premier écran ») ; la formulation générale du §10.1 a été alignée.</para>
    /// </summary>
    internal static int ClampOnboardingStep(int value)
        => value >= OnboardingStepMin && value <= OnboardingStepMax ? value : OnboardingStepMin;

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
    /// doivent pas diverger d'un nom (§2-O3). Résolu dans la langue de l'interface : seul
    /// l'identifiant <see cref="CompatPresetCustom"/> est enregistré (§18, Annexe D 206).</summary>
    internal static string CompatPresetCustomLabel => Loc.T("Settings_CompatPreset_Custom");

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

    /// <summary>
    /// §7.18.4.1 (révision audit Astra, 11/09/2026 — constat AST-11) : l'adresse d'un
    /// prestataire compatible est-elle SÛRE ? <c>https</c> toujours ; <c>http</c>
    /// UNIQUEMENT sur une adresse de boucle locale — c'est ce qui garde Ollama (§7.18.4)
    /// utilisable sans clé sans laisser partir en clair la clé API <i>et</i> le texte de
    /// l'utilisateur vers un service distant.
    ///
    /// <para>La décision se prend sur <see cref="Uri.IsLoopback"/>, JAMAIS sur une
    /// comparaison de chaînes : <c>localhost.exemple.tld</c>, <c>127.0.0.1.exemple.tld</c>
    /// et une IP de LAN (<c>192.168.…</c>) ressemblent tous à la boucle locale à un
    /// préfixe ou un suffixe près, et n'en sont pas.</para>
    ///
    /// <para>Une <b>userinfo</b> (<c>https://secret@hôte/…</c>) vaut refus net, quel que
    /// soit l'hôte : un
    /// identifiant glissé dans une URL finit persisté, journalisé et transmis (§13). Les
    /// schémas exotiques (<c>file</c>, <c>ftp</c>, <c>ws</c>, <c>data</c>…), les URL
    /// relatives et les URL vides sont refusés au même titre.</para>
    ///
    /// <para>Fonction PURE, unique juge des TROIS points de contrôle du §7.18.4.1
    /// (chargement, onglet IA, transport juste avant l'envoi) : un refus d'envoi se
    /// prouve sans clé et sans réseau (doctrine <c>BuildInvocation</c>, Annexe D 92/93).</para>
    /// </summary>
    internal static bool IsSafeCompatBaseUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri)) return false;
        // Le SCHÉMA d'abord : `UserInfo` et `IsLoopback` ne veulent rien dire sur une URI
        // opaque (`data:`, `mailto:`), et un schéma exotique est de toute façon refusé.
        bool https = string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal);
        bool http = string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal);
        if (!https && !http) return false;
        // Un identifiant dans l'URL : refus net, quel que soit l'hôte.
        if (!string.IsNullOrEmpty(uri.UserInfo)) return false;
        return https || uri.IsLoopback;
    }

    /// <summary>§7.18.4.1, §7.18.11 : le NOM d'affichage d'un préréglage, ou
    /// « Personnalisé » pour tout identifiant hors table — même repli que
    /// <see cref="CompatPresetBaseUrl"/> et que <c>Sanitize</c>. Existe pour que la marque
    /// du prestataire (§7.18.11) lise le libellé au même endroit que la liste déroulante :
    /// deux tables jumelles auraient divergé d'un nom au premier ajout (§2-O3).</summary>
    internal static string CompatPresetLabel(string? preset)
    {
        foreach (var p in CompatPresets)
            if (string.Equals(p.Id, preset, StringComparison.Ordinal))
                return p.Label;
        return CompatPresetCustomLabel;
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

    /// <summary>
    /// §7.18.4.1, §7.18.6 (révision du 28/08/2026) — les modèles PAR DÉFAUT d'un
    /// préréglage : le principal (retouche, question) et le rapide (correction). Chacun a
    /// été VÉRIFIÉ sur la documentation du fournisseur le 28/08/2026, jamais deviné :
    /// OpenAI (famille GPT-5.6, tarifs au §7.16.2), Groq (modèles de production), Mistral
    /// (alias stable <c>-latest</c>). OpenRouter et Ollama n'y figurent pas — leur catalogue
    /// dépend du compte ou de ce qui est installé, c'est le panneau « Avancé » qui sert.
    /// </summary>
    internal static readonly (string Id, string Model, string FastModel)[] CompatPresetDefaults =
    {
        ("openai",  "gpt-5.6-terra",        "gpt-5.6-luna"),
        ("mistral", "mistral-small-latest", "mistral-small-latest"),
        ("groq",    "openai/gpt-oss-120b",  "openai/gpt-oss-20b"),
    };

    /// <summary>Les défauts d'un préréglage, ou deux chaînes vides s'il n'en a pas. Trois
    /// appelants (Sanitize, l'onglet IA au changement de préréglage, les tests).</summary>
    internal static (string Model, string FastModel) CompatPresetDefaultModels(string? preset)
    {
        foreach (var d in CompatPresetDefaults)
            if (string.Equals(d.Id, preset, StringComparison.Ordinal))
                return (d.Model, d.FastModel);
        return ("", "");
    }

    /// <summary>
    /// §7.13.9, §7.18.6 (plan 28, décision §2.4-15) — le préréglage accepte-t-il une IMAGE
    /// dans le corps de la requête, SANS que l'utilisateur ait à l'attester ? Vrai sur le
    /// seul OpenAI, VÉRIFIÉ sur la documentation du fournisseur le 31/08/2026 : images en
    /// Chat Completions par <c>image_url</c>, URL ou data-URL base64.
    ///
    /// <para>Faux partout ailleurs — Mistral, Groq, OpenRouter, Ollama, « Personnalisé » :
    /// aucune documentation vérifiable au moment où ce code est écrit, et un « oui » deviné
    /// serait une panne silencieuse (§7.18.6). C'est alors
    /// <see cref="CompatProviderSettings.ImagesAttested"/> qui porte la capacité, et elle
    /// seule.</para>
    /// </summary>
    internal static bool CompatPresetSupportsImages(string? preset)
        => string.Equals(preset, "openai", StringComparison.Ordinal);

    /// <summary>
    /// §7.20.1, §7.18.6 (lot 30) — le préréglage sait-il LIRE une réponse à voix haute ?
    /// Vrai sur le seul OpenAI, VÉRIFIÉ sur la documentation du fournisseur le
    /// 02/09/2026 : <c>POST /v1/audio/speech</c>, modèle <c>gpt-4o-mini-tts</c>.
    ///
    /// <para>Faux partout ailleurs — Mistral, Groq, OpenRouter, Ollama, « Personnalisé » —
    /// et, contrairement aux images (<see cref="CompatPresetSupportsImages"/>), <b>sans
    /// attestation possible</b> : une image dépend du modèle choisi dans un catalogue que
    /// l'utilisateur seul connaît, là où un endpoint de synthèse existe ou n'existe pas.
    /// Rien à attester, donc rien à demander.</para>
    ///
    /// <para>Jumelle littérale de <see cref="CompatPresetSupportsImages"/> aujourd'hui, et
    /// SÉPARÉE délibérément : deux capacités distinctes que le prochain préréglage vérifié
    /// dissociera (un fournisseur peut accepter des images sans publier de voix). Les
    /// fusionner ferait entrer un préréglage muet par la porte des images.</para>
    /// </summary>
    internal static bool CompatPresetSupportsSpeech(string? preset)
        => string.Equals(preset, "openai", StringComparison.Ordinal);

    /// <summary>§7.18.4.4 — le préréglage OpenAI parle à des modèles à RAISONNEMENT, qui
    /// refusent <c>max_tokens</c> et exigent <c>max_completion_tokens</c> ; les autres
    /// implémentations compatibles comprennent <c>max_tokens</c>, le nom historique.</summary>
    internal static bool CompatPresetUsesCompletionTokens(string? preset)
        => string.Equals(preset, "openai", StringComparison.Ordinal);

    /// <summary>Une suite d'au moins autant de caractères SANS AUCUN séparateur n'est pas un
    /// identifiant de modèle (ils portent tous un <c>-</c>, un <c>/</c>, un <c>.</c> ou un
    /// <c>_</c>) : c'est la forme d'une clé sans préfixe connu — Mistral en émet de 32
    /// caractères alphanumériques nus. Un identifiant long mais structuré
    /// (<c>éditeur/modèle-date:variante</c>, OpenRouter) reste un modèle.</summary>
    private const int SecretBareLengthThreshold = 32;

    private static readonly char[] ModelSeparators = { '-', '/', '.', '_', ':' };

    /// <summary>Préfixes de clés connus : OpenAI et OpenRouter (<c>sk-</c>, qui couvre
    /// aussi <c>sk-ant-</c> et <c>sk-or-</c>), Groq (<c>gsk_</c>), Google (<c>AIza</c>).</summary>
    private static readonly string[] SecretPrefixes = { "sk-", "gsk_", "AIza" };

    /// <summary>
    /// §7.18.6, §10.4 (Annexe D 164) — une saisie qui a la FORME d'une clé n'est pas un
    /// modèle. Vécu à la recette du 28/08/2026 : la clé OpenAI collée dans le champ
    /// « Modèle » a fini en clair dans <c>settings.json</c> et au journal. Fonction PURE ;
    /// trois appelants : <c>Sanitize</c> (vide le champ), l'onglet IA (refuse la saisie) et
    /// <see cref="MaskModelForLog"/> (masque au journal). Une chaîne vide n'est pas une
    /// clé : c'est « pas de modèle », que la disponibilité traite ailleurs.
    /// </summary>
    internal static bool LooksLikeSecret(string? value)
    {
        var v = (value ?? "").Trim();
        if (v.Length == 0) return false;
        foreach (var prefix in SecretPrefixes)
            if (v.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return true;
        return v.Length >= SecretBareLengthThreshold && v.IndexOfAny(ModelSeparators) < 0;
    }

    /// <summary>Ce que le journal écrit à la place d'un modèle à forme de clé (§7.18.5).</summary>
    internal const string MaskedModelLabel = "(modèle masqué)";

    /// <summary>§7.18.5, §13 — le modèle tel qu'il peut être JOURNALISÉ : lui-même, ou le
    /// masque s'il a la forme d'une clé. Sur le prestataire compatible ce champ est une
    /// saisie libre, et tout champ libre qui atteint le journal est une fuite en attente.</summary>
    internal static string MaskModelForLog(string? model)
        => LooksLikeSecret(model) ? MaskedModelLabel : (model ?? "").Trim();
}
