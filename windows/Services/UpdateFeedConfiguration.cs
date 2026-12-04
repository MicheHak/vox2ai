// Services/UpdateFeedConfiguration.cs — adresse et canal du flux de mises à jour
// (§12.5, révision « audit Astra » du 11/09/2026, constat AST-13).
//
// Jusqu'ici l'adresse était une CONSTANTE d'App.xaml.cs : impossible à changer sans
// recompiler, impossible à éprouver sans réseau. Elle devient une configuration fixée
// au build (métadonnées d'assembly posées par VoxLocal.csproj, surchargeables par
// `-p:UpdateFeedUrl=… -p:UpdateChannel=…`) et INJECTABLE dans UpdateService.
//
// Tout ce fichier est une suite de fonctions PURES (doctrine BuildInvocation, Annexe D
// 92-93) : ce qui décide de l'adresse d'un appel réseau se teste, il ne s'observe pas en
// production. Deux règles non négociables du §12.5 révisé :
//   - point 2 : AUCUN secret dans l'adresse — ni identifiant d'URL, ni jeton en
//     paramètre. Un flux de mise à jour doit être lisible par une machine sans identité ;
//   - §13 : un refus est un libellé COURT qui ne répète JAMAIS l'adresse refusée — elle
//     porte peut-être justement le secret qu'on vient de refuser.
using System.Reflection;

namespace VoxLocal.Services;

/// <summary>Flux retenu pour ce build : adresse déjà substituée, canal normalisé.</summary>
public sealed record UpdateFeedConfiguration(string FeedUrl, string Channel);

/// <summary>
/// Résultat de la résolution : une configuration utilisable, ou un refus.
/// <paramref name="Refusal"/> est un libellé court et sans donnée — jamais l'adresse.
/// </summary>
public sealed record UpdateFeedResolution(UpdateFeedConfiguration? Configuration, string? Refusal)
{
    /// <summary>Vrai si l'application peut interroger ce flux.</summary>
    public bool IsUsable => Configuration is not null;
}

/// <summary>Résolution de l'adresse du flux — fonctions pures (§12.5, AST-13).</summary>
public static class UpdateFeedResolver
{
    /// <summary>Canal par défaut quand le build n'en désigne aucun.</summary>
    public const string DefaultChannel = "stable";

    /// <summary>Jeton remplacé par le canal dans l'adresse configurée.</summary>
    public const string ChannelPlaceholder = "{channel}";

    /// <summary>Clés de métadonnées d'assembly renseignées par VoxLocal.csproj.</summary>
    public const string UrlMetadataKey = "VoxLocal.UpdateFeedUrl";

    /// <summary>Clé du canal (cf. <see cref="UrlMetadataKey"/>).</summary>
    public const string ChannelMetadataKey = "VoxLocal.UpdateChannel";

    private const int MaxChannelLength = 32;

    // Noms de paramètres qui trahissent un secret embarqué dans l'adresse. La liste est
    // volontairement courte : elle attrape le geste de commodité (« je colle mon PAT dans
    // l'URL »), pas toutes les formes de signature imaginables.
    private static readonly string[] SecretParameters =
    {
        "token", "access_token", "pat", "key", "apikey", "api_key", "password", "secret",
    };

    /// <summary>
    /// Normalise un nom de canal : minuscules invariantes, caractères sûrs seulement,
    /// 32 caractères au plus. Vide ou illisible ⇒ <see cref="DefaultChannel"/>.
    /// </summary>
    public static string NormalizeChannel(string? channel)
    {
        if (string.IsNullOrWhiteSpace(channel)) return DefaultChannel;

        var lower = channel.Trim().ToLowerInvariant();
        var chosen = new System.Text.StringBuilder(Math.Min(lower.Length, MaxChannelLength));
        foreach (var c in lower)
        {
            if (chosen.Length >= MaxChannelLength) break;
            if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '.' || c == '-' || c == '_')
                chosen.Append(c);
        }

