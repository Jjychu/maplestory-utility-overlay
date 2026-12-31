using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using MapleOverlay.App.Overlay;
using MapleOverlay.Core;

namespace MapleOverlay.App.QuickMenu;

/// <summary>
/// The menu the hotkey opens, centred over the game: the active character and the Detection switch along the top,
/// characters on the left (scrolling when there are many), the features and the buttons on the right. It takes keyboard focus so arrows, Enter and numbers work, and hands focus back to the game when
/// done. Esc, the hotkey again or clicking elsewhere closes it.
/// </summary>
internal sealed class QuickMenuWindow : Window
{
    private readonly Func<IReadOnlyList<QuickMenuEntry>> _build;
    private readonly QuickMenuSettings _hotkey;
    private readonly Func<QuickMenuHeader>? _header;
    private readonly Func<FeatureStatus?>? _featureStatus;
    private TextBlock? _headerName;
    private TextBlock? _headerPresets;
    private StatusLine? _statusLine;
    // While the menu is open: the line's time and boss HP move on.
    private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    // The arrows' lines on the right side, by index into Column(1), and the column ↑ ↓ keep to.
    private IReadOnlyList<int[]> _lines = [];
    private int _lineColumn;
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
    // The presets of one character, to the left of its row. The menu keeps keyboard focus; the flyout's highlighted row
    // is drawn by hand, so ← steps into it and → back out.
    // Placed by hand (Custom): with Windows' right-handed menu setting, PlacementMode.Left opens on the right.
    private readonly System.Windows.Controls.Primitives.Popup _flyout = new()
    {
        Placement = System.Windows.Controls.Primitives.PlacementMode.Custom,
        AllowsTransparency = true,
        StaysOpen = true,
        Focusable = false,
    };
    private QuickMenuEntry? _flyoutOwner;
    private readonly List<(Button Button, PresetGroup Group, int Index)> _flyoutRows = [];
    private double _flyoutTop; // the flyout's top, relative to the menu's top, in device-independent pixels
    private int _flyoutIndex = -1; // the row picked by the keyboard; -1 while the keyboard is in the menu itself

    // Keys pressed this soon after opening were meant for the game (the player was still mashing a skill).
    private const int ShortcutDelayMs = 250;

    // Drawn over the game, so it follows the UI theme but never glares: the Light theme uses a soft grey that is not
    // lighter than mid-grey, with dark text. Dark and Warm use the theme's own page colours.
    private static bool Light => Theme.AppTheme.IsLight;
    private static Color Palette(string key) => Theme.AppTheme.Palette(Theme.AppTheme.Kind)[key];
    private static Brush Back => Light ? Frozen(0x80, 0x80, 0x89) : Frozen(Palette("Theme.Bg"));
    private static Brush Fore => Light ? Frozen(0x10, 0x10, 0x13) : Frozen(Palette("Theme.Text"));
    private static Brush Muted => Light ? Frozen(0x1F, 0x1F, 0x24) : Frozen(Palette("Theme.Muted"));
    private static Brush Line => Light ? Frozen(0x66, 0x66, 0x6F) : Frozen(Palette("Theme.Line"));
    private static Brush Accent => Light ? Frozen(Mix(Theme.AccentColor.Color, Colors.Black, 0.45)) : Theme.AccentColor.Brush;
    private static Brush Soft => Frozen(Mix(((SolidColorBrush)Back).Color, Theme.AccentColor.Color, Light ? 0.4 : 0.14));
    private static Brush SelectedLine => Light ? Frozen(Mix(Theme.AccentColor.Color, Colors.Black, 0.3)) : Theme.AccentColor.Brush;
    // Yellow and the plain highlight colour can't be read on Light's grey: both are nearly black there.
    private static Brush Warn => Light ? Frozen(0x26, 0x16, 0x00) : Frozen(Palette("Theme.Warn"));
    private static Brush ActiveText => Light ? Frozen(Mix(Theme.AccentColor.Color, Colors.Black, 0.85)) : Theme.AccentColor.Brush;
    private static Brush Recording => Light ? Frozen(0x56, 0x0C, 0x08) : Frozen(Palette("Theme.DangerText"));
    private static Brush Off => Light ? Frozen(0x5A, 0x5A, 0x63) : Frozen(Palette("Theme.Control"));

