// UI/BoardSlot.cs — une CASE et un COULOIR du plateau (§7.17.3).
//
// Le plateau n'est pas une liste : c'est une grille d'emplacements fixes, répartis en
// couloirs, dont certains sont vides. C'est cette distinction qui permet de RANGER une
// carte — la déposer là où on veut la retrouver — au lieu de subir un classement.
//
// La case est OBSERVABLE, et c'est nécessaire : pendant un glisser, les cases changent
// d'aspect (les places libres se dessinent plus franchement, celle qu'on survole s'allume,
// la carte saisie s'efface). Reconstruire le plateau à chaque mouvement de souris serait
// hors de question — on notifie donc trois booléens, comme la maquette qui recalcule ses
// `emptyOpacity` / `hintOpacity` / `ringOpacity` à chaque image.
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using VoxLocal.Models;
using VoxLocal.Resources;

namespace VoxLocal.UI;

public sealed class BoardSlot : INotifyPropertyChanged
{
    private bool _dragActive;
    private bool _isOver;
    private bool _isSource;

    public int Index { get; init; }

    /// <summary>Le favori posé ici, ou <c>null</c> si la case est libre.</summary>
    public FavoriteEntry? Entry { get; init; }

    public bool IsEmpty => Entry is null;
    public bool IsFilled => Entry is not null;

    /// <summary>
    /// §7.17.3 — la recherche ESTOMPE au lieu de filtrer, comme la maquette. Sur un
    /// plateau, retirer les cartes non trouvées ferait bouger toutes les autres : on
    /// perdrait précisément ce qu'on est venu chercher, la place où l'on avait rangé.
    /// </summary>
    public double SearchOpacity { get; init; } = 1.0;

    /// <summary>Un glisser est en cours QUELQUE PART sur le plateau : toutes les places
    /// libres se dessinent alors plus franchement (maquette : 0,45 → 0,75).</summary>
    public bool DragActive
    {
        get => _dragActive;
        set => Set(ref _dragActive, value, nameof(DragActive),
                   nameof(EmptyOpacity), nameof(HintOpacity),
                   nameof(RingOpacity), nameof(RingVisible));
    }

    /// <summary>Cette case-ci est sous le curseur pendant le glisser.</summary>
    public bool IsOver
    {
        get => _isOver;
        set => Set(ref _isOver, value, nameof(IsOver),
            nameof(EmptyOpacity), nameof(HintOpacity),
            nameof(RingOpacity), nameof(RingVisible), nameof(SlotMargin));
    }

    /// <summary>C'est la carte de cette case qu'on est en train de déplacer : elle
    /// s'efface sur place, pour qu'on comprenne que ce qui suit le curseur est bien
    /// elle (maquette : `bubbleOpacity` 0,32).</summary>
    public bool IsSource
    {
        get => _isSource;
        set => Set(ref _isSource, value, nameof(IsSource), nameof(CardOpacity),
            nameof(RingOpacity), nameof(RingVisible), nameof(SlotMargin));
    }

    // ─── Ce que le XAML lie, mot pour mot d'après la maquette ────────────────

    public double CardOpacity => IsSource ? 0.32 : SearchOpacity;

    public double EmptyOpacity => IsOver ? 1.0 : (DragActive ? 0.75 : 0.45);

    public double HintOpacity => IsOver ? 1.0 : (DragActive ? 0.7 : 0.0);

    /// <summary>L'aura conique de la maquette (Annexe D 158), trois états : franche sur
    /// la case visée (0,85 — jamais la case d'origine, y déposer serait un non-geste),
    /// discrète sur chaque place libre pendant le geste (0,3), absente sinon.</summary>
    public double RingOpacity => IsOver && !IsSource
        ? 0.85
        : DragActive && IsEmpty ? 0.3 : 0.0;

    /// <summary>Hors geste, l'aura SORT de l'arbre visuel : un élément à opacité nulle
    /// se compose quand même, et vingt effets de flou invisibles ne sont pas gratuits.</summary>
    public bool RingVisible => RingOpacity > 0;

    /// <summary>La case survolée GROSSIT (maquette : `scale(1.035)`, jamais la case
    /// d'origine). Par une marge, pas par un transform : dans un template les Freezable
    /// sont figés (§7.10.5), et une marge se règle sans animation.</summary>
    public Thickness SlotMargin => IsOver && !IsSource
        ? new Thickness(-5, -5, 11, 11)
        : new Thickness(0, 0, 16, 16);

    /// <summary>Le nom UIA de la case : l'élément d'un <c>ItemsControl</c> s'annonce par son
    /// <c>ToString()</c>, qui disait « VoxLocal.UI.BoardSlot » (§18.5, Annexe D 205).</summary>
    public override string ToString() => Entry?.Title ?? Loc.T("A11y_Favorites_EmptySlot");

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Le nom de la propriété d'abord, les dérivées ensuite : en C# un
    /// <c>params</c> se met en dernier, donc pas de <c>CallerMemberName</c> ici.</summary>
    private void Set(ref bool field, bool value, string name, params string[] derives)
    {
        if (field == value) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        foreach (var derive in derives)
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(derive));
    }
}

/// <summary>
/// Un COULOIR : une rangée nommée de quatre cases. C'est la structure de la maquette, et
/// elle porte tout le sens du plateau — sans les couloirs, une grille de cartes n'est
/// qu'une liste étalée.
///
/// Les noms par défaut viennent de la maquette. Ils ne sont pas déduits du contenu : rien
/// dans VoxLocal ne sait de quoi parle un favori, et deviner produirait des classements
/// faux. Ce sont des ÉTIQUETTES, que l'utilisateur remplit en y rangeant ce qu'il veut.
/// </summary>
public sealed class BoardLane
{
    public string Name { get; init; } = "";
    public string Hint { get; init; } = "";
    public Color Dot { get; init; }
    public string Count { get; init; } = "";
    public IReadOnlyList<BoardSlot> Slots { get; init; } = Array.Empty<BoardSlot>();

    /// <summary>Pastille de couleur du couloir, gelée (elle ne change jamais).</summary>
    public Brush DotBrush
    {
        get
        {
            var brush = new SolidColorBrush(Dot);
            brush.Freeze();
            return brush;
        }
    }

    /// <summary>Halo de la pastille — la maquette pose une lueur sous chaque point.</summary>
    public Color DotGlow => Dot;

    /// <summary>Le nom UIA du couloir, même raison que <see cref="BoardSlot.ToString"/>.</summary>
    public override string ToString() => Name;
}
