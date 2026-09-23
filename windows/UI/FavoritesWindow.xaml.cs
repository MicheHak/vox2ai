// UI/FavoritesWindow.xaml.cs — le plateau des favoris (§7.17.3).
//
// Ouvert par le double-appui sur Ctrl (§7.17.1), il pose les messages épinglés en cartes
// SUR LE BUREAU — fenêtre plein écran sans cadre et sans fond, reprise de la maquette
// « Notes Board ». On cherche à la frappe, et un clic INSÈRE la carte choisie dans la
// fenêtre qui avait le premier plan avant lui.
//
// L'ordre des opérations est tout le sujet, et c'est le même qu'au §8.6 : la cible est
// mémorisée par App AVANT que cette fenêtre n'existe (une fois le plateau au premier plan,
// la cible est irrécupérable), et l'injection a lieu APRÈS `Close()`, quand Windows a
// rendu le premier plan à qui l'avait. `TextInjector` sait de toute façon réactiver une
// cible qui l'aurait perdu.
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using VoxLocal.Core;
using VoxLocal.Models;
using VoxLocal.Native;
using VoxLocal.Resources;
using VoxLocal.Services;
using VoxLocal.UI.Glass;

namespace VoxLocal.UI;

public partial class FavoritesWindow : Window
{
    private readonly Logger _log;
    private readonly SettingsService _settings;
    private readonly FavoritesService _favorites;
    private readonly TextInjector _injector;
    private readonly IntPtr _target;
    private readonly Action<string>? _notify;
    private readonly DispatcherTimer _toastTimer;

    /// <summary>Cases par couloir. FIXE, et c'est structurant : c'est ce qui rend un
    /// emplacement reproductible d'une session à l'autre. Un nombre déduit de la largeur
    /// déplacerait toutes les cartes au moindre changement d'écran — et la promesse « ma
    /// carte est là où je l'ai posée » tomberait.</summary>
    private const int PerLane = 4;

    /// <summary>Les couloirs de la maquette. Ce sont des ÉTIQUETTES, pas un classement :
    /// rien dans VoxLocal ne sait de quoi parle un favori, et deviner produirait des
    /// rangements faux. L'utilisateur les remplit en y déposant ce qu'il veut.
    ///
    /// <para>§18 : la table porte des CLÉS de catalogue, pas des libellés — un tableau
    /// statique est construit une fois pour toutes, avant même que la culture ne soit
    /// posée ; y figer du français rendrait la palette insensible à la langue.</para></summary>
    private static readonly (string NomCle, string IndiceCle, Color Dot)[] Lanes =
    {
        ("Favoris_Couloir1_Nom", "Favoris_Couloir1_Indice", Color.FromRgb(0x7C, 0x5C, 0xFF)),
        ("Favoris_Couloir2_Nom", "Favoris_Couloir2_Indice", Color.FromRgb(0x2E, 0xA6, 0xFF)),
        ("Favoris_Couloir3_Nom", "Favoris_Couloir3_Indice", Color.FromRgb(0x2F, 0xD9, 0xA0)),
        ("Favoris_Couloir4_Nom", "Favoris_Couloir4_Indice", Color.FromRgb(0xFF, 0xB0, 0x3D)),
        ("Favoris_Couloir5_Nom", "Favoris_Couloir5_Indice", Color.FromRgb(0xF0, 0x44, 0x7A)),
    };

    /// <summary>L'aura de la case visée pendant un glisser (Annexe D 158) : la roue
    /// conique des cinq teintes de la maquette, mélangée en OKLab par ConicWheel
    /// (§7.11.4). Peinte une fois, figée, partagée par toutes les cases — le
    /// DataTemplate la lit par <c>x:Static</c>.</summary>
    public static ImageSource RingWheel { get; } = ConicWheel.Get(new[]
    {
        Color.FromRgb(0xFF, 0x7A, 0x3D),
        Color.FromRgb(0xF0, 0x44, 0x7A),
        Color.FromRgb(0x7C, 0x5C, 0xFF),
        Color.FromRgb(0x2E, 0xA6, 0xFF),
        Color.FromRgb(0x2F, 0xD9, 0xA0),
    });

