// UI/FavoriteAccent.cs — la couleur d'une carte du plateau (§7.17.3).
//
// La maquette de référence (« Notes Board ») donne à chaque carte une teinte parmi cinq :
// c'est ce qui fait vivre une grille de cartes autrement identiques, et c'est ce qui
// permet de retrouver une carte du coin de l'œil sans la lire. VoxLocal n'a PAS de
// catégories — la teinte est donc dérivée de l'identifiant, pas d'un classement inventé
// pour l'occasion.
//
// LE HACHAGE DOIT ÊTRE STABLE. `string.GetHashCode()` est randomisé par processus depuis
// .NET Core : l'employer ici donnerait des couleurs qui changent à CHAQUE lancement, et le
// repère visuel qu'on vient de créer serait détruit par le premier redémarrage. D'où la
// somme FNV explicite ci-dessous.
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace VoxLocal.UI;

public static class FavoriteAccent
{
    /// <summary>Les cinq teintes de la maquette, dans son ordre.</summary>
    public static readonly Color[] Tones =
    {
        Color.FromRgb(0x7C, 0x5C, 0xFF),   // violet
        Color.FromRgb(0x2E, 0xA6, 0xFF),   // bleu
        Color.FromRgb(0x2F, 0xD9, 0xA0),   // turquoise
        Color.FromRgb(0xFF, 0xB0, 0x3D),   // ambre
        Color.FromRgb(0xF0, 0x44, 0x7A),   // rose
    };

    /// <summary>FNV-1a 32 bits, replié sur les cinq teintes. Fonction PURE et stable d'un
    /// lancement à l'autre — c'est tout l'intérêt (cf. l'en-tête).</summary>
    public static int IndexOf(string? id)
    {
        if (string.IsNullOrEmpty(id)) return 0;
        unchecked
        {
            uint hash = 2166136261;
            foreach (char c in id)
            {
                hash ^= c;
                hash *= 16777619;
            }
            return (int)(hash % (uint)Tones.Length);
        }
    }

    public static Color For(string? id) => Tones[IndexOf(id)];
}

/// <summary>
/// Identifiant → teinte. <c>ConverterParameter</c> : <c>color</c> rend une
/// <see cref="Color"/> (effets), <c>glow</c> une brosse translucide, rien un aplat.
/// Les brosses sont GELÉES : une carte n'en change jamais, et une brosse gelée n'est plus
/// suivie par le système de propriétés.
/// </summary>
public sealed class FavoriteAccentConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var color = FavoriteAccent.For(value as string);
        switch (parameter as string)
        {
            case "color":
                return color;
            case "glow":
            {
                var glow = new SolidColorBrush(Color.FromArgb(0xAA, color.R, color.G, color.B));
                glow.Freeze();
                return glow;
            }
            default:
            {
                var brush = new SolidColorBrush(color);
                brush.Freeze();
                return brush;
            }
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException("Une teinte ne se relit pas.");
}
