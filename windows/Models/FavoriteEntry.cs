// Models/FavoriteEntry.cs — un message épinglé (§7.17.2).
//
// Volontairement DISTINCT de HistoryEntry (§10.2), et pas seulement par ses champs :
// l'historique est un tampon TOURNANT que « Effacer l'historique » vide, alors qu'un
// favori est choisi à la main et doit survivre aux deux. Deux durées de vie, deux
// fichiers.
using System.Globalization;
using System.Text.Json.Serialization;

namespace VoxLocal.Models;

public sealed class FavoriteEntry
{
    /// <summary>Identité stable, indépendante du texte : la palette retire et compte les
    /// usages par identifiant, et deux favoris peuvent parfaitement porter le même
    /// libellé.</summary>
    public string Id { get; set; } = "";

    /// <summary>Le texte inséré tel quel — jamais tronqué, jamais retouché (§7.17.2).</summary>
    public string Text { get; set; } = "";

    /// <summary>Titre affiché sur la carte. Dérivé du texte à l'épinglage
    /// (<see cref="Services.FavoritesService.MakeLabel"/>) ; champ à part pour qu'un
    /// renommage reste possible sans toucher au texte.</summary>
    public string Label { get; set; } = "";

    /// <summary>§7.17.3 — l'EMPLACEMENT sur le plateau, index dans la grille. C'est ce qui
    /// fait la différence entre une liste et un plateau : la carte reste là où on l'a
    /// posée, d'une session à l'autre. −1 = pas encore rangée (le plateau lui donnera la
    /// première case libre).</summary>
    public int Slot { get; set; } = -1;

    public DateTime CreatedAt { get; set; }

    /// <summary>Null tant que le favori n'a jamais servi — un favori jamais employé et un
    /// favori employé il y a un an ne se classent pas pareil (§7.17.3).</summary>
    public DateTime? LastUsedAt { get; set; }

    public int UseCount { get; set; }

    /// <summary>Titre de la carte, jamais vide. <see cref="JsonIgnoreAttribute"/> :
    /// c'est une vue du modèle, pas une donnée — sans lui, System.Text.Json l'écrirait
    /// dans favorites.json à chaque sauvegarde sans jamais le relire.</summary>
    [JsonIgnore]
    public string Title => string.IsNullOrWhiteSpace(Label) ? Text.Trim() : Label;

    /// <summary>
    /// §7.17.3 — le titre de la CARTE, et il est parfois vide. Le titre est la première
    /// ligne du texte ; sur un favori d'une seule ligne, l'afficher au-dessus du texte
    /// répétait mot pour mot les soixante premiers caractères (vu au rendu). Dans ce cas
    /// la carte n'a pas de titre : le texte occupe toute la place, et la rangée du haut ne
    /// garde que la pastille de teinte et le compteur.
    /// </summary>
    [JsonIgnore]
    public string CardTitle => Remainder.Length > 0 ? Title : "";

    /// <summary>Le corps de la carte : ce qui SUIT la première ligne quand celle-ci sert
    /// de titre, le texte entier sinon.</summary>
    [JsonIgnore]
    public string CardBody => Remainder.Length > 0 ? Remainder : Text.Trim();

    /// <summary>Ce qui suit la première ligne, sans les blancs de bord.</summary>
    private string Remainder
    {
        get
        {
            var text = Text ?? "";
            int cut = text.IndexOf('\n', StringComparison.Ordinal);
            return cut < 0 ? "" : text[(cut + 1)..].Trim();
        }
    }

    /// <summary>Compteur affiché sur la carte (§7.17.3). Vide tant que le favori n'a
    /// jamais servi : « 0× » sur une carte neuve est du bruit, pas une information.</summary>
    [JsonIgnore]
    public string Uses => UseCount > 0 ? UseCount.ToString(CultureInfo.CurrentCulture) + "×" : "";

    /// <summary>Étiquette de la carte — la maquette y met une catégorie, nous la date
    /// d'épinglage : VoxLocal n'a pas de catégories, et en inventer une taxonomie serait
    /// une fonctionnalité entière déguisée en décoration. Culture COURANTE, et non
    /// l'invariante du journal (§10.3) : ceci s'affiche, et `Loc.Apply` aligne la culture
    /// courante sur la langue de l'interface — « 28 Aug » sur un écran anglais (§18.3).</summary>
    [JsonIgnore]
    public string Tag => CreatedAt == default ? "" : CreatedAt.ToString("d MMM", CultureInfo.CurrentCulture);
}
