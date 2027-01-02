using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using MapleOverlay.Features.Common;
using MapleOverlay.Features.DamageGraph.Graph;
using static MapleOverlay.Features.DamageGraph.Stats.StatsParts;

namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>What the stats panel shows.</summary>
/// <param name="Whole">The numbers of the whole fight: the list of its parts is always of these.</param>
/// <param name="Stats">Those of what is counted: the section that is looked at alone, or some kinds of parts in it; else the same.</param>
/// <param name="SkillIds">The skills used in the fight.</param>
/// <param name="BuffIds">The buffs seen in it.</param>
/// <param name="Buff">The buff the player picked to see each time of, empty for the bind; null if they picked none yet.</param>
internal sealed record StatsPage(SavedFight Fight, FightStats Whole, FightStats Stats, StatChoices Choices,
    IReadOnlyList<string> SkillIds, IReadOnlyList<string> BuffIds, GraphColors Colors, string? Buff = null)
{
    /// <summary>The numbers of all of the section that is highlighted, or of the whole fight; null where that is <see cref="Stats"/>.</summary>
    public FightStats? Within { get; init; }

    public FightStats Scope => Within ?? Stats;

    /// <summary>The kinds of parts that are counted.</summary>
    public PartKinds Kinds { get; init; } = PartKinds.All;

    public Counting Counting { get; init; } = new();

    /// <summary>The bursts are told by their first seconds instead of whole.</summary>
    public bool First { get; init; }

    /// <summary>How the skills are shown.</summary>
    public SkillsView Skills { get; init; }

    /// <summary>The sections that are folded to their heads.</summary>
    public IReadOnlyList<string> Folded { get; init; } = [];

    public bool IsSection => Scope.Sections.Count > 0;

    /// <summary>No kind that there is is counted.</summary>
    public bool IsNothing => ReferenceEquals(Stats, FightStats.Nothing);

    /// <summary>What shares are of.</summary>
    public string Of => IsSection ? "section" : "fight";
}

/// <summary>
/// The fight in numbers, beside its graph or in a window of its own: the main numbers, the bursts, the minis, the skills and a buff. Buttons on top switch the kinds of parts on and off. What is
/// picked is the graph's to say: the panel only asks for it. The settings and the place on the page stay when other numbers are shown.
/// </summary>
internal sealed partial class StatsPanel : Border
{
    /// <summary>How wide it is beside the graph where there is room, and at the least.</summary>
    public const double Widest = 300, Narrowest = 280;

    /// <summary>In a window of its own and from this width on the lists stand side by side.</summary>
    public const double WideFrom = 900;

    /// <summary>From this width on there is room for the skills' names beside their numbers.</summary>
    private const double RoomyFrom = 480;

    private const double Side = 14, MostContent = 760, MostWide = 1280;

