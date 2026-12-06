// Loc.cs — l'accès aux chaînes visibles (§18.3).
//
// Deux points d'entrée, et deux seulement :
//   • `Loc.T("Cle")` côté C# ;
//   • `{loc:T Cle}` côté XAML (TExtension.cs).
//
// Pas de rechargement à chaud (§18.3) : la culture est posée UNE fois au
// démarrage, avant la première fenêtre, et un changement depuis les Paramètres
// annonce un redémarrage. Le seul moment où la langue change réellement est
// l'écran ① du parcours, avant qu'aucune autre fenêtre n'existe — payer une
// infrastructure de notification sur toutes les liaisons pour un cas qui
// n'arrive jamais serait du coût sans usage.
//
// Robustesse, contractuelle (§18.3) : `T` d'une clé inexistante ne jette
// JAMAIS — elle rend la clé telle quelle, voyante à l'œil en recette et
// inoffensive en production. Un écran amputé d'un libellé reste utilisable ;
// un écran qui lève une exception au premier rendu, non.

using System.Globalization;
using System.Resources;

namespace VoxLocal.Resources;

/// <summary>
/// Accès statique aux chaînes visibles de l'interface (§18). Les journaux, les
/// commentaires, les messages de commit, les noms de tests et les rapports
/// d'auto-test NE passent pas par ici : ils restent en français (§18.2).
/// </summary>
public static class Loc
{
    // Nom de base du catalogue : `Resources/Strings.resx` sous le RootNamespace
    // `VoxLocal`. Le satellite `en` porte le même nom dans son propre assembly.
    private const string BaseName = "VoxLocal.Resources.Strings";

    private static readonly ResourceManager Catalogue =
        new(BaseName, typeof(Loc).Assembly);

    private static CultureInfo _culture = LocalizationCatalog.ResolveCulture(LocalizationCatalog.Neutral);

    // Le format régional de Windows, relevé AVANT tout `Apply` : l'écran ① du parcours
    // rappelle `Apply`, et la culture courante serait alors déjà la nôtre (§18.3).
    private static readonly CultureInfo Regional = CultureInfo.CurrentCulture;

    /// <summary>La culture d'interface en vigueur. Posée par <see cref="Apply"/>.</summary>
    public static CultureInfo Culture => _culture;

    /// <summary>
    /// Applique la langue de <c>appearance.language</c> (§18.4) — à appeler AU
    /// DÉMARRAGE, avant la construction de la première fenêtre (§18.3). Une langue
    /// inconnue retombe sur la neutre sans rien casser. Rend la culture retenue,
    /// pour le journal.
    /// </summary>
    public static CultureInfo Apply(string? language)
    {
        _culture = LocalizationCatalog.ResolveCulture(language);

        // Les deux sont nécessaires : `DefaultThreadCurrentUICulture` pour les
        // threads à venir (audio, décodage, dispatcher), `CurrentUICulture` pour
        // le thread d'interface, déjà démarré quand on arrive ici.
        CultureInfo.DefaultThreadCurrentUICulture = _culture;
        CultureInfo.CurrentUICulture = _culture;

        // Les formats affichés suivent la même règle de propagation (§18.3, révision du
        // 06/12/2026) : le régional s'il parle la langue de l'interface, elle sinon.
        var formats = LocalizationCatalog.FormatCulture(Regional, _culture);
        CultureInfo.DefaultThreadCurrentCulture = formats;
        CultureInfo.CurrentCulture = formats;
        return _culture;
    }

    /// <summary>La chaîne visible de <paramref name="key"/> dans la culture en vigueur.</summary>
    public static string T(string key) => TIn(key, _culture);

    /// <summary>
    /// La chaîne visible de <paramref name="key"/>, composée avec <paramref name="arguments"/>
    /// — pour les libellés qui portent une valeur (« Périphérique sélectionné : {0} »).
    ///
    /// <para>Point du contrat (§18.3) : le texte à trous vit ENTIER dans le catalogue, avec
    /// ses trous numérotés, pour qu'une traduction puisse en changer l'ordre des mots. Une
    /// interpolation C# découperait la phrase en morceaux intraduisibles.</para>
    ///
    /// <para>La composition est faite dans la culture COURANTE, que <see cref="Apply"/>
    /// aligne sur la langue de l'interface : les nombres et les dates s'écrivent comme
    /// l'utilisateur les lit, et un nom de mois dans la langue de l'écran (§18.3).</para>
    /// </summary>
    public static string F(string key, params object?[] arguments)
        => string.Format(CultureInfo.CurrentCulture, T(key), arguments);

    /// <summary>
    /// La chaîne visible de <paramref name="key"/> dans une culture DONNÉE — réservée
    /// aux tests et aux rares rendus hors culture courante : elle évite de muter la
    /// culture du processus pour lire un libellé.
    ///
    /// <para>Nom distinct plutôt que surcharge de <see cref="T(string)"/> : un couple
    /// d'overloads « avec / sans CultureInfo » déclenche CA1304 sur CHAQUE appel de la
    /// forme courte, or dépendre de la culture en vigueur est exactement le contrat de
    /// <c>T</c>. Renommer retire le faux signal sans désarmer l'analyseur.</para>
    /// </summary>
    public static string TIn(string key, CultureInfo culture)
    {
        if (string.IsNullOrEmpty(key)) return "";

        try
        {
            // GetString rend NUL (il ne jette pas) quand la clé est absente ; il ne
            // jette que si le catalogue lui-même est introuvable — cas traité juste
            // en dessous.
            return Catalogue.GetString(key, culture) ?? key;
        }
        catch (MissingManifestResourceException)
        {
            return key;
        }
        catch (MissingSatelliteAssemblyException)
        {
            return key;
        }
    }

    /// <summary>
    /// Les couples clé/valeur DÉFINIS par une culture, sans repli sur la neutre —
    /// c'est la matière du test de parité du §18.5. <c>tryParents: false</c> est le
    /// point : avec un repli, l'anglais paraîtrait complet en héritant du français,
    /// et la garde ne garderait plus rien. Rend un dictionnaire vide si la culture
    /// n'a aucun catalogue propre.
    /// </summary>
    internal static IReadOnlyDictionary<string, string?> Snapshot(CultureInfo culture)
    {
        var read = new Dictionary<string, string?>(StringComparer.Ordinal);

        ResourceSet? set;
        try
        {
            set = Catalogue.GetResourceSet(culture, createIfNotExists: true, tryParents: false);
        }
        catch (MissingManifestResourceException)
        {
            return read;
        }

        if (set is null) return read;

        foreach (System.Collections.DictionaryEntry entry in set)
        {
            if (entry.Key is string key)
                read[key] = entry.Value as string;
        }

        return read;
    }
}
