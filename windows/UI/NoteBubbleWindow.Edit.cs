// UI/NoteBubbleWindow.Edit.cs — édition directe du texte de la bulle (§7.9.3, lot 21).
// Découpe mécanique par région « ─── » extraite de NoteBubbleWindow.xaml.cs
// (lot K, audit du 29/07/2026, §2-O4) — déplacement pur, aucun changement de comportement.
// SetWindowActivatable (dérogation §7.9.3) reste `private` ; commentaires Annexe D 88/120 embarqués.
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using VoxLocal.Core;
using VoxLocal.Native;
using VoxLocal.Resources;
using VoxLocal.Services;
using VoxLocal.UI.Glass;

namespace VoxLocal.UI;

public partial class NoteBubbleWindow : Window
{
    // ─── Édition directe du texte (§7.9.3, lot 21) ───────────────────────────

    /// <summary>Vrai pendant l'édition — la fenêtre est alors ACTIVABLE, ce qu'elle n'est
    /// à aucun autre moment de sa vie.</summary>
    private bool _editing;

    /// <summary>
    /// Fenêtre à qui rendre le premier plan en sortant d'édition. Une bulle porte
    /// `WS_EX_NOACTIVATE` précisément pour ne jamais le voler (§7.9.3) : « Insérer »
    /// s'appuie sur le fait que la fenêtre de l'utilisateur est TOUJOURS au premier plan.
    /// L'édition est la seule exception, donc la seule à devoir réparer ce qu'elle casse.
    /// </summary>
    private IntPtr _editReturnTarget;

    /// <summary>Texte d'avant l'édition — Échap l'y ramène. Distinct de
    /// <c>_originalText</c> (avant retouche IA) et de <c>_textBeforeProposal</c>.</summary>
    private string? _textBeforeEdit;

    /// <summary>
    /// Entre en édition : mémorise la cible d'insertion, rend la fenêtre activable, lui
    /// donne le premier plan, puis pose le curseur à l'endroit cliqué.
    ///
    /// L'ordre compte. `GetForegroundWindow()` doit être lu AVANT toute activation — une
    /// fois la bulle au premier plan, la cible est irrécupérable. Et `SetForegroundWindow`
    /// n'aboutit que parce que l'utilisateur vient de cliquer sur NOTRE fenêtre : Windows
    /// l'accorde au processus qui a reçu la dernière entrée. C'est aussi pourquoi
    /// l'édition ne peut pas s'ouvrir autrement que par un clic.
    /// </summary>
    private void BeginEdit(Point clickPoint)
    {
        // Une bulle occupée porte un texte qui ne lui appartient pas encore : résumé de
        // proposition (§7.14.5), retouche en vol. L'éditer n'aurait aucun sens.
        if (_editing || IsBusy || _closing || _pendingProposal is not null)
        {
            // §13 — un REFUS doit se voir. Sans cette ligne, un clic sans effet est
            // indiscernable d'une édition qui n'a jamais démarré : c'est le défaut
            // d'Annexe D 88 (trois refus corrects lus comme « le raccourci est mort »).
            if (!_closing)
                _log.Info("§7.9.3 : édition refusée — la bulle est occupée.");
            return;
        }

        _editReturnTarget = Win32.GetForegroundWindow();
        _editing = true;
        _textBeforeEdit = _text;

        SetWindowActivatable(true);

        NoteEditor.Text = _text;
        NoteEditor.Visibility = Visibility.Visible;
        NoteText.Visibility = Visibility.Collapsed;

        Activate();
        Win32.SetForegroundWindow(new WindowInteropHelper(this).Handle);
        NoteEditor.Focus();
        Keyboard.Focus(NoteEditor);

        // Curseur là où l'utilisateur a cliqué, pas en tête : il vise un mot précis.
        int index = NoteEditor.GetCharacterIndexFromPoint(clickPoint, true);
        NoteEditor.CaretIndex = index >= 0 ? index : NoteEditor.Text.Length;

        SetStatus(Loc.T("Note_Etape_Modification"), "Glass.State.Listening");

        // §13 : l'ENTRÉE en édition, pas seulement son résultat. C'est le seul moment où
        // une bulle prend le focus clavier — donc le seul suspect si un vol de focus est
        // rapporté. `IsActive` dit si la bascule a réellement abouti : `SetForegroundWindow`
        // peut échouer silencieusement quand un autre processus tient le premier plan.
        _log.Info($"§7.9.3 : édition ouverte ({_text.Length} caractères, " +
                  $"fenêtre active={IsActive}).");

        NotifyLayoutChanged();
    }

