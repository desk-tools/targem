using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Targem.Interop;

namespace Targem.UI;

/// <summary>Read-only box that records a key combination when focused.</summary>
public sealed class HotkeyBox : TextBox
{
    /// <summary>Raised with true while a box is capturing, so global hotkeys can be suspended.</summary>
    public static event Action<bool>? CaptureStateChanged;

    private Hotkey? _hotkey;

    public HotkeyBox()
    {
        IsReadOnly = true;
        IsReadOnlyCaretVisible = false;
        IsUndoEnabled = false;
        Cursor = Cursors.Hand;
        FlowDirection = FlowDirection.LeftToRight;
        HorizontalContentAlignment = HorizontalAlignment.Center;
        ContextMenu = null;
    }

    public bool AllowEmpty { get; set; }

    public Hotkey? Hotkey
    {
        get => _hotkey;
        set
        {
            _hotkey = value;
            Text = value?.ToString() ?? (AllowEmpty ? "(ללא)" : "");
        }
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        CaptureStateChanged?.Invoke(true);
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        Hotkey = _hotkey; // drop any half-typed hint
        CaptureStateChanged?.Invoke(false);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var mods = Keyboard.Modifiers;

        if (key == Key.Tab && mods is ModifierKeys.None or ModifierKeys.Shift)
            return; // keep keyboard navigation working

        e.Handled = true;

        if (Hotkey.IsModifierKey(key))
        {
            Text = new Hotkey(mods, Key.None).ToString().Replace("None", "…");
            return;
        }
        if ((key is Key.Back or Key.Delete) && mods == ModifierKeys.None)
        {
            if (AllowEmpty) Hotkey = null;
            return;
        }
        if (key == Key.Escape && mods == ModifierKeys.None)
        {
            Hotkey = _hotkey;
            return;
        }

        var candidate = new Hotkey(mods, key);
        if (candidate.IsValid) Hotkey = candidate;
        else Text = "צריך Ctrl, Alt או Win יחד עם מקש";
    }
}