    private readonly ISkillLooks _looks;
    private readonly Button _settingsButton = IconButton(Sliders, "Stats Settings", "What counts as a burst and a mini burst, and which skills are Origin and Ring of Restraint");
    private readonly Button _move = IconButton(PopOut, "", null), _close = IconButton(Cross, "Close stats", null);
    private readonly StackPanel _settings = new() { Margin = new Thickness(0, 0, 8, 0) };
    private readonly ScrollViewer _settingsPage;
    private readonly FloatingCard _card = new(); // over a window of its own; beside the graph that has one
    private readonly ComboBox _originBox = Choice("Origin Skill"), _rorBox = Choice("Ring of Restraint");
    private readonly NumberBox _before = Seconds("Seconds before the burst", 0, StatChoices.MostBefore), _lasts = Seconds("Seconds Ring of Restraint lasts", 1, StatChoices.MostRorSeconds);
    private readonly DockPanel _beforeLine, _lastsLine;
    private readonly Border _only = new() { Margin = new Thickness(Side, 0, Side, 10), Padding = new Thickness(12, 5, 5, 5), CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1) };
    private readonly TextBlock _onlyWhat = Text("");
    private readonly Button _onlyWatch = new() { Content = "Watch in Recording", FontSize = 12, Margin = new Thickness(0, 0, 6, 0) };
    private readonly StackPanel _tiles = new() { Margin = new Thickness(Side, 0, Side, 12) }, _strip = new(), _bursts = new(), _focus = new(), _skills = new();
    private readonly StackPanel _parts = new(), _normal = new(), _normalList = new(), _summary = new();
    private readonly HashSet<string> _folded = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Action> _folds = new(StringComparer.Ordinal); // shows each section as folded or not
    private readonly CheckBox _leaveOut = Switch("Leave out time without damage");
    private readonly TextBlock _leaveOutSays = Text("");
    private readonly DockPanel _leaveOutLine;
    private readonly CheckBox _first = Switch("Only the first seconds of each burst");
    private readonly NumberBox _originSeconds = FirstSeconds("First seconds of Origin bursts"), _firstSeconds = FirstSeconds("First seconds of bursts");
    private readonly Border _originSwatch = Swatch(null), _firstSwatch = Swatch(null);
    private readonly StackPanel _firstNumbers = new() { Orientation = Orientation.Horizontal }, _burstList = new();
    private readonly StackPanel _minis = new(), _miniList = new(), _ignored = new(), _ignoredList = new();
    private readonly Border _burstFirst = new(), _miniFirst = new(); // the choice of first seconds stands in one of them
    private readonly StackPanel _onlyButtons = new() { Orientation = Orientation.Horizontal };
    private readonly ComboBox _buffBox = Choice("Buff to show");
    private readonly StackPanel _buffTimes = new(), _skillList = new();
    private readonly ComboBox _skillBox = Choice("How to show the skills");
    private readonly HashSet<(string? Buff, double? From)> _openTimes = []; // no moment: all times together
    private readonly StackPanel _burstChoice = new() { Margin = new Thickness(0, 0, 0, 8), Visibility = Visibility.Collapsed };
    private Action? _fillBurstChoice;
    private readonly ColumnDefinition _rightColumn = new() { Width = new GridLength(0) };
    private readonly StackPanel _content;
    private StatsPage? _page;
    private StatChoices _choices = new();
    private bool _filling, _alone, _wide, _roomy, _canPutBack = true;

    public StatsPanel(ISkillLooks looks)
    {
        _looks = looks;
        SetResourceReference(BackgroundProperty, "Theme.Panel");
        SetResourceReference(BorderBrushProperty, "Theme.Line");

        ToolTipService.SetShowOnDisabled(_move, true);
        _beforeLine = Line("Also Count It Up to This Long Before the Burst", _before);
        _beforeLine.ToolTip = "For classes that use Origin first and then start their burst.";
        _lastsLine = Line("Ring of Restraint Default", _lasts);
        _lastsLine.ToolTip = "How long it counts where its buff wasn't seen disappearing";
        var remembered = Note("Remembered for this character.");
        foreach (var line in new UIElement[] { _burstChoice, Line("Origin Skill", _originBox), _beforeLine, Line("Ring of Restraint", _rorBox), _lastsLine, remembered })
        {
            _settings.Children.Add(line);
        }
        _settings.SizeChanged += (_, _) => Card.Place(); // a line came or went
        _settingsPage = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Content = _settings };
        _originBox.SelectionChanged += (_, _) => Choose(c => c.Origin = Chosen(_originBox));
        _rorBox.SelectionChanged += (_, _) => Choose(c => c.Ror = Chosen(_rorBox));
        _before.ValueChanged += (_, _) => Choose(c => c.OriginBefore = _before.Value);
        _lasts.ValueChanged += (_, _) => Choose(c => c.RorSeconds = _lasts.Value);

        _buffBox.ToolTip = "Which buff to show";
        _buffBox.SelectionChanged += (_, _) => PickBuff();
        _focus.Children.Add(FocusSection());
        _skillBox.ItemsSource = SkillPicks;
        _skillBox.ToolTip = "How to show the skills";
        _skillBox.SelectionChanged += (_, _) => PickSkillsView();
        _skills.Children.Add(BoxSection("Skills", _skillBox, _skillList));

        _leaveOut.Click += (_, _) => LeaveOutWanted?.Invoke(_leaveOut.IsChecked == true);
        _leaveOutSays.TextWrapping = TextWrapping.Wrap;
        _leaveOutLine = Switched(_leaveOut, _leaveOutSays);
        _leaveOutLine.Margin = new Thickness(Side, 0, Side, 10);

        var whole = new Button { Content = "Whole Fight", ToolTip = "Show the stats of the whole fight again", FontSize = 12 };
        whole.Click += (_, _) => SectionWanted?.Invoke(null);
        _onlyWatch.Click += (_, _) => WatchWanted?.Invoke(_page!.Scope.Sections[0].From);
        _onlyButtons.Children.Add(_onlyWatch);
        _onlyButtons.Children.Add(whole);
        _onlyWhat.TextWrapping = TextWrapping.Wrap;
        _only.Child = new DockPanel { Children = { _onlyButtons, _onlyWhat } };

        _first.Click += (_, _) => TellFirst();
        _originSeconds.ValueChanged += (_, _) => TellFirst();
        _firstSeconds.ValueChanged += (_, _) => TellFirst();
        _bursts.Children.Add(BurstSection());
        _normal.Children.Add(Section(new StackPanel { Children = { Fold("Normal", _normalList), _normalList } }, 12));
        _minis.Children.Add(MiniSection());
        _parts.Children.Add(_bursts);
        _parts.Children.Add(_minis);
        _ignored.Children.Add(Section(new StackPanel { Children = { Fold("Ignored Bursts", _ignoredList), _ignoredList } }, 12));
        _parts.Children.Add(_normal);
        _parts.Children.Add(_ignored);
        var summary = Fold("Summary", _tiles);
        summary.Margin = new Thickness(Side, 0, Side, 8);
        _summary.Children.Add(summary);
        _summary.Children.Add(_tiles);

        var lists = new Grid
        {
            ColumnDefinitions = { new() { Width = new GridLength(1.15, GridUnitType.Star) }, _rightColumn },
            RowDefinitions = { new() { Height = GridLength.Auto }, new() { Height = GridLength.Auto }, new() { Height = GridLength.Auto } },
            Children = { _parts, _skills, _focus },
        };
        PlaceLists();
        _content = new StackPanel { MaxWidth = MostContent, VerticalAlignment = VerticalAlignment.Top, Children = { _only, _strip, _leaveOutLine, _summary, lists } };
        var scroller = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Content = _content };
        GentleScroll.Attach(scroller);
        var head = Head();
        DockPanel.SetDock(head, Dock.Top);
        Child = new Grid { Children = { new DockPanel { Children = { head, scroller } }, _card } };
        Alone = false;
        SizeChanged += (_, _) =>
        {
            FitWidth();
            _card.Place();
        };
    }

    /// <summary>The stats of a section of the fight alone are asked for, or of the whole fight again (null).</summary>
    public event Action<Span?>? SectionWanted;

    /// <summary>Other kinds of parts are to be counted.</summary>
    public event Action<PartKinds>? KindsWanted;

    /// <summary>The time without damage is to be left out, or counted.</summary>
    public event Action<bool>? LeaveOutWanted;

    /// <summary>Bursts are to be told by their first seconds or whole, and how many those are with Origin and without.</summary>
    public event Action<bool, double, double>? FirstWanted;

    /// <summary>The recording is to be shown from a moment of the fight.</summary>
    public event Action<double>? WatchWanted;

    /// <summary>The burst that begins at a moment is to be left out of the stats, or counted again.</summary>
    public event Action<double, bool>? IgnoreWanted;

    /// <summary>The player chose which skill is what; with all choices.</summary>
    public event Action<StatChoices>? ChoicesChanged;

    /// <summary>The player picked the buff to see each time of; empty for the bind.</summary>
    public event Action<string>? BuffPicked;

    /// <summary>The player picked how to show the skills.</summary>
    public event Action<SkillsView>? SkillsPicked;

    /// <summary>A section was folded to its head, or opened.</summary>
    public event Action<string, bool>? Folded;

    /// <summary>To a window of its own, or back beside the graph.</summary>
    public event Action? MoveWanted;

    public event Action? CloseWanted;

    /// <summary>Makes the choice of what counts as a burst, and what brings it up to date; asked for when the settings are first opened.</summary>
    public Func<(UIElement View, Action Fill)>? BurstChoice { get; init; }

    /// <summary>The card of the graph's window, where there is more room than in the panel; without one its own is used.</summary>
    public FloatingCard? BesideCard { get; init; }

    /// <summary>What the settings open in now.</summary>
    internal FloatingCard Card => _alone ? _card : BesideCard ?? _card;

    /// <summary>It fills a window of its own instead of standing beside the graph.</summary>
    public bool Alone
    {
        get => _alone;
        set
        {
            var changed = _alone != value;
            if (changed)
            {
                CloseSettings(); // they are in the window it leaves
            }
            _alone = value;
            BorderThickness = value ? default : new Thickness(1, 1, 0, 0);
            var what = value ? "Put back beside the graph" : "Open in a window of its own";
            SetIcon(_move, value ? PutBack : PopOut);
            AutomationProperties.SetName(_move, what);
            ShowMove();
            _close.Visibility = value ? Visibility.Collapsed : Visibility.Visible; // the window has its own
            FitWidth();
            if (changed && _page is { } page)
            {
                Fill(page); // beside the graph it is written shorter
            }
        }
    }

    /// <summary>There is room for it beside the graph.</summary>
    public bool CanPutBack
    {
        get => _canPutBack;
        set
        {
            _canPutBack = value;
            ShowMove();
        }
    }

    private void ShowMove()
    {
        _move.IsEnabled = !_alone || _canPutBack;
        _move.ToolTip = !_alone ? "Open in a window of its own"
            : _canPutBack ? "Put back beside the graph" : "Make the graph's window wider to put it back beside the graph";
    }

    private void FitWidth()
    {
        var (wide, roomy) = (_alone && ActualWidth >= WideFrom, _alone && ActualWidth >= RoomyFrom);
        if (wide == _wide && roomy == _roomy)
        {
            return;
        }
        (_wide, _roomy) = (wide, roomy);
        _content.MaxWidth = wide ? MostWide : MostContent;
        _rightColumn.Width = wide ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        PlaceLists();
        if (_page is { } page)
        {
            Fill(page);
        }
    }

    // One under the other, or the bursts and the buff beside each other over the skills.
    private void PlaceLists()
    {
        var beside = _wide && (_bursts.Visibility == Visibility.Visible || _minis.Visibility == Visibility.Visible || _normal.Visibility == Visibility.Visible || _ignored.Visibility == Visibility.Visible);
        (int Row, int Column) buff = beside ? (0, 1) : _wide ? (0, 0) : (2, 0);
        Grid.SetRow(_focus, buff.Row);
        Grid.SetColumn(_focus, buff.Column);
        Grid.SetRow(_skills, 1);
        Grid.SetColumnSpan(_skills, 2);
        Grid.SetColumnSpan(_parts, _wide ? 1 : 2);
    }

    /// <summary>What is shown now.</summary>
    internal StatsPage? Page => _page;

    /// <summary>Shows a fight, also in place of another one or with other choices.</summary>
    public void Show(StatsPage page)
    {
        var focused = IsKeyboardFocusWithin;
        var name = focused && System.Windows.Input.Keyboard.FocusedElement is Button had ? AutomationProperties.GetName(had) : null;
        (_page, _choices) = (page, Copy(page.Choices));
        FillChoices();
        Fill(page);
        _fillBurstChoice?.Invoke();
        if (focused && !IsKeyboardFocusWithin)
        {
            // What had the focus was drawn anew: it goes on from there.
            (Buttons(_content).FirstOrDefault(b => name is { Length: > 0 } && AutomationProperties.GetName(b) == name) ?? _settingsButton).Focus();
        }
    }

    private static IEnumerable<Button> Buttons(DependencyObject from) =>
        LogicalTreeHelper.GetChildren(from).OfType<DependencyObject>().SelectMany(child => child is Button button ? [button] : Buttons(child));

    private void Fill(StatsPage page)
    {
        ShowOnly(page);
        FillStrip(page);
        FillLeaveOut(page);
        _tiles.Children.Clear();
        FillSelection(page);
        FillBursts(page);
        FillNormal(page);
        FillIgnored(page);
        _folded.Clear();
        _folded.UnionWith(page.Folded);
        foreach (var show in _folds.Values)
        {
            show();
        }
        PlaceLists();
        FillFocus(page);
        FillSkills(page);
    }

    // In the colour of the lines around the section on the graph.
    private void ShowOnly(StatsPage page)
    {
        _only.Visibility = page.IsSection ? Visibility.Visible : Visibility.Collapsed;
        if (!page.IsSection)
        {
            return;
        }
        var color = page.Colors.Section;
        var soft = color.Clone();
        soft.Opacity = 0.16;
        (_only.BorderBrush, _only.Background) = (color, soft);
        var only = page.Scope.Sections[0];
        _onlyWhat.Text = $"Only {Called(only)}, highlighted on the graph";
        DockPanel.SetDock(_onlyButtons, _alone ? Dock.Right : Dock.Bottom); // beside the graph there is no room next to the words
        _onlyButtons.Margin = _alone ? default : new Thickness(0, 5, 0, 2);
        _onlyWatch.Visibility = page.Fight.Recording is not null ? Visibility.Visible : Visibility.Collapsed;
    }

    // A part by its name, any other section by its times.
    private string Called(Span section) =>
        (_page!.Whole.Parts.FirstOrDefault(p => p.Time == section) is { } part ? $"{StatsText.Name(part, _page.Whole.Bursts)}, " : "") + StatsText.Between(section);

    private DockPanel Head()
    {
        var title = Strong("Stats", 16);
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        _settingsButton.Click += (_, _) =>
        {
            if (_fillBurstChoice is null && BurstChoice?.Invoke() is var (view, fill))
            {
                var title = Strong("What Counts as a Burst", 13);
                title.Margin = new Thickness(0, 2, 0, 6);
                _burstChoice.Children.Add(title);
                _burstChoice.Children.Add(view);
                (_burstChoice.Visibility, _fillBurstChoice) = (Visibility.Visible, fill);
            }
            Card.Open(SettingsCard, "Stats Settings", 340, _settingsPage, _settingsButton.TranslatePoint(new Point(0, _settingsButton.ActualHeight + 4), (UIElement)Card.Parent), _settingsButton);
        };
        _move.Click += (_, _) => MoveWanted?.Invoke();
        _close.Click += (_, _) => CloseWanted?.Invoke();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Children = { _settingsButton, _move, _close } };
        DockPanel.SetDock(buttons, Dock.Right);
        return new DockPanel { Margin = new Thickness(Side, 10, Side, 8), Children = { buttons, title } };
    }

    private const string SettingsCard = "stats settings";

    /// <summary>Closes the settings, if they are open.</summary>
    public void CloseSettings()
    {
        if (Card.About == SettingsCard)
        {
            Card.Close();
        }
    }

    private void FillChoices()
    {
        var page = _page!;
        _filling = true;
        var skills = page.SkillIds.Where(id => !BurstWindows.IsBurstButton(id)).ToList();
        FillBox(_originBox, skills, _choices.Origin);
        FillBox(_rorBox, [.. skills.Union(page.BuffIds.Where(id => !BurstCooldowns.IsBurstBuff(id)))], _choices.Ror);
        _before.Value = _choices.OriginBefore;
        _lasts.Value = _choices.RorSeconds;
        _filling = false;
        ShowLines();
    }

    private void FillBox(ComboBox box, IReadOnlyList<string> ids, string? chosen)
    {
        // Another fight may not have it: the choice stays.
        var here = chosen is null || ids.Contains(chosen);
        List<StatsPick> picks = [new(null, "Not chosen", null), .. (here ? ids : [.. ids, chosen!]).Select(id => new StatsPick(id, _looks.Name(id, _page!.Fight), _looks.Picture(id, _page!.Fight)))];
        if (box.ItemsSource is not List<StatsPick> now || !now.SequenceEqual(picks))
        {
            box.ItemsSource = picks;
        }
        box.SelectedIndex = picks.FindIndex(p => p.Id == chosen);
    }

    private void ShowLines()
    {
        _beforeLine.Visibility = _choices.Origin is null ? Visibility.Collapsed : Visibility.Visible;
        _lastsLine.Visibility = _choices.Ror is { } ror && (!_page!.BuffIds.Contains(ror) || _page.SkillIds.Contains(ror)) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Choose(Action<StatChoices> change)
    {
        if (_filling)
        {
            return;
        }
        var choices = Copy(_choices);
        change(choices);
        _choices = choices;
        ShowLines();
        ChoicesChanged?.Invoke(Copy(choices));
    }

    private static string? Chosen(ComboBox box) => (box.SelectedItem as StatsPick)?.Id;

    private static StatChoices Copy(StatChoices from) =>
        new() { Origin = from.Origin, OriginBefore = from.OriginBefore, Ror = from.Ror, RorSeconds = from.RorSeconds };

    private static NumberBox Seconds(string label, double least, double most)
    {
        var box = new NumberBox { Minimum = least, Maximum = most, SmallChange = 1, Unit = " s", Label = label };
        AutomationProperties.SetName(box, label);
        return box;
    }

    private static NumberBox FirstSeconds(string label)
    {
        var box = Seconds(label, Counting.Fewest, Counting.Most);
        (box.Unit, box.MinWidth) = ("", 30);
        return box;
    }

    private static DockPanel Line(string what, FrameworkElement box)
    {
        var text = Text(what);
        (text.TextWrapping, text.Margin) = (TextWrapping.Wrap, new Thickness(0, 0, 8, 0));
        DockPanel.SetDock(box, Dock.Right);
        return new DockPanel { Margin = new Thickness(0, 4, 0, 4), Children = { box, text } };
    }
}