    private static Color Mix(Color from, Color to, double share) => Color.FromRgb(
        (byte)Math.Round(from.R + ((to.R - from.R) * share)),
        (byte)Math.Round(from.G + ((to.G - from.G) * share)),
        (byte)Math.Round(from.B + ((to.B - from.B) * share)));

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static SolidColorBrush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    /// <param name="build">The entries, built again after one that leaves the menu open.</param>
    /// <param name="header">The top line, read again when the menu is redrawn or a preset changes.</param>
    /// <param name="featureStatus">The line under the features, read again twice a second; null for no line.</param>
    public QuickMenuWindow(
        Func<IReadOnlyList<QuickMenuEntry>> build, QuickMenuSettings hotkey, PixelRect gameBounds,
        Func<QuickMenuHeader>? header = null, Func<FeatureStatus?>? featureStatus = null)
    {
        _build = build;
        _header = header;
        _featureStatus = featureStatus;
        _hotkey = hotkey;
        _gameBounds = gameBounds;
        Title = "MapleOverlay Menu";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Width = 620;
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
        _statusTimer.Tick += (_, _) => UpdateStatusLine();
        Closed += (_, _) =>
        {
            _holdTimer.Stop();
            _statusTimer.Stop();
            _flyout.IsOpen = false;
        };
        LocationChanged += (_, _) => PlaceFlyout();
        _flyout.CustomPopupPlacementCallback = (popup, target, _) =>
        {
            // The sizes come in device pixels; the offsets were worked out in device-independent ones.
            var scale = Content is FrameworkElement root && root.ActualWidth > 0 ? target.Width / root.ActualWidth : 1;
            return [new System.Windows.Controls.Primitives.CustomPopupPlacement(
                new Point(-popup.Width - 4 * scale, _flyoutTop * scale),
                System.Windows.Controls.Primitives.PopupPrimaryAxis.None)];
        };
        Deactivated += (_, _) => Dispatcher.BeginInvoke(CloseOnce);
    }

