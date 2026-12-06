// UI/ProviderBrand.cs — la MARQUE du prestataire d'IA (§7.18.11).
//
// Une seule raison d'exister : « savoir avec qui je parle et qui me répond » (demande du
// 01/09/2026). Le fichier porte la fonction PURE qui décide de la marque, les deux tracés
// vectoriels. La peinture, elle, est un contrôle à part : UI/Controls/BrandBadge.cs.
//
// L'invariant du §7.18.1 tient : ce qui sort d'ici est une valeur AFFICHABLE, jamais un
// identifiant à tester. Aucun appelant ne branche son comportement sur une marque, et un
// appelant qui l'ignore fonctionne à l'identique.
using System.Windows.Media;
using VoxLocal.Models;
using VoxLocal.Services;

namespace VoxLocal.UI;

/// <summary>§7.18.11 — les trois marques possibles. <see cref="Neutre"/> n'est pas un
/// « pas encore » : c'est le rendu CORRECT d'un fournisseur dont le logo n'a pas été
/// vérifié, au même titre qu'un modèle non vérifié n'entre pas en dur (§7.18.6).</summary>
public enum BrandKind
{
    /// <summary>Le prestataire de référence (§7.18.3) — l'astérisque, en couleur.</summary>
    Claude,

    /// <summary>Le préréglage OpenAI du prestataire compatible (§7.18.4.1) — la fleur,
    /// monochrome, à l'encre de la surface qui la porte.</summary>
    OpenAi,

    /// <summary>Tout le reste : l'initiale du préréglage sur une pastille de verre.</summary>
    Neutral,
}

/// <summary>
/// §7.18.11 — qui répond, sous une forme affichable. <see cref="Name"/> est court par
/// construction (« Claude », « OpenAI », « Mistral ») : il tient dans un bandeau de bulle
/// à côté d'un libellé d'état, là où le nom des consentements
/// (<see cref="AiRewriteService.DisplayNameOf"/>, « Claude (Anthropic) ») déborderait.
/// Les deux coexistent donc, chacun à sa place.
/// </summary>
/// <param name="Kind">Le tracé à peindre, ou son absence.</param>
/// <param name="Name">Nom court, tel qu'on le lit à côté du glyphe.</param>
/// <param name="Initial">La lettre de la pastille de repli — une seule, majuscule.</param>
public sealed record ProviderBrand(BrandKind Kind, string Name, string Initial)
{
    /// <summary>Le préréglage dont le logo est vérifié (§7.18.6). Écrit ici plutôt
    /// qu'emprunté à <see cref="AiPower"/> : celui-là parle d'une échelle de puissance,
    /// celui-ci d'une marque, et les faire dépendre l'un de l'autre lierait deux décisions
    /// qui n'ont aucune raison de bouger ensemble.</summary>
    private const string PresetOpenAi = "openai";

    private static readonly ProviderBrand ClaudeBrand = new(BrandKind.Claude, "Claude", "C");
    private static readonly ProviderBrand OpenAiBrand = new(BrandKind.OpenAi, "OpenAI", "O");

    /// <summary>
    /// §7.18.11 — la marque du COUPLE prestataire + préréglage. Le couple, et pas le seul
    /// prestataire : <c>openai-compat</c> s'affiche « Compatible OpenAI » mais couvre aussi
    /// Mistral, Groq, OpenRouter, Ollama et « Personnalisé » (§7.18.4.1) — router sur
    /// <c>ai.provider</c> seul poserait la fleur d'OpenAI sur un Mistral (Annexe D 167).
    ///
    /// <para>Fonction PURE, d'où deux chaînes en entrée plutôt que <c>Settings</c> : ce qui
    /// décide de ce que l'utilisateur voit se teste sans monter une installation.</para>
    ///
    /// <para>Repli sur Claude pour tout prestataire inconnu, vide ou d'une casse
    /// inattendue : c'est la règle de non-régression du §7.18.2, écrite une fois — un
    /// <c>settings.json</c> qui ignore <c>ai.provider</c> est une installation Anthropic.</para>
    /// </summary>
    public static ProviderBrand Of(string? provider, string? preset)
    {
        if (!string.Equals(provider, OpenAiCompatProvider.ProviderId, StringComparison.Ordinal))
            return ClaudeBrand;

        if (string.Equals(preset, PresetOpenAi, StringComparison.Ordinal))
            return OpenAiBrand;

        // Le libellé vient de la table des préréglages, jamais d'un littéral recopié :
        // la liste déroulante et la marque ne doivent pas diverger d'un nom (§2-O3).
        var label = SettingsBounds.CompatPresetLabel(preset);
        return new ProviderBrand(BrandKind.Neutral, label,
            label.Length > 0 ? label[..1].ToUpperInvariant() : "?");
    }

