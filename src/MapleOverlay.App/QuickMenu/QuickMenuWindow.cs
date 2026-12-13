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
    private readonly Func<IReadOnlyList<QuickMenuEntry>> _build;
    private readonly QuickMenuSettings _hotkey;
    private readonly PixelRect _gameBounds;
    private readonly List<(QuickMenuEntry Entry, Button Button)> _rows = [];
    private IntPtr _game;
    private bool _closing;
    private bool _placed;
    private long _openedAt;

    // Keys pressed this soon after opening were meant for the game (the player was still mashing a skill).
    private const int ShortcutDelayMs = 250;

    private static readonly Brush Back = Frozen(0x17, 0x19, 0x1E);
    private static readonly Brush Fore = Frozen(0xE8, 0xE9, 0xEC);
    private static readonly Brush Muted = Frozen(0xA2, 0xA8, 0xB5);
    private static readonly Brush Line = Frozen(0x34, 0x38, 0x42);
    private static readonly Brush Accent = Frozen(0xF2, 0x8C, 0x28);
    private static readonly Brush Soft = Frozen(0x33, 0x29, 0x1F);
    private static readonly Brush Warn = Frozen(0xF2, 0xB5, 0x3C);
    private static readonly Brush Off = Frozen(0x4A, 0x4F, 0x5B);

    private static SolidColorBrush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    /// <param name="build">The entries, built again after one that leaves the menu open.</param>
    public QuickMenuWindow(Func<IReadOnlyList<QuickMenuEntry>> build, QuickMenuSettings hotkey, PixelRect gameBounds)
    {
        _build = build;
        _hotkey = hotkey;
        _gameBounds = gameBounds;
        Title = "MapleOverlay menu";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Width = 300;
        SizeToContent = SizeToContent.Height;
        Background = Back;
        Foreground = Fore;
        Content = BuildContent();
        PreviewKeyDown += OnKey;
        Deactivated += (_, _) => Dispatcher.BeginInvoke(CloseOnce);
    }

    public void Open()
    {
        _game = GetForegroundWindow(); // the hotkey is only held while the game is in front
        // Hidden until it is in place: shown first, it would flash where Windows put it, away from the game.
        Cloak(new WindowInteropHelper(this).EnsureHandle(), true);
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
        // Raised again for every redraw: only the first one places the menu and picks where the selection starts.
        if (_placed)
        {
            return;
        }
        _placed = true;
        CenterOverGame();
        Cloak(new WindowInteropHelper(this).Handle, false);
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
        if (entry.KeepsOpen)
        {
            var at = _rows.FindIndex(r => r.Entry == entry);
            entry.Run();
            Content = BuildContent();
            UpdateLayout();
            _rows[Math.Clamp(at, 0, _rows.Count - 1)].Button.Focus();
        }
        else if (entry.ReturnsToGame)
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
        _rows.Clear();
        var panel = new StackPanel { Margin = new Thickness(10) };
        foreach (var group in _build().GroupBy(x => x.Group))
        {
            if (group.Key.Length > 0)
            {
                panel.Children.Add(new TextBlock { Text = group.Key, Foreground = Muted, FontSize = 11, Margin = new Thickness(4, 8, 0, 3) });
            }
            foreach (var entry in group)
            {
                var button = Row(entry);
                button.Click += (_, _) => Pick(entry);
                button.GotKeyboardFocus += (_, _) =>
                {
                    button.Background = Soft;
                    button.BorderBrush = Accent;
                };
                button.LostKeyboardFocus += (_, _) =>
                {
                    button.Background = Brushes.Transparent;
                    button.BorderBrush = Brushes.Transparent;
                };
                _rows.Add((entry, button));
                panel.Children.Add(button);
            }
        }
        panel.Children.Add(new TextBlock
        {
            Text = $"↑ ↓ and Enter to pick. Esc or {_hotkey.Describe()} closes.",
            Foreground = Muted, FontSize = 11, Margin = new Thickness(4, 10, 0, 0), TextWrapping = TextWrapping.Wrap,
        });
        return new Border { BorderBrush = Line, BorderThickness = new Thickness(1), Child = panel };
    }

    private static Button Row(QuickMenuEntry entry)
    {
        var row = new DockPanel();
        var shortcut = new TextBlock { Text = entry.Shortcut?.ToString() ?? "", Width = 18, Foreground = Muted };
        DockPanel.SetDock(shortcut, Dock.Left);
        row.Children.Add(shortcut);
        var state = entry.IsSwitch ? Switch(entry.IsChecked) : new TextBlock
        {
            Text = entry.IsChecked ? "✓" : "",
            Width = 26,
            TextAlignment = TextAlignment.Right,
            Foreground = Accent,
        };
        DockPanel.SetDock(state, Dock.Right);
        row.Children.Add(state);
        row.Children.Add(new TextBlock
        {
            Text = entry.Text,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Foreground = entry.IsWarning ? Warn : Fore,
        });
        return new Button
        {
            Content = row,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(6, 4, 6, 4),
            Margin = new Thickness(0, 1, 0, 1),
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent,
            Foreground = Fore,
            Template = RowTemplate(),
        };
    }

    // A flat row: the default button chrome paints over the dark background on hover and focus.
    private static ControlTemplate RowTemplate()
    {
        var box = new FrameworkElementFactory(typeof(Border));
        box.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
        box.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        foreach (var property in new[] { Border.BackgroundProperty, Border.BorderBrushProperty, Border.PaddingProperty })
        {
            box.SetBinding(property, new System.Windows.Data.Binding(property.Name)
            {
                RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent,
            });
        }
        box.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        return new ControlTemplate(typeof(Button)) { VisualTree = box };
    }

    private static FrameworkElement Switch(bool on)
    {
        var grid = new Grid { Width = 26, Height = 14, VerticalAlignment = VerticalAlignment.Center };
        grid.Children.Add(new Border { CornerRadius = new CornerRadius(7), Background = on ? Accent : Off });
        grid.Children.Add(new System.Windows.Shapes.Ellipse
        {
            Width = 10,
            Height = 10,
            Margin = new Thickness(2),
            Fill = Brushes.White,
            HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left,
        });
        return grid;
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

    private static void Cloak(IntPtr window, bool cloaked)
    {
        var value = cloaked ? 1 : 0;
        _ = DwmSetWindowAttribute(window, 13 /* DWMWA_CLOAK */, ref value, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
}