    public void Open()
    {
        _game = GetForegroundWindow(); // the hotkey is only held while the game is in front
        // Hidden until it is in place: shown first, it would flash where Windows put it, away from the game.
        Cloak(new WindowInteropHelper(this).EnsureHandle(), true);
        _openedAt = Environment.TickCount64;
        _pointer.Rest(PointerNow()); // wherever the pointer is when the menu appears is ignored until it moves
        Show();
        Activate();
        _statusTimer.Start();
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
        _pointer.Rest(PointerNow()); // the menu has moved under the pointer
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
        if (_flyoutIndex >= 0)
        {
            if (key is Key.Up or Key.Down)
            {
                HighlightPreset(Move(_flyoutIndex, key == Key.Down ? 1 : -1, _flyoutRows.Count));
            }
            else if (key == Key.Right)
            {
                HighlightPreset(-1);
            }
            return;
        }
        var focused = _rows.FirstOrDefault(r => r.Button.IsKeyboardFocused);
        if (key == Key.Left && focused.Entry is { Presets.Count: > 0 } && ColumnOf(focused.Entry) == 0)
        {
            ShowFlyout(focused.Entry, focused.Button);
            HighlightPreset(Math.Max(0, _flyoutRows.FindIndex(r => r.Index == r.Group.Active)));
            return;
        }
        var column = focused.Entry is null ? 0 : ColumnOf(focused.Entry);
        var rows = Column(column);
        var from = rows.FindIndex(r => r.Button == focused.Button);
        if (key is Key.Up or Key.Down)
        {
            var step = key == Key.Down ? 1 : -1;
            Select(rows[column == 0 || from < 0
                ? Move(from, step, rows.Count)
                : QuickMenuLines.Vertical(_lines, from, step, _lineColumn)].Button);
        }
        else if (column == 0)
        {
            if (key == Key.Right)
            {
                var right = Column(1);
                var feature = Math.Max(0, right.FindIndex(r => r.Entry.Group == QuickMenuContents.Features));
                Select(right[Math.Clamp(_last[1] ?? feature, 0, right.Count - 1)].Button);
            }
        }
        else if (QuickMenuLines.Horizontal(_lines, from, key == Key.Right ? 1 : -1) is { } beside)
        {
            Select(rows[beside].Button);
        }
        else if (key == Key.Left && Column(0) is { Count: > 0 } characters)
        {
            var active = Math.Max(0, characters.FindIndex(r => r.Entry.IsChecked));
            Select(characters[Math.Clamp(_last[0] ?? active, 0, characters.Count - 1)].Button);
        }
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
            Rebuild(at);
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

    private void Rebuild(int at)
    {
        // Left open: the row focused next fills it again, or hides it if that row has no presets.
        _flyoutOwner = null;
        _flyoutIndex = -1;
        Content = BuildContent();
        UpdateLayout();
        _pointer.Rest(PointerNow()); // the rows are new under a pointer that didn't move
        Select(_rows[Math.Clamp(at, 0, _rows.Count - 1)].Button);
    }

    // A preset in the flyout: switches to its character too. The menu stays open, so the skill and the summon preset
    // can both be changed. The flyout is updated in place rather than closed and opened again (which flickers), and the
    // menu is redrawn only when the character changed, which is all it shows.
    private void PickPreset(int row)
    {
        if (_closing || _flyoutOwner is not { } character || row < 0 || row >= _flyoutRows.Count)
        {
            return;
        }
        var keyboard = _flyoutIndex >= 0;
        var (_, group, index) = _flyoutRows[row];
        var place = _rows.Where(r => ColumnOf(r.Entry) == 0).ToList().FindIndex(r => r.Entry == character);
        group.Select(index);
        IReadOnlyList<PresetGroup> groups;
        if (character.IsChecked)
        {
            // Read again from the settings, so every feature's mark is what is really in use.
            groups = _build().Where(e => ColumnOf(e) == 0).ElementAtOrDefault(place)?.Presets ?? [];
        }
        else
        {
            // The character changed: only the characters' "Active" marks move, in place. Redrawing the menu flickers.
            var fresh = _build().Where(e => ColumnOf(e) == 0).ToList();
            var at = 0;
            for (var i = 0; i < _rows.Count; i++)
            {
                if (ColumnOf(_rows[i].Entry) != 0 || at >= fresh.Count)
                {
                    continue;
                }
                var (_, button) = _rows[i];
                _rows[i] = (fresh[at], button);
                if (button.Tag is RowText { Mark: { } mark })
                {
                    mark.Text = fresh[at].IsChecked ? "Active" : "";
                }
                at++;
            }
            var owner = _rows.FirstOrDefault(r => ColumnOf(r.Entry) == 0 && r.Button == (Button?)_flyout.Tag);
            _flyoutOwner = owner.Entry;
            groups = owner.Entry?.Presets ?? [];
        }
        UpdateFlyout(groups);
        UpdateHeader();
        if (keyboard)
        {
            HighlightPreset(Math.Min(row, _flyoutRows.Count - 1));
        }
    }

    // Changes the open flyout's names and marks in place when it has the same rows: swapping the contents of the
    // see-through popup window can show a frame of garbage, and closing and opening it flickers.
    private void UpdateFlyout(IReadOnlyList<PresetGroup> groups)
    {
        var shape = groups.SelectMany(g => g.Names.Select((_, i) => (g.Title, i))).ToList();
        if (_flyout.Child is null || shape.Count != _flyoutRows.Count
            || !shape.Select(x => x.Title).SequenceEqual(_flyoutRows.Select(r => r.Group.Title)))
        {
            FillFlyout(groups);
            return;
        }
        var at = 0;
        foreach (var group in groups)
        {
            for (var i = 0; i < group.Names.Count; i++, at++)
            {
                var button = _flyoutRows[at].Button;
                _flyoutRows[at] = (button, group, i);
                if (button.Tag is RowText text)
                {
                    text.Name.Text = group.Names[i];
                    if (text.Mark is { } mark)
                    {
                        mark.Text = i == group.Active ? "Active" : "";
                    }
                }
            }
        }
        _flyoutIndex = -1;
        HighlightPreset(-1);
        PlaceFlyout();
    }

    // Swaps the open flyout's rows for new ones.
    private void FillFlyout(IReadOnlyList<PresetGroup> groups)
    {
        _flyoutRows.Clear();
        _flyoutIndex = -1;
        var buttons = new List<(Button, PresetGroup, int)>();
        _flyout.Child = Flyout(groups, PickPreset, row =>
        {
            // A row redrawn under a still pointer raises MouseEnter too: only a pointer that moved since the last key counts.
            if (_pointer.Moved(PointerNow()))
            {
                HighlightPreset(row);
            }
        }, buttons);
        _flyoutRows.AddRange(buttons);
        PlaceFlyout();
    }

    private void ShowFlyout(QuickMenuEntry character, Button row)
    {
        if (character.Presets.Count == 0)
        {
            HideFlyout();
            return;
        }
        // Again once the list has scrolled the row into view.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, PlaceFlyout);
        if (_flyoutOwner == character && _flyout.IsOpen)
        {
            return;
        }
        _flyoutOwner = character;
        _flyout.PlacementTarget = (UIElement)Content;
        _flyout.Tag = row;
        UpdateFlyout(character.Presets); // in place when moving between characters, so it doesn't flicker
        _flyout.IsOpen = true;
    }

    // Just outside the menu's left edge, its first preset level with the character's row, like a submenu.
    private void PlaceFlyout()
    {
        if (_flyout.Tag is Button row && Content is UIElement root && row.IsDescendantOf(root)
            && _flyout.Child is FrameworkElement panel && _flyoutRows.Count > 0)
        {
            panel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            panel.Arrange(new Rect(panel.DesiredSize));
            var top = row.TranslatePoint(new Point(0, 0), root).Y
                - _flyoutRows[0].Button.TranslatePoint(new Point(0, 0), panel).Y;
            var moved = Math.Abs(top - _flyoutTop) > 0.1;
            _flyoutTop = top;
            if (_flyout.IsOpen && moved)
            {
                _flyout.HorizontalOffset = _flyout.HorizontalOffset == 0 ? 0.01 : 0; // makes an open popup place itself again
            }
        }
    }

    private void HideFlyout()
    {
        _flyout.IsOpen = false;
        _flyout.Child = null;
        _flyoutOwner = null;
        _flyoutRows.Clear();
        _flyoutIndex = -1;
    }

    private void HighlightPreset(int index)
    {
        _flyoutIndex = index;
        for (var i = 0; i < _flyoutRows.Count; i++)
        {
            _flyoutRows[i].Button.Background = i == index ? Soft : Brushes.Transparent;
            _flyoutRows[i].Button.BorderBrush = i == index ? SelectedLine : Brushes.Transparent;
        }
    }

    /// <summary>
    /// The flyout's panel: per feature, a heading and one row per preset, "Active" beside the one the character uses.
    /// <paramref name="pick"/> and <paramref name="hover"/> get the row's place in <paramref name="rows"/>.
    /// </summary>
    internal static FrameworkElement Flyout(
        IReadOnlyList<PresetGroup> groups, Action<int> pick, Action<int> hover, List<(Button, PresetGroup, int)> rows)
    {
        var list = new StackPanel { Margin = new Thickness(6, 0, 6, 6) };
        foreach (var group in groups)
        {
            list.Children.Add(Header(group.Title));
            for (var i = 0; i < group.Names.Count; i++)
            {
                var row = rows.Count;
                var button = Row(
                    new QuickMenuEntry(group.Title, group.Names[i], null, () => { }, i == group.Active),
                    () => { }, gutter: false);
                button.Focusable = false;
                button.Click += (_, _) => pick(row);
                button.MouseEnter += (_, _) => hover(row);
                rows.Add((button, group, i));
                list.Children.Add(button);
            }
        }
        return new Border
        {
            Background = Back,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            MinWidth = 150,
            MaxWidth = 220,
            Child = list,
        };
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

    private readonly PointerRest _pointer = new();

    // The system's cursor position, not WPF's: while a popup opens or is redrawn under the pointer, Mouse.GetPosition can
    // report something else for a moment, which would read as the pointer having moved.
    private static Point PointerNow() => GetCursorPos(out var p) ? new Point(p.X, p.Y) : default;

    [StructLayout(LayoutKind.Sequential)]
    private struct CursorPoint
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out CursorPoint point);

    private void OnKey(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        _pointer.Rest(PointerNow()); // wherever the pointer is now is ignored until it moves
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
        var typed = ShortcutOf(key, Keyboard.Modifiers);
        if (!picks && typed is null)
        {
            return;
        }
        e.Handled = true;
        if (Environment.TickCount64 - _openedAt < ShortcutDelayMs)
        {
            return;
        }
        if (picks && _flyoutIndex >= 0)
        {
            PickPreset(_flyoutIndex);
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

    /// <summary>The <see cref="QuickMenuEntry.Shortcut"/> a key stands for; null for none. A letter counts only on its own.</summary>
    internal static char? ShortcutOf(Key key, ModifierKeys modifiers) => key switch
    {
        >= Key.D1 and <= Key.D9 => (char)('1' + (key - Key.D1)),
        >= Key.NumPad1 and <= Key.NumPad9 => (char)('1' + (key - Key.NumPad1)),
        Key.D when modifiers == ModifierKeys.None => QuickMenuContents.DetectShortcut,
        Key.R when modifiers == ModifierKeys.None => QuickMenuContents.RecordShortcut,
        Key.G when modifiers == ModifierKeys.None => QuickMenuContents.LastGraphShortcut,
        _ => null,
    };

    private void UpdateHeader()
    {
        if (_header?.Invoke() is { } header && _headerName is not null && _headerPresets is not null)
        {
            _headerName.Text = header.Name;
            _headerPresets.Text = header.Presets;
        }
    }

    // In place: a redraw would move the selection and flicker. The line comes and goes only with its feature's switch,
    // which redraws the menu itself.
    internal void UpdateStatusLine()
    {
        if (_statusLine is { } line && _featureStatus?.Invoke() is { } status)
        {
            line.Show(status);
        }
    }

    private UIElement BuildContent()
    {
        _rows.Clear();
        var entries = _build();

        var top = HeaderLine(entries.Where(x => x.Group == QuickMenuContents.Watching));
        var characters = new StackPanel();
        foreach (var entry in entries.Where(x => ColumnOf(x) == 0))
        {
            characters.Children.Add(AddRow(entry));
        }

        var others = new StackPanel { Margin = new Thickness(ColumnGap, 0, -ColumnGap, 0) };
        others.Children.Add(Header(QuickMenuContents.Features));
        others.Children.Add(InTwos(entries.Where(x => x.Group == QuickMenuContents.Features)));
        _statusLine = null;
        if (_featureStatus?.Invoke() is { } status)
        {
            _statusLine = new StatusLine();
            _statusLine.Show(status);
            others.Children.Add(_statusLine);
        }
        // Switches act on the spot, these open something: a stronger line between them than the headings give.
        others.Children.Add(new Border { Height = 1, Background = Muted, Opacity = 0.55, Margin = new Thickness(0, 12, ColumnGap, 6) });
        others.Children.Add(InTwos(entries.Where(x => x.Group == QuickMenuContents.Open)));
        _lines = QuickMenuLines.Of(Column(1).Select(r => r.Entry.Group).ToList());

        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        var right = new Border { BorderBrush = Line, BorderThickness = new Thickness(1, 0, 0, 0), Child = others };
        Grid.SetColumn(right, 1);
        columns.Children.Add(CharacterColumn(characters, others));
        columns.Children.Add(right);

        var panel = new StackPanel { Margin = new Thickness(10) };
        panel.Children.Add(top);
        panel.Children.Add(new Border { Height = 1, Background = Line, Margin = new Thickness(0, 6, 0, 2) });
        panel.Children.Add(columns);
        panel.Children.Add(new Border { Height = 1, Background = Line, Margin = new Thickness(0, 10, 0, 6) });
        panel.Children.Add(KeyHints());
        return new Border { BorderBrush = Line, BorderThickness = new Thickness(1), Child = panel };
    }

    // The active character and its presets, and Detection's switch at the right.
    private DockPanel HeaderLine(IEnumerable<QuickMenuEntry> switches)
    {
        var header = _header?.Invoke();
        var line = new DockPanel();
        foreach (var entry in switches)
        {
            // No gear, to keep the line quiet: S opens its page.
            var text = entry with { Text = header?.State ?? entry.Text, OpenSettings = null };
            var button = AddRow(entry, text);
            button.ToolTip = "Detection";
            System.Windows.Automation.AutomationProperties.SetName(button, entry.Text);
            DockPanel.SetDock(button, Dock.Right);
            line.Children.Add(button);
        }
        _headerName = new TextBlock
        {
            Foreground = Fore, FontSize = 15, FontWeight = FontWeights.SemiBold, MaxWidth = 220,
            TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 12, 0),
        };
        _headerPresets = new TextBlock
        {
            Foreground = Muted, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
        };
        line.Children.Add(_headerName);
        line.Children.Add(_headerPresets);
        UpdateHeader();
        return line;
    }

    private UniformGrid InTwos(IEnumerable<QuickMenuEntry> entries)
    {
        var grid = new UniformGrid { Columns = QuickMenuLines.PerLine };
        foreach (var entry in entries)
        {
            grid.Children.Add(AddRow(entry));
        }
        return grid;
    }

    private static WrapPanel KeyHints()
    {
        var hints = new WrapPanel { Margin = new Thickness(4, 0, 0, 0) };
        foreach (var (keys, what) in new (string[], string)[]
        {
            (["↑", "↓", "←", "→"], "move"),
            (["Enter"], "pick"),
            (["1-9"], "character"),
            (["S"], "settings"),
            (["Esc"], "close"),
        })
        {
            var hint = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 1, 14, 1) };
            foreach (var key in keys)
            {
                hint.Children.Add(KeyCap(key));
            }
            hint.Children.Add(new TextBlock { Text = what, Foreground = Muted, FontSize = 11, VerticalAlignment = VerticalAlignment.Center });
            hints.Children.Add(hint);
        }
        return hints;
    }

