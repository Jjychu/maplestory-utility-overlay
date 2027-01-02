using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Features.Common;
using MapleOverlay.Features.DamageGraph.Stats;

namespace MapleOverlay.Features.DamageGraph.Graph;

/// <summary>
/// Shows a saved fight, alone in a window or with others. The chart takes nearly all of the room; the quick buttons over it hide and show the lines, the
/// rows name the skills, the options are beside the buttons, "Show and colours" has everything else, and the table under it opens on request.
/// </summary>
internal sealed partial class FightGraphPane : UserControl
{
    private readonly FightBrowser _browser;
    private readonly GraphOptions _options;
    private readonly Action<GraphOptions> _save;
    private readonly ISkillLooks _looks;
    private readonly string _character;
    private readonly FightTableView _table = new();
    private readonly TextBlock _lost = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 8, 0, 0) };
    private readonly TextBlock _title = new() { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Button _older = new() { Content = "‹", ToolTip = "Older fight", MinWidth = 28 };
    private readonly Button _newer = new() { Content = "›", ToolTip = "Newer fight", MinWidth = 28, Margin = new Thickness(4, 0, 10, 0) };
    private readonly Button _pick = new() { ToolTip = "Pick a fight", HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Button _whole = new() { Content = "All", ToolTip = "Show the whole fight", Margin = new Thickness(4, 0, 0, 0) };
    private readonly RepeatButton _earlier = new() { Content = "◀", FontSize = 9, ToolTip = "Earlier" }, _later = new() { Content = "▶", FontSize = 9, ToolTip = "Later" };
    private readonly Button _in = new() { Content = "+", ToolTip = "Zoom in", MinWidth = 24 }, _out = new() { Content = "−", ToolTip = "Zoom out", MinWidth = 24 };
    private readonly ToggleButton _lock = new() { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Width = 24, Height = 20 };
    private readonly Path _lockIcon = new() { StrokeThickness = 1.5, Width = 12, Height = 14, Stretch = Stretch.None };
    private readonly FloatingCard _card = new();
    private readonly Dictionary<string, FightLine?> _lines = [];
    private readonly Func<IGlowColorChoice, IRecentColors, object?> _colorChoice;
    private readonly Button _add = new() { Content = "+ Graph", ToolTip = "Open another fight at the same time, in this window or in a new one", Margin = new Thickness(6, 0, 0, 0) };
    private readonly Button _own = new() { Content = "Own Window", ToolTip = "Move this graph to a window of its own", Margin = new Thickness(6, 0, 0, 0), Visibility = Visibility.Collapsed };
    private readonly Button _close = new() { Content = "✕", ToolTip = "Close this graph", Margin = new Thickness(6, 0, 0, 0), Visibility = Visibility.Collapsed };
    private readonly Button _showButton = new() { Content = "Show and Colours", Margin = new Thickness(6, 0, 0, 0) };
    private readonly Button _setups = new() { Content = "Setups", ToolTip = "Save how the graph looks now, or use a look you saved", Margin = new Thickness(6, 0, 0, 0) };
    private readonly Button _statsButton = new() { Content = "Stats", ToolTip = "The fight in numbers: bursts, skills, buffs and binds", Margin = new Thickness(6, 0, 0, 0) };
    private readonly CheckBox _selectButton = new() { Content = "Select Section", ToolTip = "Then drag over the chart to see the stats of that section alone. Dragging with the right mouse button does the same. Esc shows the whole fight again", Margin = new Thickness(0, 0, 6, 4) };
    private readonly Button _keep = new() { Content = "Keep Fight", Margin = new Thickness(6, 0, 0, 0), ToolTip = "This fight is temporary: newer ones replace it. Keep it for good" };
    private readonly Button _recordingButton = new() { Content = "Recording", Margin = new Thickness(6, 0, 0, 0) };
    private readonly Func<string, string?> _characterName;
    private readonly Action<string> _edited;
    private readonly WrapPanel _quick = new() { Margin = new Thickness(0, 0, 0, 4) };
    private readonly ScrollBar _scroll = new() { Orientation = Orientation.Horizontal, Height = 8, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0) };
    private readonly StackPanel _zoom = new() { Orientation = Orientation.Horizontal };
    private readonly DockPanel _timeline = new() { Margin = new Thickness(0, 2, 0, 0) };
    private readonly ShowPanel _show;
    private readonly Grid _chart = new();
    private ShowWindow? _showWindow;
    private Rect? _showedAt;
    private FightGraph? _graph;
    private string? _shownName;
    private GraphRows? _rows;
    private bool _settingBar;

    /// <param name="save">Called with the options after each change.</param>
    /// <param name="character">The active character's id: a fight that doesn't say whose it is opens with its rows.</param>
    /// <param name="colorChoice">Makes the app's colour controls for one colour; null gives none.</param>
    /// <param name="characterName">The name of a character by its id; null where it isn't known.</param>
    /// <param name="edited">Called with the name of a fight that something was saved with here; it has to come back through <see cref="Reread"/>.</param>
    public FightGraphPane(
        FightBrowser browser, GraphOptions options, Action<GraphOptions> save, ISkillLooks looks, string? character = null, Func<IGlowColorChoice, IRecentColors, object?>? colorChoice = null,
        Func<string, string?>? characterName = null, Action<string>? edited = null)
    {
        (_characterName, _edited) = (characterName ?? (_ => null), edited ?? Reread);
        (_browser, _options, _save, _looks) = (browser, options, save, looks);
        _character = character ?? "";
        AutomationProperties.SetName(_older, "Older fight");
        AutomationProperties.SetName(_newer, "Newer fight");

        View = new FightGraphView(looks);
        View.Moved += ShowPart;
        View.RowsChanged += KeepRows;
        View.ChartResized += done =>
        {
            PlaceTimeline();
            if (done)
            {
                _save(_options);
            }
        };
        View.SizeChanged += (_, _) => PlaceTimeline();
        _scroll.ValueChanged += (_, _) =>
        {
            if (!_settingBar)
            {
                Look(_scroll.Value, View.Shown);
            }
        };
        _older.Click += (_, _) => Step(_browser.Older);
        _newer.Click += (_, _) => Step(_browser.Newer);
        _whole.Click += (_, _) => Look(0, double.MaxValue);
        _in.Click += (_, _) => View.ZoomMiddle(2);
        _out.Click += (_, _) => View.ZoomMiddle(-2);
        _earlier.Click += (_, _) => Look(View.From - (View.Shown / 10), View.Shown);
        _later.Click += (_, _) => Look(View.From + (View.Shown / 10), View.Shown);
        _pick.Click += (_, _) => PickFight();
        _lock.Click += (_, _) => Lock(_lock.IsChecked == true);
        _colorChoice = colorChoice ?? ((_, _) => null);
        _show = new ShowPanel(options, looks, (key, from) => PickColor(key, from), () => Colors, () => Changed(fromPanel: true), ResetRows, MovePanel, () => ShowOptions(false))
        {
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed,
        };
        _showButton.Click += (_, _) => ShowOptions(!IsPanelOpen);
        _setups.Click += (_, _) => Menus.Toggle(_setups, SetupMenu());
        _statsButton.Click += (_, _) => ShowStats(!IsStatsOpen);
        _statsPanel = MakeStats();
        _keep.SetResourceReference(StyleProperty, "Primary");
        _keep.Click += (_, _) =>
        {
            if (FightName is { } name && Keep(name, "keep the fight", () => _browser.Store.Keep(name)))
            {
                Reread(name);
            }
        };
        _recordingButton.Click += (_, _) => RecordingClicked();
        Recording = new LinkedRecording(this, _browser.Store, Keep);
        Recording.At += at => View.Playing = at;
        _strip = MakeStrip();
        View.Picked += Watch;
        View.SectionPicked += PickSection;
        _selectButton.SetResourceReference(StyleProperty, "Chip");
        AutomationProperties.SetName(_selectButton, "Select Section");
        _selectButton.Click += (_, _) => View.Selecting = _selectButton.IsChecked == true;
        AutomationProperties.SetName(_close, "Close this graph");
        _add.Click += (_, _) => PickAnother();
        _own.Click += (_, _) => MoveOut?.Invoke();
        _close.Click += (_, _) => CloseAsked?.Invoke();
        SizeChanged += (_, _) => _card.Place();
        Menus.Add(View, () => MenuAt(Mouse.GetPosition(View)));
        Content = Build();
        Refresh();
    }

    public FightGraphView View { get; }

    /// <summary>The name of the fight shown.</summary>
    public string? FightName => _browser.Name;

    /// <summary>The fight in a few words, for the window's title.</summary>
    public string Caption => _browser.Current is { } fight ? $"{FightLine.Of(fight).Kind}, {fight.Made.ToLocalTime().ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture)}" : "";

    /// <summary>Another fight was picked to be open too: its name, and whether in this window.</summary>
    public event Action<string, bool>? Another;

    /// <summary>The player wants this graph in a window of its own.</summary>
    public event Action? MoveOut;

    /// <summary>The window with all saved fights is asked for.</summary>
    public event Action? SavedFightsAsked;

    public event Action? CloseAsked;

    /// <summary>It shows another fight, or the fight has another name.</summary>
    public event Action? Captioned;

    /// <summary>Whether it shares its window: then it can be closed or moved out by itself.</summary>
    public bool Shares
    {
        set
        {
            _own.Visibility = _close.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            _add.Visibility = value ? Visibility.Collapsed : Visibility.Visible; // two are the most
        }
    }

    /// <summary>Another part of the fight is shown, or the fight, its phases or its scales changed.</summary>
    public event Action? Viewed;

    /// <summary>Whether it has a bar of its own to move along the fight.</summary>
    public bool OwnTimeline
    {
        set => _timeline.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <inheritdoc cref="FightGraphView.Fit"/>
    public void Fit(double length, double left)
    {
        View.Fit(length, left);
        PlaceTimeline();
        ShowPart();
    }

    /// <summary>The mouse was pressed somewhere in the window.</summary>
    public void Pressed(MouseButtonEventArgs e) => _card.Pressed(e);

    /// <summary>Escape: ends a drag, else closes what is open over the chart. False if there was nothing.</summary>
    public bool Escape()
    {
        if (View.CancelDrag())
        {
            return true;
        }
        if (_card.About is not null)
        {
            CloseCard();
            return true;
        }
        if (IsPanelOpen && _showWindow is null)
        {
            ShowOptions(false);
            return true;
        }
        if (View.Selecting || _sections.Count > 0)
        {
            PickSection(null);
            return true;
        }
        return false;
    }

    /// <summary>It is taken off its window: what it opened closes with it.</summary>
    public void Leave()
    {
        _showWindow?.Close();
        ShowStats(false);
        Recording.Close();
    }

    /// <summary>The options, which all open graphs share, were changed in another one.</summary>
    public void CatchUp()
    {
        if (_graph is null)
        {
            return;
        }
        ArrangeRows();
        Redraw();
        if (IsPanelOpen)
        {
            _show.Show(_graph);
        }
    }

    private GraphColors Colors
    {
        get
        {
            if (_rows is not null)
            {
                _options.FindSharedLines(_rows.All);
            }
            return GraphColors.For(_options, TryFindResource("Theme.Text") as Brush ?? Brushes.White, RowsOf, _graph?.OriginSkill);
        }
    }

    // What is set up now is the active character's: another one's Origin has the same id and another icon.
    private bool GiveColors() => _options.GiveColors([.. _graph!.SkillIds.Where(id => id != _graph.OriginSkill)], RowsOf, id => _looks.Color(id, _graph.Fight, ownOnly: RowsOf != _character));

    /// <summary>Shows the fight the browser is at.</summary>
    public void Refresh()
    {
        (_older.IsEnabled, _newer.IsEnabled) = (_browser.HasOlder, _browser.HasNewer);
        if (_browser.Current is not { } fight || (_browser.Name == _shownName && _graph is not null))
        {
            return;
        }
        (_graph, _shownName) = (new FightGraph(fight, _options.Bursts.GetValueOrDefault(fight.Character ?? _character) ?? UsualRules), _browser.Name);
        _graph.Define(Rules); // the bursts' icons may be set up without being in this fight
        ShowTitle(fight);
        Recording.Close(); // of the fight before
        (View.Sections, _sections) = ([], []);
        View.Character = RowsOf;
        ArrangeRows();
        var still = _graph.NoDamage;
        _lost.Text = still.Count == 0
            ? "No stretch of 3 seconds or more without damage."
            : $"No damage for {GraphText.Time(still.Sum(s => s.Seconds))} in {still.Count} {(still.Count == 1 ? "stretch" : "stretches")} of 3 seconds or more.";
        _lost.Visibility = _graph.Total.IsEmpty ? Visibility.Collapsed : Visibility.Visible;
        Redraw();
        _show.Show(_graph);
        ShowPart();
        FillStats();
        Captioned?.Invoke();
    }

    private void ShowTitle(SavedFight fight)
    {
        var who = CharacterOf(fight) is { } name ? $", on {name}" : "";
        _title.Text = fight.Describe() + who + "  ▾";
        _title.ToolTip = fight.Describe() + who + (fight.Notes is { Length: > 0 } notes ? "\n\n" + notes : ""); // whole also where there is no room for it
        _keep.Visibility = fight.Temporary ? Visibility.Visible : Visibility.Collapsed;
        _recordingButton.ToolTip = fight.Recording is null ? "Link a video of this fight, to watch any moment of the graph" : "Watch this fight. Double-click the chart to go to a moment";
    }

    private string? CharacterOf(SavedFight fight) => fight.Character is { } id ? _characterName(id) : null;

    /// <summary>A fight was renamed or deleted in the window of the saved fights.</summary>
    internal void Reread(string name)
    {
        _lines.Remove(name);
        _browser.Refresh();
        (_older.IsEnabled, _newer.IsEnabled) = (_browser.HasOlder, _browser.HasNewer);
        if (name == _browser.Name && _browser.Read(name) is { } fight)
        {
            _browser.Go(name);
            ShowTitle(fight);
            if (_graph is { } graph && !SamePhases(graph.Fight, fight))
            {
                (_graph, _shownName) = (null, null);
                Refresh();
            }
            else if (_graph is { } shown && !shown.Ignored.SequenceEqual(fight.IgnoredBursts ?? []))
            {
                var before = FightStats.PartsOf(shown);
                shown.Ignored = fight.IgnoredBursts ?? [];
                _stats = null;
                FollowParts(before);
                View.Show(shown, _options, _rows!);
            }
            ShowVideo();
            Captioned?.Invoke();
        }
        FillStats();
    }

    private static bool SamePhases(SavedFight a, SavedFight b) =>
        (a.JoinedPhases ?? []).SequenceEqual(b.JoinedPhases ?? []) && (a.DeletedPhases ?? []).SequenceEqual(b.DeletedPhases ?? [])
        && (a.MarkedTransitions ?? []).SequenceEqual(b.MarkedTransitions ?? [])
        && (a.PhaseNames ?? []).SequenceEqual(b.PhaseNames ?? []);

    /// <summary>The window "Show and colours" is in, if it has one of its own now.</summary>
    internal ShowWindow? PanelWindow => _showWindow;

    private bool IsPanelOpen => _show.Visibility == Visibility.Visible;

    /// <summary>Opens or closes "Show and colours", over the chart or in its own window as the player chose.</summary>
    internal void ShowOptions(bool open)
    {
        if (open && _options.ShowInWindow && _showWindow is null)
        {
            OpenPanelWindow();
        }
        else if (!open && _showWindow is { } window)
        {
            window.Close();
        }
        _show.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        if (open && _graph is not null)
        {
            _show.Show(_graph);
        }
    }

    private void OpenPanelWindow()
    {
        _chart.Children.Remove(_show);
        var window = _showWindow = new ShowWindow(_show);
        _show.Alone = true;
        (_show.HorizontalAlignment, _show.VerticalAlignment) = (HorizontalAlignment.Stretch, VerticalAlignment.Stretch);
        window.Closing += (_, _) => _showedAt = window.IsLoaded ? window.RestoreBounds : _showedAt;
        window.Closed += (_, _) =>
        {
            ((Grid)window.Content).Children.Remove(_show);
            _showWindow = null;
            _show.Alone = false;
            (_show.HorizontalAlignment, _show.VerticalAlignment, _show.Visibility) = (HorizontalAlignment.Right, VerticalAlignment.Top, Visibility.Collapsed);
            _chart.Children.Add(_show);
        };
        if (!IsVisible || Window.GetWindow(this) is not { } own)
        {
            return;
        }
        window.ShowActivated = own.IsActive;
        window.Owner = own; // stays over the graph and closes with it
        window.PlaceBeside(own);
        if (_showedAt is { IsEmpty: false } at)
        {
            (window.Left, window.Top, window.Width, window.Height) = (at.Left, at.Top, at.Width, at.Height);
        }
        window.Show();
    }

    private void MovePanel()
    {
        ShowOptions(false);
        _options.ShowInWindow = !_options.ShowInWindow;
        _save(_options);
        ShowOptions(true);
    }

    private string RowsOf => _graph!.Fight.Character ?? _character;

    // What has no place yet gets one for this fight only, until the player changes a row.
    private void ArrangeRows() => _rows = new GraphRows(
        _options.Rows.GetValueOrDefault(RowsOf), _graph!.SkillIds.Select(GraphKeys.Skill), _graph.Bars.Select(b => GraphKeys.Buff(b.Id)));

    private void KeepRows()
    {
        _options.Rows[RowsOf] = [.. _rows!.All];
        _save(_options);
        if (IsPanelOpen)
        {
            _show.Show(_graph!); // buffs that share a line have other colours
        }
    }

    private void ResetRows()
    {
        _options.Rows.Remove(RowsOf);
        _save(_options);
        ArrangeRows();
        Redraw();
    }

    private void Step(Func<bool> step)
    {
        step();
        Refresh();
    }

    /// <summary>Opens the list of saved fights.</summary>
    internal void PickFight()
    {
        var all = new Button { Content = "Open Saved Fights", ToolTip = "The window with all fights: name, group, compare or delete them" };
        all.Click += (_, _) =>
        {
            CloseCard();
            SavedFightsAsked?.Invoke();
        };
        OpenCard("fights", "Saved Fights", 550, _pick, new FightList(_browser, _lines, name =>
        {
            CloseCard();
            Step(() => _browser.Go(name));
        }, _characterName), all);
    }

    /// <summary>Opens the list of saved fights to open one more of.</summary>
    internal void PickAnother()
    {
        var apart = new CheckBox { Content = "In a New Window", Margin = new Thickness(6, 0, 0, 8) };
        AutomationProperties.SetName(apart, "In a New Window");
        DockPanel.SetDock(apart, Dock.Top);
        var list = new FightList(_browser, _lines, name =>
        {
            CloseCard();
            Another?.Invoke(name, apart.IsChecked != true);
        }, _characterName);
        list.Whole = new DockPanel { Children = { apart, list } };
        OpenCard("another", "Open Another Fight", 550, _add, list.Whole);
    }

    /// <summary>Opens the choice of how the damage per second is counted.</summary>
    internal void PickDps(FrameworkElement? from)
    {
        var whole = new RadioButton { Content = _graph!.StartsOver ? "Average of the Whole Phase So Far" : "Average of the Whole Fight So Far", IsChecked = _options.DpsOfWholeFight, Margin = new Thickness(0, 4, 0, 4) };
        var last = new RadioButton { Content = "Average of the Last Seconds:", IsChecked = !_options.DpsOfWholeFight, Margin = new Thickness(0, 4, 0, 4) };
        var box = new NumberBox { Label = "Seconds", Minimum = DpsWay.Fewest, Maximum = DpsWay.Most, SmallChange = 1, Unit = " s", Value = _options.Dps.Last ?? _options.DpsSeconds };
        whole.Checked += (_, _) => Count(true);
        last.Checked += (_, _) => Count(false);
        box.ValueChanged += (_, _) =>
        {
            _options.DpsSeconds = box.Value;
            if (last.IsChecked == true)
            {
                Count(false);
            }
            last.IsChecked = true; // counts too
        };
        OpenCard("dps", "How DPS Is Counted", 300, from, new StackPanel { Children = { last, new SliderBox(box) { Margin = new Thickness(20, 0, 0, 6) }, whole } });

        void Count(bool wholeFight)
        {
            _options.DpsOfWholeFight = wholeFight;
            Changed();
        }
    }

    /// <summary>Opens the colour and opacity of one thing beside what was clicked, or at the mouse.</summary>
    internal void PickColor(string key, FrameworkElement? from = null)
    {
        var name = key switch
        {
            GraphKeys.Damage => "Damage per Second",
            GraphKeys.Total => "Total Damage",
            GraphKeys.BossHp => "Boss HP",
            GraphKeys.NoDamage => "No Damage",
            GraphKeys.Burst => GraphText.Name(BurstKind.Burst),
            GraphKeys.Origin => GraphText.Origin,
            GraphKeys.MiniBurst => GraphText.Name(BurstKind.MiniBurst),
            GraphKeys.UnknownBurst => GraphText.Name(null),
            _ => _looks.Name(GraphKeys.IdOf(key), _graph!.Fight),
        };
        OpenCard("colour " + key, name, 300, from, new ColorCard(key, name, _options, _colorChoice, () => Colors, () =>
        {
            Changed(fromPanel: true);
            _show.Recolor(key);
        }));
    }

    private void OpenCard(string about, string title, double width, FrameworkElement? from, UIElement content, UIElement? beside = null)
    {
        // In the window of what was clicked.
        var card = _showWindow is { } other && from is not null && ((Visual)other.Content).IsAncestorOf(from) ? other.Card : _card;
        var on = (FrameworkElement)card.Parent;
        card.Open(about, title, width, content, from is null ? Mouse.GetPosition(on) : from.TranslatePoint(new Point(0, from.ActualHeight + 4), on), from, beside);
    }

    private void CloseCard() => _card.Close();

    private void Lock(bool locked)
    {
        _options.Locked = locked;
        Changed();
    }

    private void ShowLock()
    {
        // The shackle stands open when it isn't locked.
        _lockIcon.Data = Geometry.Parse(_options.Locked ? "M1,6 H11 V13 H1 Z M3,6 V4 A3,3 0 0 1 9,4 V6" : "M1,6 H11 V13 H1 Z M3,6 V4 A3,3 0 0 1 9,3");
        _lockIcon.SetResourceReference(Shape.StrokeProperty, _options.Locked ? "Theme.Accent" : "Theme.Muted");
        _lock.IsChecked = _options.Locked;
        _lock.ToolTip = _options.Locked ? "Locked: rows stay where they are. Click to unlock" : "Lock the rows so that nothing moves by accident";
        AutomationProperties.SetName(_lock, "Lock the chart");
    }

    private void Changed(bool fromPanel = false)
    {
        _save(_options);
        if (_graph is null)
        {
            return;
        }
        Redraw();
        if (!fromPanel && IsPanelOpen)
        {
            _show.Show(_graph);
        }
    }

    private void Redraw()
    {
        var before = _sections.Count == 0 ? [] : FightStats.PartsOf(_graph!);
        if (_graph!.Define(Rules))
        {
            _stats = null;
            FollowParts(before);
        }
        var choices = ChoicesOf(_graph.Fight);
        var otherOrigin = _graph.OriginSkill != choices.Origin;
        _graph.OriginSkill = choices.Origin;
        if (GiveColors())
        {
            _save(_options);
        }
        var origins = FightStats.OriginsOf(_graph, choices);
        _graph.Origins = _graph.Bursts.Where((_, i) => origins?[i] == true).Select(b => b.Time).ToHashSet();
        _options.FindSharedLines(_rows!.All);
        if (otherOrigin && IsPanelOpen)
        {
            _show.Show(_graph); // it is in another list there
        }
        View.Show(_graph!, _options, _rows);
        ShowLock();
        PlaceTimeline();
        ShowQuick(_graph!);
        ShowPart();
        _table.Show(_graph!, Colors);
        ShowVideo();
        FillStats();
    }

    /// <summary>Sets the scroll bar to the part of the fight that is shown; it is there only while zoomed in.</summary>
    private void ShowPart()
    {
        _settingBar = true;
        _scroll.Maximum = View.MaxFrom;
        _scroll.ViewportSize = _scroll.LargeChange = View.Shown;
        _scroll.SmallChange = View.Shown / 20;
        _scroll.Value = View.From;
        _settingBar = false;
        var zoomed = View.MaxFrom > 0;
        _scroll.Visibility = zoomed ? Visibility.Visible : Visibility.Hidden;
        _whole.IsEnabled = _out.IsEnabled = zoomed;
        _earlier.IsEnabled = View.From > 0;
        _later.IsEnabled = View.From < View.MaxFrom;
        _in.IsEnabled = View.Shown > FightGraphView.MinShown;
        Viewed?.Invoke();
    }

    /// <summary>Shows a part of the fight.</summary>
    public void Look(double from, double seconds)
    {
        View.Look(from, seconds);
        ShowPart();
    }

    // The bar as wide as the chart, the buttons beside it.
    private void PlaceTimeline()
    {
        const double Buttons = 126;
        _earlier.Margin = new Thickness(View.Left - 28, 0, 0, 0);
        _zoom.Width = Math.Max(Buttons, View.Right - 24);
        _lock.Margin = new Thickness(0, 0, View.Right - 30, 0);
    }

    private UIElement Build()
    {
        var head = new DockPanel();
        foreach (var button in new[] { _close, _own, _add, _showButton, _setups, _recordingButton, _statsButton, _keep })
        {
            DockPanel.SetDock(button, Dock.Right);
        }
        _pick.Content = _title;
        _pick.SetResourceReference(StyleProperty, "Plain");
        foreach (var part in new UIElement[] { _older, _newer, _close, _own, _add, _showButton, _setups, _recordingButton, _statsButton, _keep, _pick })
        {
            head.Children.Add(part);
        }
        foreach (var button in new[] { _out, _in, _whole })
        {
            button.SetResourceReference(StyleProperty, "TimelineButton");
            _zoom.Children.Add(button);
        }
        _in.Margin = new Thickness(4, 0, 0, 0);
        foreach (var step in new[] { _earlier, _later })
        {
            step.Width = 24;
            step.SetResourceReference(StyleProperty, "TimelineStep");
        }
        foreach (var (button, name) in new (ButtonBase, string)[] { (_earlier, "Earlier"), (_later, "Later"), (_in, "Zoom in"), (_out, "Zoom out") })
        {
            AutomationProperties.SetName(button, name);
        }
        DockPanel.SetDock(_earlier, Dock.Left);
        DockPanel.SetDock(_zoom, Dock.Right);
        DockPanel.SetDock(_later, Dock.Right);
        foreach (var part in new UIElement[] { _earlier, _zoom, _later, _scroll })
        {
            _timeline.Children.Add(part);
        }
        _lock.Content = _lockIcon;
        _lock.SetResourceReference(StyleProperty, "IconToggle");
        _lost.SetResourceReference(StyleProperty, "Muted");
        var table = new Expander
        {
            Header = "Damage by Burst", IsExpanded = _options.TableOpen, Margin = new Thickness(0, 6, 0, 0),
            Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 260, Content = new StackPanel { Children = { _table, _lost } } },
        };
        table.SetResourceReference(StyleProperty, "SubExpander");
        table.Expanded += (_, _) => KeepTable(true);
        table.Collapsed += (_, _) => KeepTable(false);

        // The stats stand beside all of the graph but the buttons on top.
        var page = new DockPanel { Margin = new Thickness(12, 0, 12, 10) };
        head.Margin = new Thickness(12, 10, 12, 8);
        DockPanel.SetDock(_statsPanel, Dock.Right);
        _under.Children.Add(_statsPanel);
        _under.Children.Add(page);
        DockPanel.SetDock(_quick, Dock.Top);
        DockPanel.SetDock(table, Dock.Bottom);
        DockPanel.SetDock(_strip, Dock.Bottom);
        DockPanel.SetDock(_timeline, Dock.Bottom);
        page.Children.Add(_quick);
        page.Children.Add(table);
        page.Children.Add(_strip);
        page.Children.Add(_timeline);
        foreach (var part in new UIElement[] { View, _lock, _show })
        {
            _chart.Children.Add(part);
        }
        page.Children.Add(BuildBody());
        DockPanel.SetDock(head, Dock.Top);
        return new Grid { Children = { new DockPanel { Children = { head, _under } }, _card } };
    }

    private void KeepTable(bool open)
    {
        _options.TableOpen = open;
        _save(_options);
    }

    /// <summary>Opens the choice of which scales are upside down.</summary>
    internal void PickFlips(FrameworkElement? from)
    {
        var boxes = new StackPanel();
        boxes.Children.Add(Option("Flip Damage per Second", _options.FlipDamage, v => _options.FlipDamage = v));
        boxes.Children.Add(Option("Flip Total Damage", _options.FlipTotal, v => _options.FlipTotal = v));
        if (!_graph!.Hp.IsEmpty)
        {
            boxes.Children.Add(Option("Flip Boss HP", _options.FlipBossHp, v => _options.FlipBossHp = v));
        }
        OpenCard("flips", "Upside Down", 220, from, boxes);
    }

    /// <summary>Opens the choice of which phases of the open fight are shown, and whether the numbers start over in each.</summary>
    internal void PickPhases(FrameworkElement? from)
    {
        var graph = _graph!;
        var choice = new StackPanel();
        var boxes = new List<CheckBox>();
        for (var i = 0; i < graph.Phases.Count; i++)
        {
            var phase = i;
            var time = graph.Phases[i];
            var box = Option($"{graph.NameOfPhase(i) ?? $"Phase {i + 1}"}, {GraphText.Time(graph.Clock(time.From))} to {GraphText.Time(graph.Clock(End(i)))}", !graph.Hidden.Contains(i), v =>
            {
                graph.Pick(phase, v);
                KeepOne();
            });
            boxes.Add(box);
            var line = new DockPanel();
            if (graph.Phases.Count > 1)
            {
                line.Children.Add(Edit("Delete", $"Delete Phase {phase + 1}", "For a phase that wasn't one: the boss's HP read in it is thrown out. The damage stays.", () => graph.Without(phase)));
                if (phase > 0)
                {
                    line.Children.Add(Edit("Merge ↑", $"Merge Phase {phase + 1} with the One Above", "For one phase seen as two: it becomes part of the one above", () => graph.Merged(phase)));
                }
            }
            var rename = new Button { Content = "✎", ToolTip = "Name this phase", FontSize = 12, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            rename.SetResourceReference(StyleProperty, "Plain");
            AutomationProperties.SetName(rename, $"Rename Phase {phase + 1}");
            DockPanel.SetDock(rename, Dock.Right);
            rename.Click += (_, _) =>
            {
                var field = new TextBox { Text = graph.NameOfPhase(phase) ?? "", MaxLength = 30 };
                AutomationProperties.SetName(field, $"Name of phase {phase + 1}");
                field.KeyDown += (_, e) =>
                {
                    if (e.Key == Key.Enter)
                    {
                        e.Handled = true;
                        RenamePhase(phase, field.Text);
                    }
                };
                line.Children.Clear();
                line.Children.Add(field);
                field.Focus();
                field.SelectAll();
            };
            line.Children.Add(rename);
            line.Children.Add(box);
            choice.Children.Add(line);
        }
        if (graph.Fight.JoinedPhases is not null || graph.Fight.DeletedPhases is not null)
        {
            var restore = Edit("Restore the Detected Phases", "Restore the Detected Phases", "Takes back every merge and delete", () => (null, null));
            (restore.HorizontalAlignment, restore.Margin) = (HorizontalAlignment.Left, new Thickness(0, 6, 0, 0));
            choice.Children.Add(restore);
        }
        KeepOne();
        var numbers = new TextBlock { Text = "DPS, Total Damage and Boss HP", FontSize = 12, Margin = new Thickness(0, 10, 0, 2) };
        numbers.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        choice.Children.Add(numbers);
        foreach (var (text, joined) in new[] { ("Go on Over All Phases", true), ("Start Over in Each Phase", false) })
        {
            var one = new RadioButton { Content = text, IsChecked = _options.JoinPhases == joined, Margin = new Thickness(0, 4, 0, 4) };
            one.Checked += (_, _) =>
            {
                _options.JoinPhases = joined;
                Changed();
            };
            choice.Children.Add(one);
        }
        if (graph.Hp.Transitions.Count > 0)
        {
            var heading = new TextBlock { Text = "Transitions", FontSize = 12, Margin = new Thickness(0, 10, 0, 2) };
            heading.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
            choice.Children.Add(heading);
            choice.Children.Add(Option("Fold Transitions", _options.FoldTransitions, v => _options.FoldTransitions = v,
                "The timeline goes straight from one phase to the next. Leave it off to have the times match a recording. DPS never counts transitions."));
        }
        OpenCard("phases", "Phases", 360, from, choice);

        Button Edit(string text, string name, string tip, Func<(IReadOnlyList<double>? Joined, IReadOnlyList<HpStretch>? Deleted)> change)
        {
            var button = new Button { Content = text, ToolTip = tip, FontSize = 12, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            button.SetResourceReference(StyleProperty, "Plain");
            AutomationProperties.SetName(button, name);
            DockPanel.SetDock(button, Dock.Right);
            button.Click += (_, _) => ChangePhases(change());
            return button;
        }

        // Without the transition after it.
        double End(int phase) => graph.Hp.Transitions.Where(t => t.To == graph.Phases[phase].To).Select(t => (double?)t.From).FirstOrDefault() ?? graph.Phases[phase].To;

        // The last one shown can't be left out too.
        void KeepOne() => boxes.ForEach(b => b.IsEnabled = b.IsChecked != true || boxes.Count(o => o.IsChecked == true) > 1);
    }

    // The graph is worked out again, and the card with it.
    private void ChangePhases((IReadOnlyList<double>? Joined, IReadOnlyList<HpStretch>? Deleted) phases)
    {
        CloseCard();
        if (FightName is { } name && Keep(name, "change the phases", () => _browser.Store.SetPhases(name, phases.Joined, phases.Deleted)))
        {
            Reread(name);
            PickPhases(null);
        }
    }

    private void RenamePhase(int phase, string text)
    {
        var names = _graph!.Renamed(phase, text);
        CloseCard();
        if (FightName is { } name && Keep(name, "name the phase", () => _browser.Store.SetPhaseNames(name, names)))
        {
            Reread(name);
            PickPhases(null);
        }
    }

    private void ChangeTransitions(IReadOnlyList<HpStretch> marked)
    {
        if (FightName is { } name && Keep(name, "mark the transition", () => _browser.Store.SetTransitions(name, marked)))
        {
            Reread(name);
        }
    }

    // Leaves a burst out of the stats, or counts it again.
    private void IgnoreBurst(double start, bool ignore)
    {
        var starts = _graph!.Ignoring(start, ignore);
        if (FightName is { } name && Keep(name, "ignore the burst", () => _browser.Store.SetIgnoredBursts(name, starts)))
        {
            Reread(name);
        }
    }

    /// <summary>Opens the choice of how many grid lines the chart has.</summary>
    internal void PickGrid(FrameworkElement? from)
    {
        var choice = new StackPanel();
        foreach (var grid in GridChoices)
        {
            var one = new RadioButton { Content = grid.ToString(), IsChecked = _options.Grid == grid, Margin = new Thickness(0, 4, 0, 4) };
            one.Checked += (_, _) =>
            {
                _options.Grid = grid;
                Changed();
            };
            choice.Children.Add(one);
        }
        OpenCard("grid", "Grid Lines", 180, from, choice);
    }

    private CheckBox Option(string text, bool now, Action<bool> set, string? tip = null)
    {
        var box = new CheckBox { Content = new TextBlock { Text = text }, IsChecked = now, ToolTip = tip, Margin = new Thickness(0, 4, 0, 4), VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(box, text);
        box.Click += (_, _) =>
        {
            set(box.IsChecked == true);
            Changed();
        };
        return box;
    }

    // A button for each line, then the graph's options; what is hidden stays hidden in the next fight. The skills are named beside their rows.
    private void ShowQuick(FightGraph graph)
    {
        var colors = Colors;
        _quick.Children.Clear();
        Chip(GraphKeys.Damage, "DPS");
        var way = new Button { Content = GraphText.DpsChoice(graph.Dps, graph.StartsOver) + "  ▾", ToolTip = "How DPS Is Counted", FontSize = 12, Margin = new Thickness(-2, 0, 10, 4) };
        way.SetResourceReference(StyleProperty, "Plain");
        AutomationProperties.SetName(way, "How DPS Is Counted");
        way.Click += (_, _) => PickDps(way);
        _quick.Children.Add(way);
        Chip(GraphKeys.Total, "Total Damage");
        if (!graph.Hp.IsEmpty)
        {
            Chip(GraphKeys.BossHp, "Boss HP");
        }

        var line = new Border { Width = 1, Height = 16, Margin = new Thickness(6, 0, 12, 4) };
        line.SetResourceReference(Border.BackgroundProperty, "Theme.Control");
        _quick.Children.Add(line);
        Setting("Fill DPS", _options.FillDamage, v => _options.FillDamage = v, "Fill the area under the DPS line");
        Setting("Row Lines", _options.RowLines, v => _options.RowLines = v, "A thin line along each row of skills and buffs");
        if (!graph.Hp.IsEmpty)
        {
            Setting("Separate HP", _options.SeparateBossHp, v => _options.SeparateBossHp = v, "Boss HP in its own graph under the damage");
        }
        var (phases, left) = (graph.Phases.Count, graph.Phases.Count - graph.Hidden.Count);
        Drop(left == phases ? "Phases" : $"Phases ({left} of {phases})", phases > 1 ? "Which of the boss's phases are shown, and whether the numbers start over in each"
            : graph.Hp.IsEmpty ? "The boss's HP wasn't read in this fight, so its phases aren't known" : "This fight has only one phase", PickPhases, phases > 1 || graph.Fight.JoinedPhases is not null || graph.Fight.DeletedPhases is not null);
        Drop("Bursts", "What a burst and a mini burst start with, and how long they last", PickBursts);
        Drop("Flip", "Turn scales upside down", PickFlips);
        Drop("Grid Lines", "How many grid lines the chart has", PickGrid);
        Setting("Video", _options.ShowVideo, SwitchVideo, "The fight's recording behind the lines of the chart, or above the graph");
        _quick.Children.Add(_selectButton);

        void Setting(string text, bool now, Action<bool> set, string tip)
        {
            var box = Option(text, now, set, tip);
            (box.FontSize, box.Margin) = (12, new Thickness(0, 0, 14, 4));
            _quick.Children.Add(box);
        }

        void Drop(string text, string tip, Action<FrameworkElement?> open, bool enabled = true)
        {
            var button = new Button { Content = text + "  ▾", ToolTip = tip, FontSize = 12, Margin = new Thickness(-4, 0, 10, 4) };
            button.SetResourceReference(StyleProperty, "Plain");
            AutomationProperties.SetName(button, text);
            (button.IsEnabled, button.Opacity) = (enabled, enabled ? 1 : 0.45);
            ToolTipService.SetShowOnDisabled(button, true);
            button.Click += (_, _) => open(button);
            _quick.Children.Add(button);
        }

        void Chip(string key, string text)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new Border { Width = 4, Height = 14, CornerRadius = new CornerRadius(2), Background = colors.Brush(key), Margin = new Thickness(0, 0, 6, 0) });
            row.Children.Add(new TextBlock { Text = text, FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
            var chip = new CheckBox { Content = row, IsChecked = _options.IsShown(key), Margin = new Thickness(0, 0, 6, 4), ToolTip = "Show or hide" };
            chip.SetResourceReference(StyleProperty, "Chip");
            AutomationProperties.SetName(chip, text);
            chip.Click += (_, _) =>
            {
                _options.Shown[key] = chip.IsChecked == true;
                Changed();
            };
            Menus.Add(chip, () => MenuFor(key));
            _quick.Children.Add(chip);
        }
    }
}
