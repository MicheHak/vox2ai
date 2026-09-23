// UI/Controls/HotkeyRecorder.cs — capture d'un raccourci (§6.5).
// Capture sur PreviewKeyDown avec e.Handled = true, résolution de Key.System,
// rejet des modificateurs seuls et des combinaisons sans modificateur.
// L'appelant TESTE l'enregistrement (RegisterHotKey) avant de sauvegarder.
using System.Windows.Controls;
using System.Windows.Input;
using VoxLocal.Native;
using VoxLocal.Resources;

namespace VoxLocal.UI.Controls;

public sealed class HotkeyRecorder : TextBox
{
    public HotkeyRecorder()
    {
        IsReadOnly = true;
        IsReadOnlyCaretVisible = false;
        IsUndoEnabled = false;
        ContextMenu = null;
    }

    /// <summary>(modificateurs MOD_*, code virtuel, libellé). Levé après validation locale ;
    /// l'abonné doit tester RegisterHotKey avant de persister (§6.5).</summary>
    public event Action<uint, uint, string>? HotkeyCaptured;

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        e.Handled = true;   // §6.5 : rien ne doit fuir vers le TextBox

        // Alt + touche arrive en Key.System
        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (IsModifierKey(key))
        {
            Text = "…";
            return;
        }

        uint modifiers = 0;
        var current = Keyboard.Modifiers;
        if ((current & ModifierKeys.Control) != 0) modifiers |= Win32.MOD_CONTROL;
        if ((current & ModifierKeys.Alt) != 0) modifiers |= Win32.MOD_ALT;
        if ((current & ModifierKeys.Shift) != 0) modifiers |= Win32.MOD_SHIFT;
        if ((current & ModifierKeys.Windows) != 0) modifiers |= Win32.MOD_WIN;

        // §6.5 : refuser une combinaison sans Ctrl, Alt ou Win (Shift seul insuffisant)
        if ((modifiers & (Win32.MOD_CONTROL | Win32.MOD_ALT | Win32.MOD_WIN)) == 0)
        {
            Text = Loc.T("Hotkey_AjoutezUnModificateur");
            return;
        }

        uint vk = (uint)KeyInterop.VirtualKeyFromKey(key);
        string display = BuildDisplay(modifiers, vk);
        Text = display;
        HotkeyCaptured?.Invoke(modifiers, vk, display);
    }

    private static bool IsModifierKey(Key key) => key is
        Key.LeftCtrl or Key.RightCtrl or
        Key.LeftAlt or Key.RightAlt or
        Key.LWin or Key.RWin or
        Key.LeftShift or Key.RightShift;

    private static string BuildDisplay(uint modifiers, uint vk)
    {
        var parts = new List<string>(4);
        // §18 : les quatre noms passent par le catalogue. Ctrl, Alt et Win s'écrivent
        // pareil dans les deux langues — mais « Maj » est « Shift » en anglais, et le
        // capuchon d'un raccourci enseigné doit dire ce qui est écrit sur le clavier.
        if ((modifiers & Win32.MOD_CONTROL) != 0) parts.Add(Loc.T("Hotkey_Touche_Ctrl"));
        if ((modifiers & Win32.MOD_ALT) != 0) parts.Add(Loc.T("Hotkey_Touche_Alt"));
        if ((modifiers & Win32.MOD_SHIFT) != 0) parts.Add(Loc.T("Hotkey_Touche_Maj"));
        if ((modifiers & Win32.MOD_WIN) != 0) parts.Add(Loc.T("Hotkey_Touche_Win"));
        parts.Add(Win32.KeyDisplayName(vk));
        return string.Join(" + ", parts);
    }
}