    private static Border KeyCap(string key) => new()
    {
        BorderBrush = Light ? Muted : Line,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(3),
        Padding = new Thickness(4, 0, 4, 0),
        Margin = new Thickness(0, 0, 4, 0),
        VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock { Text = key, Foreground = Fore, FontSize = 11 },
    };

    /// <summary>The line that says what a feature is doing. Its texts change in place while the menu is open.</summary>
    private sealed class StatusLine : Border
    {
        private readonly System.Windows.Shapes.Ellipse _dot = new()
        {
            Width = 9, Height = 9, Fill = Recording, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center,
        };
        private readonly TextBlock _text = new() { Margin = new Thickness(0, 0, 8, 0) };
        private readonly TextBlock _detail = new() { Foreground = Muted, TextTrimming = TextTrimming.CharacterEllipsis };

        public StatusLine()
        {
            BorderBrush = Line;
            BorderThickness = new Thickness(1);
            CornerRadius = new CornerRadius(6);
            Padding = new Thickness(9, 6, 9, 6);
            Margin = new Thickness(0, 8, ColumnGap, 0);
            Child = new DockPanel { Children = { _dot, _text, _detail } };
        }

        public void Show(FeatureStatus status)
        {
            var active = status.Kind == FeatureStatusKind.Active;
            _dot.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            _text.Text = status.Text;
            _text.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
            _text.Foreground = status.Kind == FeatureStatusKind.Warning ? Warn : Fore;
            _detail.Text = status.Detail;
        }
    }

