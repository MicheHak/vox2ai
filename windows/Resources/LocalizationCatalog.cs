// LocalizationCatalog.cs — les FONCTIONS PURES de la localisation (§18).
//
// Tout ce qui décide d'une langue est ici, et tout ce qui est ici est pur :
// aucune lecture de fichier, aucun accès à la culture ambiante, aucun état.
// La culture du système entre par un PARAMÈTRE — c'est ce qui rend « défaut :
// la culture de Windows si c'est fr, sinon en » (§18.4) vérifiable par un test
// sur une machine quelconque, et ce qui empêche un test de dépendre de la
// culture qu'un autre test aurait posée.
//
// Le reste — le ResourceManager, l'application au démarrage — vit dans Loc.cs.

using System.Globalization;

namespace VoxLocal.Resources;

/// <summary>
/// Catalogue de localisation (§18) : langues admises, langue par défaut,
/// bornage du réglage <c>appearance.language</c> (§10.1 point 3) et contrôle de
/// parité entre deux cultures (§18.5 garde n° 1). Fonctions PURES.
/// </summary>
internal static class LocalizationCatalog
{
    /// <summary>Le français est la culture NEUTRE (§18.1) : une clé non traduite y
    /// retombe, ce qui donne un écran en français plutôt qu'un écran amputé.</summary>
    public const string Neutral = "fr";

    /// <summary>L'anglais — <c>Resources/Strings.en.resx</c>, assembly satellite.</summary>
    public const string English = "en";

    /// <summary>
    /// Les langues admises par <c>appearance.language</c>. §18.1 : « en ajouter une,
    /// ce sera un fichier <c>Strings.&lt;lang&gt;.resx</c> et rien d'autre » — une
    /// entrée ici, un fichier là, et le test de parité la prend en compte sans être
    /// réécrit.
    /// </summary>
    public static IReadOnlyList<string> AllowedLanguages { get; } = new[] { Neutral, English };

    /// <summary>
    /// Les langues TRADUITES, c'est-à-dire tout sauf la neutre : ce sont celles dont
    /// la parité avec le catalogue neutre est vérifiée (§18.5).
    /// </summary>
    public static IReadOnlyList<string> TranslatedLanguages { get; } = new[] { English };

    /// <summary>
    /// La langue par défaut d'une installation neuve (§18.4) : la culture de Windows
    /// si c'est du français, sinon l'anglais. <paramref name="systemCulture"/> est
    /// passée explicitement pour que la règle se teste sans dépendre de la machine.
    /// Un nul rend l'anglais — c'est le cas « on ne sait pas », et il n'y a pas de
    /// raison de supposer un francophone.
    /// </summary>
    public static string DefaultLanguage(CultureInfo? systemCulture)
        => systemCulture is not null
           && string.Equals(systemCulture.TwoLetterISOLanguageName, Neutral, StringComparison.OrdinalIgnoreCase)
            ? Neutral
            : English;

    /// <summary>
    /// Borne <c>appearance.language</c> (§10.1 point 3) : une valeur inconnue, vide ou
    /// nulle est ramenée au DÉFAUT du poste, jamais à une remise à zéro globale du
    /// nœud. Idempotente : <c>Borner(Borner(x)) == Borner(x)</c>.
    /// </summary>
    public static string ClampLanguage(string? value, CultureInfo? systemCulture)
    {
        if (value is not null)
        {
            var net = value.Trim();
            foreach (var allowed in AllowedLanguages)
                if (string.Equals(net, allowed, StringComparison.OrdinalIgnoreCase))
                    return allowed;
        }

        return DefaultLanguage(systemCulture);
    }

    /// <summary>
    /// La culture d'interface à appliquer pour une langue donnée (§18.3). Une langue
    /// INCONNUE retombe sur la neutre — pas d'exception, pas d'écran vide. La culture
    /// « fr » n'a volontairement pas de satellite : elle résout donc sur les ressources
    /// neutres de l'assembly principal, ce qui est exactement le contrat du §18.1.
    /// </summary>
    public static CultureInfo ResolveCulture(string? language)
    {
        if (language is not null)
        {
            var net = language.Trim();
            foreach (var allowed in AllowedLanguages)
                if (string.Equals(net, allowed, StringComparison.OrdinalIgnoreCase))
                    return CultureInfo.GetCultureInfo(allowed);
        }

        return CultureInfo.GetCultureInfo(Neutral);
    }

    /// <summary>
    /// La culture des FORMATS affichés — dates, heures, nombres (§18.3, révision du
    /// 06/12/2026). Le format régional de Windows est gardé quand il parle la langue de
    /// l'interface : un Québécois garde ses dates, un Britannique les siennes. Sinon il
    /// cède à la culture de l'interface, parce qu'un nom de mois est un MOT de
    /// l'interface : « 28 août » sur un écran anglais, c'était la langue qui fuyait.
    /// </summary>
    public static CultureInfo FormatCulture(CultureInfo regional, CultureInfo interfaceCulture)
        => string.Equals(regional.TwoLetterISOLanguageName,
                         interfaceCulture.TwoLetterISOLanguageName, StringComparison.OrdinalIgnoreCase)
            ? regional
            : interfaceCulture;

    /// <summary>
    /// Garde n° 1 du §18.5 — la PARITÉ du catalogue. Rend la liste des anomalies,
    /// vide quand tout va bien : clé du neutre absente de la traduction, clé orpheline
    /// (présente dans la traduction seulement), valeur vide d'un côté ou de l'autre.
    /// Le tri rend le verdict stable d'une exécution à l'autre — un message de test
    /// qui change d'ordre est un message qu'on cesse de lire.
    /// </summary>
    /// <param name="langue">le nom de la culture traduite, pour l'énoncé des anomalies</param>
    /// <param name="neutre">le catalogue neutre (français)</param>
    /// <param name="traduit">le catalogue de <paramref name="langue"/></param>
    public static IReadOnlyList<string> CheckParity(
        string language,
        IReadOnlyDictionary<string, string?> neutral,
        IReadOnlyDictionary<string, string?> translated)
    {
        ArgumentNullException.ThrowIfNull(neutral);
        ArgumentNullException.ThrowIfNull(translated);

        var anomalies = new List<string>();

        foreach (var (key, value) in neutral)
        {
            if (string.IsNullOrWhiteSpace(value))
                anomalies.Add($"neutre : valeur vide pour « {key} »");

            if (!translated.ContainsKey(key))
                anomalies.Add($"{language} : clé manquante « {key} »");
        }

        foreach (var (key, value) in translated)
        {
            if (!neutral.ContainsKey(key))
            {
                // Orpheline : la signaler suffit, inutile d'ajouter « valeur vide »
                // par-dessus — une clé qui ne devrait pas être là n'a pas de valeur
                // attendue.
                anomalies.Add($"{language} : clé orpheline « {key} »");
                continue;
            }

            if (string.IsNullOrWhiteSpace(value))
                anomalies.Add($"{language} : valeur vide pour « {key} »");
        }

        anomalies.Sort(StringComparer.Ordinal);
        return anomalies;
    }
}