    /// <summary>La marque de l'installation courante. Le raccourci des trois appelants qui
    /// ont un <see cref="Settings"/> sous la main ; le chemin testable reste
    /// <see cref="Of(string?, string?)"/>.</summary>
    public static ProviderBrand Of(Settings settings)
        => Of(settings.Ai.Provider, settings.Ai.Compat.Preset);

    /// <summary>Le tracé, ou <c>null</c> quand la marque n'en a pas (repli neutre).</summary>
    public Geometry? Glyph => Kind switch
    {
        BrandKind.Claude => BrandGeometry.Claude,
        BrandKind.OpenAi => BrandGeometry.OpenAi,
        _ => null,
    };

    /// <summary>La couleur PROPRE à la marque, ou <c>null</c> quand le tracé prend l'encre
    /// de la surface. Seul l'astérisque en a une : la fleur d'OpenAI est monochrome par
    /// construction, et la teinter la rendrait fausse.</summary>
    public Brush? OwnBrush => Kind == BrandKind.Claude ? BrandGeometry.ClaudeBrush : null;
}

/// <summary>
/// §7.18.11 — les tracés, gelés une fois pour toutes. Des <see cref="Geometry"/> et non des
/// images : la marque est peinte de 14 px (un bandeau) à 150 px (une capture), elle doit
/// prendre l'encre de sa surface, et un vectoriel ne pèse ni dans le binaire ni dans
/// l'arborescence (§4.1).
///
/// <para><c>Freeze()</c> n'est pas de la coquetterie : ces objets sont partagés par des
/// fenêtres qui ne vivent pas toutes sur le même fil (le badge, les bulles, la suite de
/// tests en collection STA). Un Freezable gelé traverse les fils ; le même non gelé lève
/// à la première peinture depuis un autre.</para>
/// </summary>
internal static class BrandGeometry
{
    /// <summary>
    /// L'astérisque de Claude. VECTORISÉ depuis le PNG fourni le 01/09/2026 — le « SVG »
    /// officiel n'encapsulait qu'un bitmap en base64 : contour par arêtes orientées puis
    /// Douglas-Peucker, 100 sommets pour un tracé qui n'est fait que de segments droits.
    /// Cadre 0..100 sur les deux axes.
    /// </summary>
    private const string ClaudeData =
        "F1 M27.9,0 L32.2,0.6 L33.9,2.1 L40.3,16.9 L49,33.7 L50.3,38.2 L51,38.2 L51.1,37.6 " +
        "L53.8,7.3 L55.4,3.5 L58,1.8 L58.6,1.5 L61,2.6 L62.8,5.2 L62.9,6.2 L57.7,35.3 " +
        "L59.2,34.7 L71,19.6 L76.5,13.6 L79.4,11.2 L83.8,11.2 L86.7,15.6 L85.5,20.9 " +
        "L72.1,38.1 L68.9,44.1 L70.2,44.3 L82.2,41.6 L95.9,39.3 L99.4,40.9 L99.7,42.8 " +
        "L98.4,45.9 L66.1,53.5 L74.2,54.4 L82.4,54.4 L94.9,55.3 L98.2,57.5 L99.9,59.8 " +
        "L100,60.9 L99.6,62.4 L94.2,64.7 L65.6,58.1 L70.9,63.6 L89.1,80.1 L89.4,82.9 " +
        "L88.3,84.5 L86.7,84.3 L65.6,67.5 L65.6,68.4 L77.2,85.6 L77.6,90.4 L76.9,91.6 " +
        "L74.7,92.4 L71.3,91.6 L65.4,83.4 L55,66.8 L54.6,67.2 L51.8,97.3 L50.5,98.9 " +
        "L47.7,100 L44.9,98.2 L43.5,95 L49.7,63.8 L48.9,64.1 L34.1,84.4 L27.1,91.8 " +
        "L24.9,92.6 L22.3,91.3 L22.8,87.7 L39.9,65.4 L43.7,61.2 L43.8,60.2 L17.2,77.5 " +
        "L12.4,78 L10.4,76.2 L10.7,73 L12.1,71.7 L20.1,66.2 L39.3,55.6 L39.6,54.8 " +
        "L39.3,54 L4.8,52.7 L2.3,52.2 L0,49.2 L0.2,47.6 L2.2,46.3 L39.7,49.1 L39.8,48.4 " +
        "L38.8,47.5 L18.4,34.1 L9.8,27.9 L8.3,26 L7.7,21.7 L10.1,19 L15.1,19.2 L38.3,37 " +
        "L39.2,36.8 L33.2,25.5 L24.2,10.5 L23.1,4.8 L26.1,0.7Z";

