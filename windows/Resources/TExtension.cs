// TExtension.cs — l'extension de balisage `{loc:T Cle}` du §18.3.
//
// Le nom de la CLASSE fait le nom de la balise : XAML retire le suffixe
// « Extension », donc `TExtension` s'écrit `{loc:T …}`. Le préfixe se déclare
// dans chaque fenêtre :
//     xmlns:loc="clr-namespace:VoxLocal.Resources"
//     <TextBlock Text="{loc:T Commun_Continuer}" />
//
// Résolution À LA CONSTRUCTION, et rien d'autre (§18.3) : `ProvideValue` rend
// une chaîne, pas une liaison. Il n'y a donc PAS de rechargement à chaud, et
// c'est délibéré — un changement de langue depuis les Paramètres annonce un
// redémarrage en clair.

using System.Windows.Markup;

namespace VoxLocal.Resources;

/// <summary>
/// `{loc:T Cle}` — rend la chaîne visible d'une clé dans la culture en vigueur
/// (§18.3). Une clé inexistante rend la clé elle-même : voyante en recette,
/// inoffensive en production (contrat de <see cref="Loc.T(string)"/>).
/// </summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TExtension : MarkupExtension
{
    /// <summary>Constructeur sans argument — forme `{loc:T Cle=Commun_Continuer}`.</summary>
    public TExtension() { }

    /// <summary>Constructeur positionnel — forme courante `{loc:T Commun_Continuer}`.</summary>
    public TExtension(string key) => Key = key;

    /// <summary>La clé du catalogue (§18.1). Jamais un texte français : ce serait
    /// précisément le littéral en dur que la garde n° 2 du §18.5 traque.</summary>
    public string Key { get; set; } = "";

    /// <inheritdoc />
    public override object ProvideValue(IServiceProvider serviceProvider) => Loc.T(Key);
}