        return chosen.Length == 0 ? DefaultChannel : chosen.ToString();
    }

    /// <summary>
    /// Résout l'adresse d'un flux : substitution du canal, puis contrôles de forme.
    /// Admis : HTTPS ; HTTP sur la boucle locale seulement ; un dossier local (flux de
    /// recette, `docs/PLAN-AUTOUPDATE.md`). Refusés : adresse absente ou relative, schéma
    /// exotique, HTTP distant, identifiant d'URL, paramètre à forme de secret.
    /// </summary>
    public static UpdateFeedResolution Resolve(string? feedUrl, string? channel)
    {
        var normalizedChannel = NormalizeChannel(channel);
        var raw = feedUrl?.Trim();
        if (string.IsNullOrEmpty(raw))
            return new UpdateFeedResolution(null, "aucune adresse de flux n'est configurée pour ce build");

        var substituted = raw.Replace(ChannelPlaceholder, normalizedChannel, StringComparison.OrdinalIgnoreCase);

        if (!Uri.TryCreate(substituted, UriKind.Absolute, out var uri))
            return new UpdateFeedResolution(null, "l'adresse du flux n'est pas absolue");

        if (!string.IsNullOrEmpty(uri.UserInfo))
            return new UpdateFeedResolution(null, "l'adresse du flux porte un identifiant — aucun secret n'est embarqué (§12.5)");

        if (CarriesSecret(uri))
            return new UpdateFeedResolution(null, "l'adresse du flux porte un paramètre à forme de secret — aucun secret n'est embarqué (§12.5)");

        if (uri.IsFile)
            return new UpdateFeedResolution(new UpdateFeedConfiguration(substituted, normalizedChannel), null);

        if (string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal))
            return new UpdateFeedResolution(new UpdateFeedConfiguration(substituted, normalizedChannel), null);

        if (string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal))
        {
            // Même règle qu'au §7.18.4.1 : la boucle locale se reconnaît à `IsLoopback`,
            // jamais à un nom qui RESSEMBLE à localhost (`localhost.exemple`).
            return uri.IsLoopback
                ? new UpdateFeedResolution(new UpdateFeedConfiguration(substituted, normalizedChannel), null)
                : new UpdateFeedResolution(null, "le flux doit être en HTTPS (HTTP réservé à la boucle locale)");
        }

        return new UpdateFeedResolution(null, "schéma d'adresse non pris en charge pour un flux de mises à jour");
    }

    /// <summary>
    /// Choisit le flux d'après les métadonnées du build ; à défaut, le repli fourni par
    /// l'appelant (un build qui n'a pas posé ses métadonnées reste fonctionnel).
    /// </summary>
    public static UpdateFeedResolution FromMetadata(
        IEnumerable<KeyValuePair<string, string?>> metadata, string? fallbackUrl)
    {
        ArgumentNullException.ThrowIfNull(metadata);

        string? url = null;
        string? channel = null;
        foreach (var entry in metadata)
        {
            if (string.Equals(entry.Key, UrlMetadataKey, StringComparison.Ordinal)) url = entry.Value;
            else if (string.Equals(entry.Key, ChannelMetadataKey, StringComparison.Ordinal)) channel = entry.Value;
        }

        if (string.IsNullOrWhiteSpace(url)) url = fallbackUrl;
        return Resolve(url, channel);
    }

    /// <summary>Lit les métadonnées de l'assembly courant (cf. <see cref="FromMetadata"/>).</summary>
    public static UpdateFeedResolution FromAssembly(Assembly assembly, string? fallbackUrl)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        return FromMetadata(
            assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                    .Select(a => new KeyValuePair<string, string?>(a.Key, a.Value)),
            fallbackUrl);
    }

    private static bool CarriesSecret(Uri uri)
    {
        var query = uri.IsAbsoluteUri && !uri.IsFile ? uri.Query : string.Empty;
        if (query.Length <= 1) return false;

        foreach (var pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = pair.IndexOf('=', StringComparison.Ordinal);
            var name = (separator < 0 ? pair : pair[..separator]).Trim();
            foreach (var forbidden in SecretParameters)
            {
                if (string.Equals(name, forbidden, StringComparison.OrdinalIgnoreCase)) return true;
            }
        }

        return false;
    }
}