    /// <summary>
    /// Sort d'édition. <paramref name="commit"/> faux = Échap, le texte d'avant revient.
    /// Restaure `WS_EX_NOACTIVATE` et rend le premier plan à la fenêtre de l'utilisateur :
    /// sans quoi « Insérer » collerait dans la bulle elle-même.
    /// </summary>
    private void EndEdit(bool commit)
    {
        if (!_editing) return;
        _editing = false;

        string chosen = commit ? NoteEditor.Text : _textBeforeEdit ?? _text;
        _textBeforeEdit = null;

        NoteEditor.Visibility = Visibility.Collapsed;
        NoteText.Visibility = Visibility.Visible;
        SetWindowActivatable(false);

        // Un texte vidé par mégarde laisserait une bulle muette, avec « Insérer » actif
        // sur du vide. On garde alors la version précédente.
        int before = _text.Length;
        if (!string.IsNullOrWhiteSpace(chosen) && chosen != _text)
        {
            SetText(chosen);
            _log.Info($"§7.9.3 : édition validée — {before} → {chosen.Length} caractères.");
            ShowStatus(Loc.T("Note_Statut_ModificationEnregistree"));
        }
        else if (!commit)
        {
            _log.Info("§7.9.3 : édition annulée (Échap) — texte inchangé.");
            ShowStatus(Loc.T("Note_Statut_ModificationAnnulee"));
        }
        else
        {
            // Fermée sans changement : le cas le plus fréquent (clic pour lire, puis
            // clic ailleurs). Journalisé quand même — sans lui, on ne saurait pas que
            // l'édition s'est bien REFERMÉE, donc que le focus a été rendu.
            _log.Info("§7.9.3 : édition fermée — texte inchangé.");
        }

        SetStatus(RestingLabel, RestingColorKey);

        // Rendre le premier plan AVANT que l'utilisateur ne clique « Insérer » : ce
        // bouton lit `GetForegroundWindow()` et n'a aucune cible mémorisée (§7.9.3).
        //
        // Mais SEULEMENT si c'est nous qui l'avons — sinon l'utilisateur a cliqué dans
        // une troisième application, et lui reprendre le premier plan pour le rendre à
        // une fenêtre qu'il vient de quitter serait exactement le vol de focus que tout
        // le §7.9.3 s'emploie à éviter. La sortie d'édition répare ce qu'elle a cassé,
        // rien de plus.
        var self = new WindowInteropHelper(this).Handle;
        if (_editReturnTarget != IntPtr.Zero &&
            !Win32.IsShellWindow(_editReturnTarget) &&
            Win32.GetForegroundWindow() == self)
            Win32.SetForegroundWindow(_editReturnTarget);
        _editReturnTarget = IntPtr.Zero;

        NotifyLayoutChanged();
    }

    /// <summary>Bascule `WS_EX_NOACTIVATE` — le style qui interdit à la bulle de prendre
    /// le focus. Retiré le temps de l'édition, remis aussitôt après : c'est lui qui fait
    /// tenir tout le §7.9.3, et une bulle qui le perdrait durablement volerait le focus
    /// à chaque clic.</summary>
    private void SetWindowActivatable(bool activatable)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        long ex = Win32.GetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE).ToInt64();
        ex = activatable ? ex & ~Win32.WS_EX_NOACTIVATE : ex | Win32.WS_EX_NOACTIVATE;
        Win32.SetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE, new IntPtr(ex));
    }

    /// <summary>Échap annule, Ctrl+Entrée valide. Entrée seul insère un saut de ligne :
    /// une réponse rédigée est multi-ligne, en faire une validation rendrait le texte
    /// impossible à mettre en forme.</summary>
    private void OnEditorKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            EndEdit(commit: false);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            EndEdit(commit: true);
            e.Handled = true;
        }
    }

    /// <summary>Cliquer ailleurs valide — c'est le geste attendu, et surtout la seule
    /// sortie possible si l'utilisateur ne connaît aucun raccourci. Sans cela, une bulle
    /// resterait activable indéfiniment et continuerait de voler le focus.</summary>
    private void OnEditorLostFocus(object sender, KeyboardFocusChangedEventArgs e)
        => EndEdit(commit: true);

    // §7.9.4 (v1.8) — le glisser-déposer OLE du texte (`DragDrop.DoDragDrop`) vivait ici.
    // Il occupait exactement les pixels que le déplacement de la carte réclame désormais,
    // et deux gestes ne peuvent pas se partager les mêmes pixels : il est retiré.
    //
    // Ce n'est pas une perte sèche. Le §7.9.4 notait déjà que le dépôt OLE **n'est pas
    // universel** (Windows Terminal, plusieurs applications Electron l'ignorent
    // silencieusement) et que « Insérer » existe précisément parce que `Ctrl+V`, lui,
    // fonctionne partout. Le geste retiré était le moins fiable des deux, et c'est celui
    // qui, manqué, fermait la bulle (Annexe D 120).

}