    /// <summary>La carte qu'« Entrée » insère : le premier favori qui répond à la
    /// recherche. Sans liste sélectionnable, c'est le plateau qui la désigne.</summary>
    private BoardSlot? _best;

    /// <summary>Toutes les cases à plat — le glisser leur parle directement (allumer la
    /// case visée, effacer la carte saisie) sans reconstruire le plateau à chaque
    /// mouvement de souris.</summary>
    private List<BoardSlot> _slots = new();

    /// <summary>§7.17.3 : le plateau se ferme quand il perd le premier plan — c'est le
    /// comportement d'un calque posé sur le bureau, et ça évite une fenêtre orpheline dont
    /// la cible mémorisée n'a plus rien à voir avec ce que regarde l'utilisateur. Le
    /// drapeau évite de se fermer sur le <c>Deactivated</c> qui précède la toute première
    /// activation.</summary>
    private bool _activated;

    /// <summary>Fermer une fenêtre la DÉSACTIVE — sans ce drapeau, <c>Close()</c> rappelle
    /// <c>Close()</c> depuis <see cref="OnDeactivated"/> et WPF lève un
    /// <see cref="InvalidOperationException"/> (« objet Window en cours de fermeture »),
    /// c'est-à-dire un plantage à CHAQUE insertion. Même garde que <c>_closing</c> dans la
    /// bulle de note (§7.10.13).</summary>
    private bool _closing;

