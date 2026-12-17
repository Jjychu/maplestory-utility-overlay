using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using MapleOverlay.App.Overlay;

namespace MapleOverlay.App.QuickMenu;

/// <summary>
/// The menu the hotkey opens, centred over the game: characters on the left (scrolling when there are many), everything
/// else on the right. It takes keyboard focus so arrows, Enter and numbers work, and hands focus back to the game when
/// done. Esc, the hotkey again or clicking elsewhere closes it.
/// </summary>
internal sealed class QuickMenuWindow : Window
{
    private readonly Func<IReadOnlyList<QuickMenuEntry>> _build;
    private readonly QuickMenuSettings _hotkey;
    private readonly PixelRect _gameBounds;
    private readonly List<(QuickMenuEntry Entry, Button Button)> _rows = [];
    // The button last selected in each column, so ← → goes back to it.
    private readonly int?[] _last = new int?[2];
    private IntPtr _game;
    private bool _closing;
    private readonly ArrowHold _hold = new();
    private readonly DispatcherTimer _holdTimer = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(10) };
    private bool _placed;
    private long _openedAt;

    // Keys pressed this soon after opening were meant for the game (the player was still mashing a skill).
    private const int ShortcutDelayMs = 250;

    // Drawn over the game, so dark on every look; the MapleStory looks use their frame colours and the teal of a selected tab.
    private static bool Maple => Theme.AppTheme.Kind != Theme.ThemeKind.Dark;
    private static Brush Back => Maple ? MapleBack : DarkBack;
    private static readonly Brush DarkBack = Frozen(0x17, 0x19, 0x1E);
    private static readonly Brush MapleBack = Frozen(0x2E, 0x30, 0x33);
    private static readonly Brush Fore = Frozen(0xE8, 0xE9, 0xEC);
    private static readonly Brush Muted = Frozen(0xA2, 0xA8, 0xB5);
    private static Brush Line => Maple ? MapleLine : DarkLine;
    private static readonly Brush DarkLine = Frozen(0x34, 0x38, 0x42);
    private static readonly Brush MapleLine = Frozen(0x5E, 0x61, 0x66);
    private static Brush Accent => Theme.AccentColor.Brush;
    private static Brush Soft => Maple ? MapleSelected : Theme.AccentColor.SoftBrush;
    private static Brush SelectedLine => Maple ? MapleSelectedLine : Accent;
    private static readonly Brush MapleSelected = Frozen(0x1D, 0x73, 0x87);
    private static readonly Brush MapleSelectedLine = Frozen(0x6C, 0xCA, 0xDC);
    private static readonly Brush Warn = Frozen(0xF2, 0xB5, 0x3C);
    private static Brush Off => Maple ? MapleOff : DarkOff;
    private static readonly Brush DarkOff = Frozen(0x4A, 0x4F, 0x5B);
    private static readonly Brush MapleOff = Frozen(0x5C, 0x60, 0x67);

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
        Width = 500;
        SizeToContent = SizeToContent.Height;
        Background = Back;
        Foreground = Fore;
        Content = BuildContent();
        PreviewKeyDown += OnKey;
        PreviewKeyUp += (_, e) =>
        {
            _hold.Release(e.Key == Key.System ? e.SystemKey : e.Key);
            if (_hold.Held is null)
            {
                _holdTimer.Stop();
            }
        };
        _holdTimer.Tick += (_, _) => MoveHeld();
        Closed += (_, _) => _holdTimer.Stop();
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
        Select(_rows.OrderByDescending(r => r.Entry.IsChecked && ColumnOf(r.Entry) == 0).First().Button);
    }

    private static int ColumnOf(QuickMenuEntry entry) => entry.Group == QuickMenuContents.Characters ? 0 : 1;

    private static void Select(Button button)
    {
        button.Focus();
        button.BringIntoView(); // the character list scrolls
    }

    private List<(QuickMenuEntry Entry, Button Button)> Column(int column) =>
        _rows.Where(r => ColumnOf(r.Entry) == column).ToList();

    private void Arrow(Key key)
    {
        var focused = _rows.FirstOrDefault(r => r.Button.IsKeyboardFocused);
        var column = focused.Entry is null ? 0 : ColumnOf(focused.Entry);
        if (key is Key.Left or Key.Right)
        {
            var to = key == Key.Left ? 0 : 1;
            if (to == column)
            {
                return;
            }
            var other = Column(to);
            var active = Math.Max(0, other.FindIndex(r => r.Entry.IsChecked && to == 0));
            Select(other[Math.Clamp(_last[to] ?? active, 0, other.Count - 1)].Button);
            return;
        }
        var rows = Column(column);
        var from = rows.FindIndex(r => r.Button == focused.Button);
        Select(rows[Move(from, key == Key.Down ? 1 : -1, rows.Count)].Button);
    }

    /// <summary>The row <paramref name="step"/> away from <paramref name="index"/>, wrapping round the ends.</summary>
    internal static int Move(int index, int step, int count) =>
        index < 0 ? (step > 0 ? 0 : count - 1) : (index + step + count) % count;

    private void MoveHeld()
    {
        // Not Keyboard.IsKeyDown (see ArrowHold). A release can only be missed with focus gone, which closes the menu.
        if (_closing || _hold.Held is null)
        {
            _holdTimer.Stop();
            return;
        }
        if (_hold.Due(Environment.TickCount64) is { } key)
        {
            Arrow(key);
        }
    }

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
            Select(_rows[Math.Clamp(at, 0, _rows.Count - 1)].Button);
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

    // A feature's settings page, from S or the row's gear button.
    private void OpenSettings(QuickMenuEntry entry)
    {
        if (!_closing && entry.OpenSettings is { } open)
        {
            open(); // while we are still in front, so the window can take focus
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
            // Only a held arrow moves, at the menu's own pace; anything else held, such as an attack key held since
            // before the menu opened, stays ignored.
            e.Handled = true;
            if (_hold.Repeat(key, Environment.TickCount64) is { } arrow)
            {
                Arrow(arrow);
            }
            return;
        }
        if (key == Key.Escape
            || (KeyInterop.VirtualKeyFromKey(key) == _hotkey.VirtualKey && Keyboard.Modifiers == _hotkey.Modifiers))
        {
            e.Handled = true;
            ReturnToGame();
            return;
        }
        if (key is Key.Up or Key.Down or Key.Left or Key.Right)
        {
            e.Handled = true;
            _hold.Press(key, Environment.TickCount64);
            _holdTimer.Start();
            Arrow(key);
            return;
        }
        if (key == Key.S && Keyboard.Modifiers == ModifierKeys.None)
        {
            e.Handled = true;
            var focused = _rows.FirstOrDefault(r => r.Button.IsKeyboardFocused);
            if (Environment.TickCount64 - _openedAt >= ShortcutDelayMs && focused.Entry is { } feature)
            {
                OpenSettings(feature);
            }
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
        var entries = _build();

        var characters = new StackPanel();
        foreach (var entry in entries.Where(x => ColumnOf(x) == 0))
        {
            characters.Children.Add(AddRow(entry));
        }
        var others = new StackPanel { Margin = new Thickness(8, 0, 0, 0) };
        foreach (var group in entries.Where(x => ColumnOf(x) == 1).GroupBy(x => x.Group))
        {
            if (group.Key.Length > 0)
            {
                others.Children.Add(Header(group.Key));
            }
            foreach (var entry in group)
            {
                others.Children.Add(AddRow(entry));
            }
        }

        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        var right = new Border { BorderBrush = Line, BorderThickness = new Thickness(1, 0, 0, 0), Child = others };
        Grid.SetColumn(right, 1);
        columns.Children.Add(CharacterColumn(characters, others));
        columns.Children.Add(right);

        var panel = new StackPanel { Margin = new Thickness(10) };
        panel.Children.Add(columns);
        panel.Children.Add(new TextBlock
        {
            Text = $"← → column, ↑ ↓ move, Enter picks, S or the gear opens a feature's settings. Esc or {_hotkey.Describe()} closes.",
            Foreground = Muted, FontSize = 11, Margin = new Thickness(4, 10, 0, 0), TextWrapping = TextWrapping.Wrap,
        });
        return new Border { BorderBrush = Line, BorderThickness = new Thickness(1), Child = panel };
    }

    // As tall as the other column at most, so more characters never make the menu grow; then it scrolls.
    private static FrameworkElement CharacterColumn(StackPanel characters, FrameworkElement others)
    {
        var unlimited = new Size(double.PositiveInfinity, double.PositiveInfinity);
        others.Measure(unlimited);
        characters.Measure(unlimited);
        var header = Header(QuickMenuContents.Characters);
        header.Measure(unlimited);
        var rowHeight = characters.DesiredSize.Height / Math.Max(1, characters.Children.Count);
        var room = others.DesiredSize.Height - header.DesiredSize.Height;

        var column = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
        var top = new DockPanel();
        var above = MoreText();
        DockPanel.SetDock(above, Dock.Right);
        top.Children.Add(above);
        top.Children.Add(header);
        column.Children.Add(top);

        var list = new ScrollViewer
        {
            Content = characters,
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
            Focusable = false,
        };
        column.Children.Add(list);

        if (characters.DesiredSize.Height > room + 0.5)
        {
            var below = MoreText();
            below.Measure(unlimited);
            // Whole rows only, leaving a line for the count of the ones below.
            list.MaxHeight = Math.Max(1, Math.Floor((room - below.DesiredSize.Height) / rowHeight)) * rowHeight;
            column.Children.Add(below);
            list.ScrollChanged += (_, e) =>
            {
                Count(above, "▲", e.VerticalOffset / rowHeight);
                Count(below, "▼", (e.ExtentHeight - e.ViewportHeight - e.VerticalOffset) / rowHeight);
            };
        }
        return column;

        static void Count(TextBlock text, string arrow, double rows)
        {
            var hidden = (int)Math.Round(rows);
            text.Text = hidden > 0 ? $"{arrow} {hidden} more" : " ";
        }
    }

    private static TextBlock MoreText() => new()
    {
        Text = " ", Foreground = Muted, FontSize = 11, Margin = new Thickness(4, 8, 6, 3),
    };

    private static TextBlock Header(string text) =>
        new() { Text = text, Foreground = Muted, FontSize = 11, Margin = new Thickness(4, 8, 0, 3) };

    private Button AddRow(QuickMenuEntry entry)
    {
        var button = Row(entry, () => OpenSettings(entry));
        var column = ColumnOf(entry);
        var index = _rows.Count(r => ColumnOf(r.Entry) == column);
        button.Click += (_, _) => Pick(entry);
        button.GotKeyboardFocus += (_, _) =>
        {
            _last[column] = index;
            button.Background = Soft;
            button.BorderBrush = SelectedLine;
        };
        button.LostKeyboardFocus += (_, _) =>
        {
            button.Background = Brushes.Transparent;
            button.BorderBrush = Brushes.Transparent;
        };
        _rows.Add((entry, button));
        return button;
    }

    private static Button Row(QuickMenuEntry entry, Action openSettings)
    {
        var row = new DockPanel();
        var shortcut = new TextBlock { Text = entry.Shortcut?.ToString() ?? "", Width = 18, Foreground = Muted };
        DockPanel.SetDock(shortcut, Dock.Left);
        row.Children.Add(shortcut);
        var state = entry.IsSwitch ? Switch(entry.IsChecked) : new TextBlock
        {
            Text = entry.IsChecked ? "Active" : "",
            Margin = new Thickness(8, 0, 0, 0),
            MinWidth = 26,
            TextAlignment = TextAlignment.Right,
            Foreground = Accent,
        };
        DockPanel.SetDock(state, Dock.Right);
        row.Children.Add(state);
        if (entry.OpenSettings is not null)
        {
            var gear = SettingsButton(openSettings);
            DockPanel.SetDock(gear, Dock.Right);
            row.Children.Add(gear);
        }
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

    // The gear beside a feature's switch: opens its settings page, like S. Not focusable, so the arrows skip it; its click
    // is handled here so the row under it doesn't toggle the feature too.
    private static Button SettingsButton(Action open)
    {
        var glyph = new TextBlock
        {
            Text = "\u2699",
            FontFamily = new FontFamily("Segoe UI Symbol"),
            FontSize = 14,
            Foreground = Muted,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var button = new Button
        {
            Content = glyph,
            Focusable = false,
            Padding = new Thickness(5, 0, 5, 0),
            Margin = new Thickness(4, -2, 4, -2),
            VerticalAlignment = VerticalAlignment.Center,
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent,
            Cursor = Cursors.Hand,
            ToolTip = "Open settings (S)",
            Template = RowTemplate(),
        };
        button.MouseEnter += (_, _) =>
        {
            glyph.Foreground = Fore;
            button.BorderBrush = Line;
        };
        button.MouseLeave += (_, _) =>
        {
            glyph.Foreground = Muted;
            button.BorderBrush = Brushes.Transparent;
        };
        button.Click += (_, e) =>
        {
            e.Handled = true;
            open();
        };
        return button;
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
