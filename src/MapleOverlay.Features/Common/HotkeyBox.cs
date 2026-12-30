using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace MapleOverlay.Features.Common;

/// <summary>A box that takes the next key pressed in it as a key combination, with a button that turns it off.</summary>
internal sealed class HotkeyBox : StackPanel
{
    private readonly TextBox _box = new() { IsReadOnly = true, Width = 140, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Click the box, then press a key" };

    public HotkeyBox(string label, (int VirtualKey, ModifierKeys Modifiers) now)
    {
        Orientation = Orientation.Horizontal;
        AutomationProperties.SetName(_box, label);
        var clear = new Button { Content = "Clear", ToolTip = "Turns the key off", Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        clear.Click += (_, _) => Set(0, ModifierKeys.None);
        Children.Add(_box);
        Children.Add(clear);
        _box.Text = HotkeyText.Describe(now.VirtualKey, now.Modifiers);
        _box.PreviewKeyDown += (_, e) =>
        {
            var key = e.Key switch { Key.System => e.SystemKey, Key.ImeProcessed => e.ImeProcessedKey, _ => e.Key };
            if (key != Key.Tab)
            {
                e.Handled = true;
                Choose(key, Keyboard.Modifiers);
            }
        };
    }

    public event Action<(int VirtualKey, ModifierKeys Modifiers)>? Chosen;

    /// <summary>What it says now.</summary>
    internal string Text => _box.Text;

    internal void Choose(Key key, ModifierKeys modifiers)
    {
        // Not a lone modifier, nor F12, which Windows keeps for itself.
        if (key is not (Key.Escape or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.F12 or Key.None))
        {
            Set(KeyInterop.VirtualKeyFromKey(key), modifiers);
        }
    }

    private void Set(int virtualKey, ModifierKeys modifiers)
    {
        _box.Text = HotkeyText.Describe(virtualKey, modifiers);
        Chosen?.Invoke((virtualKey, modifiers));
    }
}