    /// <summary>
    /// La fleur d'OpenAI, telle que le SVG officiel la donne. <c>F1</c> = remplissage
    /// NONZERO : WPF remplit en <c>EvenOdd</c> par défaut là où SVG est en <c>nonzero</c>,
    /// et sans lui l'entrelacement des anneaux se remplit à l'envers (Annexe D 167).
    /// </summary>
    private const string OpenAiData =
        "F1 M37.532 16.87a9.963 9.963 0 0 0-.856-8.184 10.078 10.078 0 0 0-10.855-4.835A9.964 " +
        "9.964 0 0 0 18.306.5a10.079 10.079 0 0 0-9.614 6.977 9.967 9.967 0 0 0-6.664 4.834 " +
        "10.08 10.08 0 0 0 1.24 11.817 9.965 9.965 0 0 0 .856 8.185 10.079 10.079 0 0 0 " +
        "10.855 4.835 9.965 9.965 0 0 0 7.516 3.35 10.078 10.078 0 0 0 9.617-6.981 9.967 " +
        "9.967 0 0 0 6.663-4.834 10.079 10.079 0 0 0-1.243-11.813zM22.498 37.886a7.474 7.474 " +
        "0 0 1-4.799-1.735c.061-.033.168-.091.237-.134l7.964-4.6a1.294 1.294 0 0 0 " +
        ".655-1.134V19.054l3.366 1.944a.12.12 0 0 1 .066.092v9.299a7.505 7.505 0 0 " +
        "1-7.49 7.496zM6.392 31.006a7.471 7.471 0 0 1-.894-5.023c.06.036.162.099.237.141l7.964 " +
        "4.6a1.297 1.297 0 0 0 1.308 0l9.724-5.614v3.888a.12.12 0 0 1-.048.103l-8.051 " +
        "4.649a7.504 7.504 0 0 1-10.24-2.744zM4.297 13.62A7.469 7.469 0 0 1 8.2 10.333c0 " +
        ".068-.004.19-.004.274v9.201a1.294 1.294 0 0 0 .654 1.132l9.723 5.614-3.366 " +
        "1.944a.12.12 0 0 1-.114.01L7.04 23.856a7.504 7.504 0 0 1-2.743-10.237zm27.658 " +
        "6.437l-9.724-5.615 3.367-1.943a.121.121 0 0 1 .113-.01l8.052 4.648a7.498 7.498 0 0 " +
        "1-1.158 13.528v-9.476a1.293 1.293 0 0 0-.65-1.132zm3.35-5.043c-.059-.037-.162-.099-.236-.141l-7.965-4.6a1.298 " +
        "1.298 0 0 0-1.308 0l-9.723 5.614v-3.888a.12.12 0 0 1 .048-.103l8.05-4.645a7.497 " +
        "7.497 0 0 1 11.135 7.763zm-21.063 6.929l-3.367-1.944a.12.12 0 0 " +
        "1-.065-.092v-9.299a7.497 7.497 0 0 1 12.293-5.756 6.94 6.94 0 0 0-.236.134l-7.965 " +
        "4.6a1.294 1.294 0 0 0-.654 1.132l-.006 11.225zm1.829-3.943l4.33-2.501 4.332 2.5v5l-4.331 " +
        "2.5-4.331-2.5V18z";

    internal static readonly Geometry Claude = Freeze(Geometry.Parse(ClaudeData));
    internal static readonly Geometry OpenAi = Freeze(Geometry.Parse(OpenAiData));

    /// <summary>L'orange de la marque, relevé sur les pixels du logo fourni (§7.18.11).</summary>
    internal static readonly Brush ClaudeBrush = FreezeBrush(
        new SolidColorBrush(Color.FromRgb(0xD9, 0x77, 0x57)));

    private static Geometry Freeze(Geometry g)
    {
        g.Freeze();
        return g;
    }

    private static Brush FreezeBrush(Brush b)
    {
        b.Freeze();
        return b;
    }
}

/// <summary>
/// §7.18.11 — une entrée des listes déroulantes de l'onglet IA (§9.8) : l'identifiant
/// qu'on enregistre, le libellé qu'on lit, la marque qu'on voit. Un objet de DONNÉES et
/// non un <c>ComboBoxItem</c> — le gabarit instancie un <c>BrandBadge</c> par usage, là où
/// un élément visuel posé en <c>Content</c> n'aurait qu'un parent et sauterait de la liste
/// ouverte à la zone fermée.
/// </summary>
/// <param name="Id">Ce qui part dans <c>settings.json</c> — <c>ai.provider</c> ou
/// <c>ai.compat.preset</c> selon la liste.</param>
/// <param name="Label">Le nom montré, celui de la table (§2-O3).</param>
/// <param name="Brand">La marque peinte à gauche du nom.</param>
public sealed record BrandChoice(string Id, string Label, ProviderBrand Brand)
{
    // Le lecteur d'écran annonce une entrée de liste par ce texte : le ToString synthétisé
    // du record (« BrandChoice { Id = … } ») était lu tel quel. ItemTemplate et
    // DisplayMemberPath ne coexistent pas, d'où la surcharge (§18.5, Annexe D 206).
    public override string ToString() => Label;
}
