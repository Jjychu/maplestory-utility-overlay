using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using MapleOverlay.App.Overlay;

namespace MapleOverlay.App.QuickMenu;

/// <summary>
/// The menu the hotkey opens, centred over the game. It takes keyboard focus so arrows, Enter and numbers work, and
/// hands focus back to the game when done. Esc, the hotkey again or clicking elsewhere closes it.
/// </summary>
internal sealed class QuickMenuWindow : Window
{
    private readonly IReadOnlyList<QuickMenuEntry> _entries;
    private readonly QuickMenuSettings _hotkey;
    private readonly PixelRect _gameBounds;
    private readonly List<(QuickMenuEntry Entry, Button Button)> _rows = [];
    private IntPtr _game;
    private bool _closing;
    private long _openedAt;

    // Keys pressed this soon after opening were meant for the game (the player was still mashing a skill).
    private const int ShortcutDelayMs = 250;

    public QuickMenuWindow(IReadOnlyList<QuickMenuEntry> entries, QuickMenuSettings hotkey, PixelRect gameBounds)
    {
        _entries = entries;
        _hotkey = hotkey;
        _gameBounds = gameBounds;
        Title = "MapleOverlay menu";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Width = 300;
        SizeToContent = SizeToContent.Height;
        Content = BuildContent();
        PreviewKeyDown += OnKey;
        Deactivated += (_, _) => Dispatcher.BeginInvoke(CloseOnce);
    }

    public void Open()
    {
        _game = GetForegroundWindow(); // the hotkey is only held while the game is in front
        new WindowInteropHelper(this).EnsureHandle();
        _openedAt = Environment.TickCount64;
        Show();
        Activate();
    }

    public void CloseOnce()
    {
        if (!_closing)
        {
            _closing = true;
            Close();
        }
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        CenterOverGame();
        // Start on the current character, so a swap is one arrow press and Enter.
        _rows.OrderByDescending(r => r.Entry.IsChecked && r.Entry.Group == QuickMenuContents.Characters)
            .First().Button.Focus();
    }

    /// <summary>The row <paramref name="step"/> away from <paramref name="index"/>, wrapping round the ends.</summary>
    internal static int Move(int index, int step, int count) =>
        index < 0 ? (step > 0 ? 0 : count - 1) : (index + step + count) % count;

    private void Pick(QuickMenuEntry entry)
    {
        if (_closing)
        {
            return;
        }
        if (entry.ReturnsToGame)
        {
            ReturnToGame();
            entry.Run();
        }
        else
        {
            entry.Run(); // while we are still in front, so the new window can take focus
            CloseOnce();
        }
    }

    private void ReturnToGame()
    {
        SetForegroundWindow(_game);
        CloseOnce();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (e.IsRepeat)
        {
            e.Handled = true; // a key held down since before the menu opened, such as an attack key
            return;
        }
        if (key == Key.Escape
            || (KeyInterop.VirtualKeyFromKey(key) == _hotkey.VirtualKey && Keyboard.Modifiers == _hotkey.Modifiers))
        {
            e.Handled = true;
            ReturnToGame();
            return;
        }
        if (key is Key.Up or Key.Down)
        {
            e.Handled = true;
            var from = _rows.FindIndex(r => r.Button.IsKeyboardFocused);
            _rows[Move(from, key == Key.Down ? 1 : -1, _rows.Count)].Button.Focus();
            return;
        }
        var picks = key is Key.Enter or Key.Space;
        char? typed = key switch
        {
            >= Key.D1 and <= Key.D9 => (char)('1' + (key - Key.D1)),
            >= Key.NumPad1 and <= Key.NumPad9 => (char)('1' + (key - Key.NumPad1)),
            _ => null,
        };
        if (!picks && typed is null)
        {
            return;
        }
        e.Handled = true;
        if (Environment.TickCount64 - _openedAt < ShortcutDelayMs)
        {
            return;
        }
        var row = picks
            ? _rows.FirstOrDefault(r => r.Button.IsKeyboardFocused)
            : _rows.FirstOrDefault(r => r.Entry.Shortcut == typed);
        if (row.Entry is { } entry)
        {
            Pick(entry);
        }
    }

    private UIElement BuildContent()
    {
        var panel = new StackPanel { Margin = new Thickness(10) };
        foreach (var group in _entries.GroupBy(x => x.Group))
        {
            panel.Children.Add(new TextBlock
            {
                Text = group.Key, Foreground = Brushes.Gray, Margin = new Thickness(0, 6, 0, 2),
            });
            foreach (var entry in group)
            {
                var row = new DockPanel();
                var shortcut = new TextBlock { Text = entry.Shortcut?.ToString() ?? "", Width = 18, Opacity = 0.6 };
                var check = new TextBlock { Text = entry.IsChecked ? "✓" : "", Width = 18 };
                DockPanel.SetDock(shortcut, Dock.Left);
                DockPanel.SetDock(check, Dock.Right);
                row.Children.Add(shortcut);
                row.Children.Add(check);
                row.Children.Add(new TextBlock { Text = entry.Text, TextTrimming = TextTrimming.CharacterEllipsis });
                var button = new Button
                {
                    Content = row,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Padding = new Thickness(6, 3, 6, 3),
                    Margin = new Thickness(0, 1, 0, 1),
                };
                button.Click += (_, _) => Pick(entry);
                // The default focus outline is too faint to steer by.
                button.GotKeyboardFocus += (_, _) =>
                {
                    button.Background = SystemColors.HighlightBrush;
                    button.Foreground = SystemColors.HighlightTextBrush;
                };
                button.LostKeyboardFocus += (_, _) =>
                {
                    button.ClearValue(BackgroundProperty);
                    button.ClearValue(ForegroundProperty);
                };
                _rows.Add((entry, button));
                panel.Children.Add(button);
            }
        }
        panel.Children.Add(new TextBlock
        {
            Text = $"↑ ↓ and Enter to pick. Esc or {_hotkey.Describe()} closes.",
            Foreground = Brushes.Gray, Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap,
        });
        return new Border { BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1), Child = panel };
    }

    // Both rectangles are in physical pixels, so this is right at any display scale.
    private void CenterOverGame()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        var own = NativeMethods.GetWindowBounds(hwnd);
        NativeMethods.SetWindowPos(
            hwnd, NativeMethods.HWND_TOPMOST,
            _gameBounds.X + (_gameBounds.Width - own.Width) / 2,
            _gameBounds.Y + Math.Max(0, (_gameBounds.Height - own.Height) / 2),
            0, 0, 0x0001); // SWP_NOSIZE
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
}