    // Beside each cell of the right side; everything there ends at it.
    private const double ColumnGap = 8;

    /// <summary>The characters with a number key always fit without scrolling.</summary>
    private const int CharactersInView = 9;

    // As tall as the other column, or as the characters with a number key; with more it scrolls.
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

        if (characters.DesiredSize.Height > Math.Max(room, CharactersInView * rowHeight) + 0.5)
        {
            var below = MoreText();
            below.Measure(unlimited);
            // Whole rows only, leaving a line for the count of the ones below.
            list.MaxHeight = Math.Max(CharactersInView, Math.Floor((room - below.DesiredSize.Height) / rowHeight)) * rowHeight;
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

    /// <param name="shown">The entry as it is drawn, where that differs.</param>
    private Button AddRow(QuickMenuEntry entry, QuickMenuEntry? shown = null)
    {
        var button = Row(shown ?? entry, () => OpenSettings(entry), gutter: ColumnOf(entry) == 0);
        var idle = !entry.IsButton ? Brushes.Transparent : entry.IsWarning ? Warn : Line;
        button.BorderBrush = idle;
        var column = ColumnOf(entry);
        var index = _rows.Count(r => ColumnOf(r.Entry) == column);
        // The row's entry is looked up each time: a character row's is swapped in place when a preset switches character.
        QuickMenuEntry Current() => _rows.FirstOrDefault(r => r.Button == button).Entry ?? entry;
        button.Click += (_, _) => Pick(Current());
        // The pointer picks a row like the arrow keys do (the row takes the highlight, and a character's presets open), but only
        // once it has moved since the last key: a pointer resting over a row is ignored while the keyboard is in use.
        button.MouseEnter += (_, _) =>
        {
            if (_pointer.Moved(PointerNow()) && !button.IsKeyboardFocused)
            {
                button.Focus();
            }
        };
        button.GotKeyboardFocus += (_, _) =>
        {
            _last[column] = index;
            if (column == 1)
            {
                _lineColumn = QuickMenuLines.ColumnOf(_lines, index) ?? _lineColumn;
            }
            if (column == 0)
            {
                ShowFlyout(Current(), button);
            }
            else
            {
                HideFlyout();
            }
            button.Background = Soft;
            button.BorderBrush = SelectedLine;
        };
        button.LostKeyboardFocus += (_, _) =>
        {
            button.Background = Brushes.Transparent;
            button.BorderBrush = idle;
        };
        _rows.Add((entry, button));
        return button;
    }

    /// <param name="gutter">Leaves room on the left for the number keys, so the menu's rows line up.</param>
    private static Button Row(QuickMenuEntry entry, Action openSettings, bool gutter = true)
    {
        if (entry.IsButton)
        {
            var label = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            label.Children.Add(new TextBlock
            {
                Text = entry.Text, Foreground = entry.IsWarning ? Warn : Fore,
                FontWeight = entry.IsWarning ? FontWeights.SemiBold : FontWeights.Normal,
            });
            if (entry.Shortcut is { } key)
            {
                var cap = KeyCap(key.ToString());
                cap.Margin = new Thickness(8, 0, 0, 0);
                label.Children.Add(cap);
            }
            return new Button
            {
                Tag = new RowText(new TextBlock(), null),
                Content = label,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(6, 5, 6, 5),
                Margin = new Thickness(0, 6, ColumnGap, 1),
                Background = Brushes.Transparent,
                BorderBrush = Line,
                Foreground = Fore,
                Template = RowTemplate(),
            };
        }
        var row = new DockPanel();
        if (gutter)
        {
            var shortcut = new TextBlock { Text = entry.Shortcut?.ToString() ?? "", Width = 18, Foreground = Muted };
            DockPanel.SetDock(shortcut, Dock.Left);
            row.Children.Add(shortcut);
        }
        var state = entry.IsSwitch ? Switch(entry.IsChecked, entry.OpenSettings is null ? 8 : 0) : new TextBlock
        {
            Text = entry.IsChecked ? "Active" : "",
            Margin = new Thickness(8, 0, 0, 0),
            MinWidth = 26,
            TextAlignment = TextAlignment.Right,
            Foreground = ActiveText,
            FontWeight = FontWeights.SemiBold,
        };
        DockPanel.SetDock(state, Dock.Right);
        row.Children.Add(state);
        if (entry.OpenSettings is not null)
        {
            var gear = SettingsButton(openSettings);
            DockPanel.SetDock(gear, Dock.Right);
            row.Children.Add(gear);
        }
        var name = new TextBlock
        {
            Text = entry.Text,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Foreground = entry.IsWarning ? Warn : Fore,
        };
        row.Children.Add(name);
        return new Button
        {
            Tag = new RowText(name, state as TextBlock),
            Content = row,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(6, 4, 6, 4),
            Margin = new Thickness(0, 1, entry.Group == QuickMenuContents.Features ? ColumnGap : 0, 1),
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent,
            Foreground = Fore,
            Template = RowTemplate(),
        };
    }

    /// <summary>A row's name and its "Active" mark (null for a switch), so the flyout can change them in place.</summary>
    private sealed record RowText(TextBlock Name, TextBlock? Mark);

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

    private static FrameworkElement Switch(bool on, double gap)
    {
        var grid = new Grid { Width = 26, Height = 14, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(gap, 0, 0, 0) };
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

/// <summary>Tells a pointer that moved from one that was only left where it was while the keyboard was used.</summary>
internal sealed class PointerRest
{
    private Point? _at;

    /// <summary>The pointer is here now, and its being here is not a choice.</summary>
    public void Rest(Point position) => _at = position;

    /// <summary>True if the pointer is not where it was left; from then on it counts, wherever it is.</summary>
    public bool Moved(Point position)
    {
        if (_at is { } at && at == position)
        {
            return false;
        }
        _at = null;
        return true;
    }
}