    public FavoritesWindow(Logger log, SettingsService settings, FavoritesService favorites,
                           TextInjector injector, IntPtr target, Action<string>? notify = null)
    {
        InitializeComponent();
        _log = log;
        _settings = settings;
        _favorites = favorites;
        _injector = injector;
        _target = target;
        _notify = notify;

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.2) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            Toast.Visibility = Visibility.Collapsed;
        };

        _favorites.Changed += OnFavoritesChanged;
        Refresh();

        // Le focus va à la recherche, jamais aux cartes : on ouvre le plateau pour
        // TROUVER quelque chose, et les flèches restent accessibles d'une touche.
        Loaded += (_, _) => SearchBox.Focus();
    }

    /// <summary>
    /// §7.17.3 — le plateau couvre l'écran QUI PORTE LE CURSEUR, en pixels physiques.
    /// Ni <c>WindowState.Maximized</c> (qui dépend de l'écran où WPF a posé la fenêtre
    /// avant qu'elle n'existe) ni <c>Left</c>/<c>Top</c> (unités WPF, faux dès que deux
    /// écrans n'ont pas la même mise à l'échelle) : on travaille dans les coordonnées
    /// d'<c>EnumDisplayMonitors</c>, sans conversion.
    /// </summary>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        // L'écran qui porte le curseur, en pixels PHYSIQUES.
        if (Win32.GetCursorPos(out var cursor))
        {
            foreach (var m in MonitorInfo.GetMonitorRects())
            {
                if (cursor.X < m.Left || cursor.X >= m.Right ||
                    cursor.Y < m.Top || cursor.Y >= m.Bottom) continue;
                Win32.MoveWindow(hwnd, m.Left, m.Top, m.Right - m.Left, m.Bottom - m.Top, true);
                break;
            }
        }

        // §7.17.3, Annexe D 157 — le bureau reste visible, flouté, sous un scrim sombre.
        // TROISIÈME jet de la transparence, et il a fallu le bon diagnostic ET la bonne
        // API. Le diagnostic : le « film blanc » des deux premiers jets venait du fond de
        // composition WPF laissé BLANC sous un voile semi-transparent — TryApplyBlurBehind
        // le rend transparent AVANT que quiconque ne peigne. L'API : le backdrop DWM du
        // §7.10.7 (celui des Paramètres) est ACCEPTÉ (S_OK) sur cette fenêtre sans cadre
        // plein écran mais composé en APLAT opaque, sans aucun flou — mesuré à la sonde ;
        // seul l'Acrylic « blur-behind » rend réellement le bureau ici. En cas de refus
        // (transparence coupée, contraste élevé, GPU faible) : le dégradé opaque de la
        // maquette, règle 11.7 — et un refus est un signal, donc journalisé (§10.3).
        bool flou = WindowBackdrop.TryApplyBlurBehind(this, BlurTint);
        Root.Background = flou ? ScrimBoard() : OpaqueBoard();
        if (!flou) _log.Info("§7.17.3 : flou d'arrière-plan refusé — plateau sur fond opaque (règle 11.7).");
    }

    /// <summary>Teinte de l'accent Acrylic, format AABBGGRR : ~8 % de <c>#0B0C0F</c>
    /// (le sombre de la maquette). Jamais zéro — sans teinte, certains builds de Windows
    /// ne floutent pas (Annexe D 157).</summary>
    private const uint BlurTint = 0x140F0C0B;

    /// <summary>Annexe D 157 — l'accent Acrylic PERD le premier rendu complet de toute
    /// fenêtre du processus après la première : flou visible, contenu invisible… sauf les
    /// zones redessinées ensuite (le curseur de la recherche clignotait, seul, sur un
    /// plateau vide — c'est lui qui a donné le diagnostic). Un redessin complet forcé
    /// après la première présentation remet tout à l'écran.</summary>
    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
            new Action(() => Root.InvalidateVisual()));
    }

    /// <summary>Le fond de la maquette, mot pour mot — le REPLI opaque (règle 11.7) :
    /// <c>radial-gradient(120% 90% at 18% 8%, #16181d 0%, #0b0c0f 55%, #07080a 100%)</c>.</summary>
    private static RadialGradientBrush OpaqueBoard() => new()
    {
        Center = new Point(0.18, 0.08),
        GradientOrigin = new Point(0.18, 0.08),
        RadiusX = 1.2,
        RadiusY = 0.9,
        GradientStops = new GradientStopCollection
        {
            new(Color.FromRgb(0x16, 0x18, 0x1D), 0),
            new(Color.FromRgb(0x0B, 0x0C, 0x0F), 0.55),
            new(Color.FromRgb(0x07, 0x08, 0x0A), 1),
        },
    };

    /// <summary>Le même dégradé en SCRIM (~10-16 %), posé sur le flou Acrylic — avec la
    /// teinte de l'accent (<see cref="BlurTint"/>), ~15-20 % d'assombrissement total :
    /// le bureau flouté domine, le flou et les surfaces des cartes assurant à eux seuls
    /// le contraste (Annexe D 157).</summary>
    private static RadialGradientBrush ScrimBoard() => new()
    {
        Center = new Point(0.18, 0.08),
        GradientOrigin = new Point(0.18, 0.08),
        RadiusX = 1.2,
        RadiusY = 0.9,
        GradientStops = new GradientStopCollection
        {
            new(Color.FromArgb(0x1A, 0x16, 0x18, 0x1D), 0),
            new(Color.FromArgb(0x21, 0x0B, 0x0C, 0x0F), 0.55),
            new(Color.FromArgb(0x29, 0x07, 0x08, 0x0A), 1),
        },
    };

    /// <summary>
    /// §7.17.1 — PRENDRE le premier plan, ce que <c>Show()</c> + <c>Activate()</c> ne
    /// suffisent pas à faire ici.
    ///
    /// Windows n'accorde le premier plan qu'au processus ayant reçu la DERNIÈRE entrée
    /// utilisateur. Or le geste est capté par un hook global : l'entrée, elle, est allée à
    /// l'application que regarde l'utilisateur, pas à nous. Sans ce coup de pouce, le
    /// plateau s'affiche — il est <c>Topmost</c> — mais SANS focus clavier : la recherche
    /// n'écrit nulle part, Échap ne ferme rien, et il reste planté à l'écran jusqu'au
    /// premier clic. Défaut mesuré au test terrain du 30/07, invisible en test de fumée
    /// (une fenêtre montrée par un test n'a de toute façon jamais le premier plan).
    ///
    /// La ruse est celle du §8.6, déjà employée par <see cref="TextInjector"/> : une entrée
    /// SYNTHÉTIQUE émise par notre processus fait de nous le dernier émetteur d'entrée, et
    /// la restriction tombe. Un relâchement d'Alt est le geste le plus inoffensif qui soit.
    /// </summary>
    public void ClaimForeground()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        var altUp = new[] { Win32.KeyUp((ushort)Win32.VK_MENU) };
        _ = Win32.SendInput(1, altUp, Marshal.SizeOf<Win32.INPUT>());
        _ = Win32.SetForegroundWindow(hwnd);

        Activate();
        // Le focus CLAVIER ne suit pas l'activation d'office quand la fenêtre vient
        // d'être arrachée au premier plan : il faut le poser explicitement.
        SearchBox.Focus();
        Keyboard.Focus(SearchBox);
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        _activated = true;
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        if (_activated && !_closing) Close();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        _closing = true;
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _toastTimer.Stop();
        _favorites.Changed -= OnFavoritesChanged;
        base.OnClosed(e);
    }

    /// <summary>Échap ferme, d'où qu'il vienne — y compris depuis le champ de recherche,
    /// qui autrement l'avalerait. Le plateau n'a pas de barre de titre : c'est, avec le
    /// bouton « Fermer » et le clic dans le vide, l'une des trois sorties.</summary>
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
            return;
        }
        base.OnPreviewKeyDown(e);
    }

    // ─── Contenu ─────────────────────────────────────────────────────────────

    /// <summary>Le service lève <c>Changed</c> sur le fil de l'appelant. Tous les chemins
    /// d'écriture actuels partent du fil d'interface — on rafraîchit alors TOUT DE SUITE,
    /// sans passer par la file du Dispatcher : après un retrait, la carte doit disparaître
    /// dans le même geste, pas à la trame suivante. Le repli marshalé reste pour un
    /// appelant futur venu d'ailleurs.</summary>
    private void OnFavoritesChanged()
    {
        if (Dispatcher.CheckAccess()) Refresh();
        else Dispatcher.BeginInvoke(new Action(Refresh));
    }

    /// <summary>
    /// §7.17.3 — construit le PLATEAU : une grille d'emplacements fixes, cases vides
    /// comprises. C'est ce qui le distingue d'une liste — une carte reste là où on l'a
    /// rangée, et les trous sont des places où déposer.
    ///
    /// La recherche ESTOMPE au lieu de filtrer (maquette) : retirer les cartes non
    /// trouvées ferait bouger toutes les autres, et on perdrait précisément ce qu'on est
    /// venu chercher — la place où l'on avait rangé.
    /// </summary>
    private void Refresh()
    {
        var all = _favorites.All;
        string query = SearchBox.Text;
        bool searching = query.Trim().Length > 0;

        var parSlot = new Dictionary<int, FavoriteEntry>();
        foreach (var entry in all.Where(e => e.Slot >= 0)) parSlot[entry.Slot] = entry;

        // Toujours les cinq couloirs de la maquette, et toujours un couloir libre APRÈS la
        // dernière carte : un plateau sans place libre n'est plus un plateau.
        int derniere = parSlot.Count == 0 ? 0 : parSlot.Keys.Max() + 1;
        int couloirs = Math.Max(Lanes.Length, ((derniere + PerLane - 1) / PerLane) + 1);

        var vue = new List<BoardLane>(couloirs);
        int trouves = 0;
        _best = null;
        _slots = new List<BoardSlot>(couloirs * PerLane);

        for (int lane = 0; lane < couloirs; lane++)
        {
            var cases = new List<BoardSlot>(PerLane);
            int occupees = 0;
            for (int col = 0; col < PerLane; col++)
            {
                int index = lane * PerLane + col;
                parSlot.TryGetValue(index, out var entry);
                if (entry is not null) occupees++;
                bool correspond = entry is not null && (!searching || FavoritesService.Matches(entry, query));
                if (correspond) trouves++;

                var slot = new BoardSlot
                {
                    Index = index,
                    Entry = entry,
                    SearchOpacity = !searching || correspond ? 1.0 : 0.24,
                };
                if (correspond) _best ??= slot;
                cases.Add(slot);
                _slots.Add(slot);
            }

            var (nom, indice, teinte) = lane < Lanes.Length
                ? (Loc.T(Lanes[lane].NomCle), Loc.T(Lanes[lane].IndiceCle), Lanes[lane].Dot)
                : (Loc.F("Favoris_Couloir_Rangee_Format", lane + 1), "", Lanes[lane % Lanes.Length].Dot);

            vue.Add(new BoardLane
            {
                Name = nom,
                Hint = indice,
                Dot = teinte,
                Count = $"{occupees.ToString(CultureInfo.CurrentCulture)} / {PerLane.ToString(CultureInfo.CurrentCulture)}",
                Slots = cases,
            });
        }

        Board.ItemsSource = vue;

        SearchHint.Visibility = query.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        SearchClear.Visibility = query.Length == 0 ? Visibility.Collapsed : Visibility.Visible;

        CountText.Text = searching
            ? trouves switch
            {
                0 => Loc.T("Favoris_Compte_AucunResultat"),
                1 => Loc.T("Favoris_Compte_UnResultat"),
                _ => Loc.F("Favoris_Compte_Resultats_Format", trouves),
            }
            : all.Count switch
            {
                0 => "",
                1 => Loc.T("Favoris_Compte_UnFavori"),
                _ => Loc.F("Favoris_Compte_Favoris_Format", all.Count),
            };

        // Le carton d'aide ne s'affiche que sur un plateau VRAIMENT vide : pendant une
        // recherche infructueuse, les cartes estompées restent à l'écran (elles sont la
        // réponse : « rien ici ne correspond »), le masquer serait doublement muet.
        EmptyCard.Visibility = all.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyText.Text = Loc.T("Favoris_Vide_Message");
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e) => Refresh();

    private void OnClearSearchClick(object sender, RoutedEventArgs e)
    {
        SearchBox.Clear();
        SearchBox.Focus();
    }

    /// <summary>Le focus clavier reste dans la recherche : « Entrée » insère le premier
    /// favori qui répond. Le plateau, lui, se pilote à la souris — comme la maquette.</summary>
    private void OnSearchKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        // §8.7 contrat 1 : l'insertion n'immobilise plus le fil UI — celui qui héberge la
        // molette (§7.16), le double-Ctrl (§7.17) et Échap (§7.8).
        _ = InsertSelectedAsync();
    }

    /// <summary>Remonte le long de l'arbre visuel jusqu'à l'élément qui porte une case.
    /// Remplace le <c>ContainerFromElement</c> d'un ListBox — le plateau n'en a plus
    /// (cf. l'en-tête du XAML).</summary>
    private static FrameworkElement? SlotElementFrom(object? source)
    {
        var node = source as DependencyObject;
        while (node is not null)
        {
            if (node is FrameworkElement { DataContext: BoardSlot } element) return element;
            node = node is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(node)
                : LogicalTreeHelper.GetParent(node);
        }
        return null;
    }

    private static BoardSlot? SlotFrom(object? source)
        => SlotElementFrom(source)?.DataContext as BoardSlot;

    /// <summary>Clic sur une carte = insertion — mais PAS si le clic terminait un
    /// glisser : on vient de ranger la carte, l'insérer par-dessus serait une action que
    /// personne n'a demandée. Un clic dans une case vide ne fait rien.</summary>
    private void OnCardsClick(object sender, MouseButtonEventArgs e)
    {
        if (_dragged is not null) { _dragged = null; return; }
        if (SlotFrom(e.OriginalSource) is { Entry: { } entry }) _ = InsertAsync(entry);
    }

    // ─── Ranger : glisser-déposer (§7.17.3) ──────────────────────────────────

    /// <summary>La carte saisie, et le point de saisie. Un glisser ne commence qu'au-delà
    /// du seuil système : sans ce seuil, le moindre frémissement de souris pendant un clic
    /// transformerait une insertion en déplacement.</summary>
    private BoardSlot? _pressed;
    private Point _pressedAt;
    private BoardSlot? _dragged;

    /// <summary>Décalage entre le coin de la carte et le point où on l'a saisie : le
    /// fantôme doit rester sous le doigt, pas sauter pour se centrer sur le curseur.</summary>
    private Vector _grabOffset;

    private void OnCardsMouseDown(object sender, MouseButtonEventArgs e)
    {
        _pressed = null;
        _dragged = null;
        if (SlotElementFrom(e.OriginalSource) is not { } element) return;
        if (element.DataContext is not BoardSlot { IsFilled: true } slot) return;

        _pressed = slot;
        _pressedAt = e.GetPosition(this);
        _grabOffset = _pressedAt - element.TranslatePoint(new Point(0, 0), this);
    }

    private void OnCardsMouseMove(object sender, MouseEventArgs e)
    {
        if (_pressed is null || e.LeftButton != MouseButtonState.Pressed) return;

        var now = e.GetPosition(this);
        if (Math.Abs(now.X - _pressedAt.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(now.Y - _pressedAt.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        var slot = _pressed;
        _pressed = null;
        _dragged = slot;

        ShowGhost(slot, now);
        foreach (var s in _slots) s.DragActive = true;
        slot.IsSource = true;

        try
        {
            // DoDragDrop est BLOQUANT : il tient sa propre boucle de messages jusqu'au
            // relâchement. Tout ce qui suit s'exécute une fois le dépôt terminé.
            DragDrop.DoDragDrop(Board, slot.Entry!.Id, DragDropEffects.Move);
        }
        finally
        {
            // `finally` : un glisser peut aussi finir par Échap ou par un dépôt hors
            // fenêtre. Sans cela, le plateau resterait figé en « geste en cours ».
            EndDrag();
        }
    }

    /// <summary>
    /// Le portrait de la carte saisie, qui suivra le curseur.
    ///
    /// Une IMAGE figée, pas un <see cref="VisualBrush"/> de la carte : un VisualBrush est
    /// VIVANT, il refléterait l'effacement à 32 % qu'on pose juste après sur la carte
    /// d'origine — le fantôme s'effacerait avec elle, et le geste redeviendrait aveugle.
    /// Le rendu se fait à l'échelle réelle de l'écran, sans quoi il serait flou sur un
    /// affichage à forte densité.
    /// </summary>
    private void ShowGhost(BoardSlot slot, Point at)
    {
        var carte = CardElementOf(slot);
        if (carte is null || carte.ActualWidth <= 0 || carte.ActualHeight <= 0) return;

        double echelle = VisualTreeHelper.GetDpi(carte).DpiScaleX;
        var portrait = new RenderTargetBitmap(
            (int)Math.Ceiling(carte.ActualWidth * echelle),
            (int)Math.Ceiling(carte.ActualHeight * echelle),
            96 * echelle, 96 * echelle, PixelFormats.Pbgra32);
        portrait.Render(carte);
        portrait.Freeze();

        Ghost.Width = carte.ActualWidth;
        Ghost.Height = carte.ActualHeight;
        GhostTilt.CenterX = carte.ActualWidth / 2;
        GhostTilt.CenterY = carte.ActualHeight / 2;
        Ghost.Fill = new ImageBrush(portrait) { Stretch = Stretch.Fill };
        Ghost.Visibility = Visibility.Visible;
        MoveGhost(at);
    }

    private void MoveGhost(Point at)
    {
        Canvas.SetLeft(Ghost, at.X - _grabOffset.X);
        Canvas.SetTop(Ghost, at.Y - _grabOffset.Y);
    }

    private void EndDrag()
    {
        Ghost.Visibility = Visibility.Collapsed;
        Ghost.Fill = null;
        foreach (var s in _slots)
        {
            s.DragActive = false;
            s.IsOver = false;
            s.IsSource = false;
        }
    }

    /// <summary>L'élément visuel de la carte d'une case — sert au portrait du fantôme.</summary>
    private FrameworkElement? CardElementOf(BoardSlot slot)
    {
        foreach (var element in Descendants(Board))
            if (ReferenceEquals(element.DataContext, slot) && element.Name == "Card")
                return element;
        return null;
    }

    private static IEnumerable<FrameworkElement> Descendants(DependencyObject racine)
    {
        int n = VisualTreeHelper.GetChildrenCount(racine);
        for (int i = 0; i < n; i++)
        {
            var enfant = VisualTreeHelper.GetChild(racine, i);
            if (enfant is FrameworkElement fe) yield return fe;
            foreach (var petit in Descendants(enfant)) yield return petit;
        }
    }

    private void OnSlotDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.StringFormat)
            ? DragDropEffects.Move
            : DragDropEffects.None;
        e.Handled = true;

        MoveGhost(e.GetPosition(this));

        // La case survolée s'allume, une seule à la fois.
        var vise = SlotFrom(e.OriginalSource);
        foreach (var s in _slots) s.IsOver = ReferenceEquals(s, vise);
    }

    private void OnSlotDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.StringFormat) is not string id) return;
        if (SlotFrom(e.OriginalSource) is not { } slot) return;

        e.Handled = true;
        EndDrag();                         // avant le Move : Refresh reconstruit les cases
        _favorites.Move(id, slot.Index);   // Changed → Refresh
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    // ─── Actions ─────────────────────────────────────────────────────────────

    private Task InsertSelectedAsync()
        => _best is { Entry: { } entry } ? InsertAsync(entry) : Task.CompletedTask;

    /// <summary>§8.7 contrats 1 et 5 : la séquence part sur le thread STA de l'injecteur, le
    /// fil UI retourne à sa boucle de messages. Le plateau vient de se fermer : c'est la
    /// politique de la dictée (§8.6) qui s'applique, la cible est ramenée au premier plan si
    /// Windows ne l'a pas déjà fait.</summary>
    private async Task InsertAsync(FavoriteEntry entry)
    {
        _favorites.MarkUsed(entry.Id);
        _log.Info($"§7.17 : favori inséré ({entry.Text.Length} caractères).");

        // Le plateau part AVANT l'injection : Windows rend le premier plan à la cible,
        // et l'injecteur n'a plus qu'à coller.
        Close();

        if (_target == IntPtr.Zero)
        {
            await _injector.CopyToClipboardAsync(entry.Text);
            _notify?.Invoke(Loc.T("Favoris_Toast_AucuneCible"));
            return;
        }

        var report = await _injector.InjectAsync(entry.Text, _target,
            _settings.Current.Behavior.PreserveClipboard, ForegroundPolicy.Reactivate);
        if (report.UserNotice is not null) _notify?.Invoke(report.UserNotice);
    }

    private async void OnCopyClick(object sender, RoutedEventArgs e)
    {
        // Copier n'est pas consommer : le plateau reste ouvert (même règle qu'au §7.9.5).
        if (Find(sender) is not { } entry) return;
        ShowToast(await _injector.CopyToClipboardAsync(entry.Text)
            ? Loc.T("Favoris_Toast_TexteCopie")
            : Loc.T("Favoris_Toast_PressePapiersInaccessible"));
    }

    private void OnUnpinClick(object sender, RoutedEventArgs e)
    {
        if (Find(sender) is not { } entry) return;
        // §10.1 contrat 2 : la suppression n'est publiée qu'une fois ÉCRITE. Le retour du
        // service est donc la seule chose qui autorise à dire « retiré » — l'annoncer
        // d'avance, c'est promettre un retrait que le prochain démarrage démentirait.
        ShowToast(_favorites.Remove(entry.Id) switch   // Removed ⇒ Changed → Refresh
        {
            RemoveOutcome.Removed => Loc.T("Favoris_Toast_Retire"),
            RemoveOutcome.NotRemoved => Loc.F("Favoris_Toast_Conserve_Format", _favorites.LastSave.Label),
            _ => Loc.T("Favoris_Toast_Disparu"),
        });
    }

    /// <summary>
    /// §7.17.4 — épingler ce qui est dans le presse-papiers. C'est la porte d'entrée
    /// PRINCIPALE : le bouton ★ d'une bulle ne sert que les dictées qui n'ont trouvé aucun
    /// champ de saisie (§7.9.1), alors qu'une dictée ordinaire s'insère et ne laisse
    /// aucune bulle derrière elle. Ici, tout ce qui se copie devient un favori.
    ///
    /// Lecture directe : le fil d'interface de WPF est déjà STA, pas besoin du thread
    /// dédié de <see cref="TextInjector"/>. La boucle de réessai, elle, reste nécessaire —
    /// le presse-papiers est une ressource partagée que n'importe quelle application peut
    /// tenir verrouillée (§8.3).
    /// </summary>
    private void OnPinClipboardClick(object sender, RoutedEventArgs e)
    {
        string? texte = null;
        for (int essai = 0; essai < 3 && texte is null; essai++)
        {
            try
            {
                texte = Clipboard.ContainsText() ? Clipboard.GetText() : "";
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                Thread.Sleep(20);   // COMException en dérive
            }
        }

        if (texte is null)
        {
            ShowToast(Loc.T("Favoris_Toast_PressePapiersInaccessible"));
            return;
        }

        ShowToast(_favorites.Pin(texte) switch
        {
            PinOutcome.Pinned => Loc.T("Favoris_Toast_Epingle"),
            // §10.1 contrat 4 : la carte est bien là, mais pas sur le disque — on le dit
            // plutôt que d'annoncer un épinglage qui aura disparu au prochain démarrage.
            PinOutcome.PinnedNotSaved =>
                Loc.F("Favoris_Toast_EpingleSession_Format", _favorites.LastSave.Label),
            PinOutcome.AlreadyPinned => Loc.T("Favoris_Toast_DejaEpingle"),
            PinOutcome.Full => Loc.F("Favoris_Toast_Pleins_Format", FavoritesService.MaxEntries),
            _ => Loc.T("Favoris_Toast_RienACopier"),
        });
    }

    /// <summary>Le bouton porte l'identifiant dans son <c>Tag</c> : le retrouver dans le
    /// service plutôt que de se fier au <c>DataContext</c> garantit qu'on agit sur
    /// l'entrée réellement stockée, même si la grille vient d'être reclassée.</summary>
    private FavoriteEntry? Find(object sender)
    {
        if (sender is not FrameworkElement { Tag: string id }) return null;
        return _favorites.All.FirstOrDefault(f => string.Equals(f.Id, id, StringComparison.Ordinal));
    }

    private void ShowToast(string message)
    {
        ToastText.Text = message;
        Toast.Visibility = Visibility.Visible;
        _toastTimer.Stop();
        _toastTimer.Start();
    }
}
