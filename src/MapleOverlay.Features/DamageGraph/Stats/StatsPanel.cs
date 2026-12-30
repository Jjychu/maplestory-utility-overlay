using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using MapleOverlay.Features.Common;
using MapleOverlay.Features.DamageGraph.Graph;
using static MapleOverlay.Features.DamageGraph.Stats.StatsParts;

namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>What the stats panel shows.</summary>
/// <param name="Whole">The numbers of the whole fight: the list of its parts is always of these.</param>
/// <param name="Stats">Those of the section that is looked at alone, else the same.</param>
/// <param name="SkillIds">The skills used in the fight.</param>
/// <param name="BuffIds">The buffs seen in it.</param>
/// <param name="Picked">The time of the part that is marked on the graph; null for none.</param>
/// <param name="Buff">The buff the player picked to see each time of, empty for the bind; null if they picked none yet.</param>
internal sealed record StatsPage(SavedFight Fight, FightStats Whole, FightStats Stats, StatChoices Choices,
    IReadOnlyList<string> SkillIds, IReadOnlyList<string> BuffIds, GraphColors Colors, Span? Picked, string? Buff = null)
{
    public bool IsSection => Stats.Sections.Count > 0;
}

/// <summary>
/// The fight in numbers, beside its graph or in a window of its own: the main numbers, the parts of the fight, the skills and the buffs. What is
/// picked is the graph's to say: the panel only asks for it. In a window of its own the parts stand in a row, to switch on and off. The settings and the place on the page stay when other numbers are shown.
/// </summary>
internal sealed partial class StatsPanel : Border
{
    /// <summary>How wide it is beside the graph where there is room, and at the least.</summary>
    public const double Widest = 300, Narrowest = 280;

    /// <summary>In a window of its own and from this width on it also compares the bursts, and the lists stand side by side.</summary>
    public const double WideFrom = 900;

    private const double Side = 14, MostContent = 760, MostWide = 1280;

    private readonly ISkillLooks _looks;
    private readonly Button _settingsButton = IconButton(Sliders, "Stats settings", "What counts as a burst and a mini burst, and which skills are Origin and Ring of Restraint");
    private readonly Button _move = IconButton(PopOut, "", null), _close = IconButton(Cross, "Close stats", null);
    private readonly Border _settings = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(Side, 0, Side, 12), Padding = new Thickness(12, 8, 12, 8), CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1) };
    private readonly ComboBox _originBox = Choice("Origin skill"), _rorBox = Choice("Ring of Restraint");
    private readonly NumberBox _before = Seconds("Seconds before the burst", 0, StatChoices.MostBefore), _lasts = Seconds("Seconds Ring of Restraint lasts", 1, StatChoices.MostRorSeconds);
    private readonly DockPanel _beforeLine, _lastsLine;
    private readonly Border _only = new() { Margin = new Thickness(Side, 0, Side, 10), Padding = new Thickness(12, 5, 5, 5), CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1) };
    private readonly TextBlock _onlyWhat = Text("", "Theme.AccentBright");
    private readonly StackPanel _tiles = new() { Margin = new Thickness(Side, 0, Side, 12) }, _strip = new(), _detail = new(), _split = new(), _compare = new(), _focus = new(), _parts = new(), _skills = new(), _buffs = new();
    private readonly StackPanel _left = new(), _right = new();
    private readonly Border _partsHead;
    private readonly StackPanel _buffQuick = new() { Orientation = Orientation.Horizontal };
    private readonly ComboBox _buffBox = Choice("Buff to show");
    private readonly StackPanel _buffTimes = new();
    private readonly StackPanel _burstChoice = new() { Margin = new Thickness(0, 0, 0, 8), Visibility = Visibility.Collapsed };
    private Action? _fillBurstChoice;
    private readonly ColumnDefinition _rightColumn = new() { Width = new GridLength(0) };
    private readonly StackPanel _content;
    private readonly List<(PartFilter Filter, Button Button)> _filters = [];
    private StatsPage? _page;
    private StatChoices _choices = new();
    private PartFilter _filter;
    private bool _filling, _turned /* the times of the buff are not as folded as they are at first */, _alone, _wide, _canPutBack = true;

    public StatsPanel(ISkillLooks looks)
    {
        _looks = looks;
        SetResourceReference(BackgroundProperty, "Theme.Panel");
        SetResourceReference(BorderBrushProperty, "Theme.Line");

        ToolTipService.SetShowOnDisabled(_move, true);
        _beforeLine = Line("Also count it up to this long before the burst", _before);
        _beforeLine.ToolTip = "For classes that use Origin first and then start their burst.";
        _lastsLine = Line("Ring of Restraint lasts", _lasts);
        var remembered = Note("Remembered for this character.");
        _settings.Child = new StackPanel { Children = { _burstChoice, Line("Origin skill", _originBox), _beforeLine, Line("Ring of Restraint", _rorBox), _lastsLine, remembered } };
        _settings.SetResourceReference(BackgroundProperty, "Theme.Card");
        _settings.SetResourceReference(BorderBrushProperty, "Theme.Line");
        _originBox.SelectionChanged += (_, _) => Choose(c => c.Origin = Chosen(_originBox));
        _rorBox.SelectionChanged += (_, _) => Choose(c => c.Ror = Chosen(_rorBox));
        _before.ValueChanged += (_, _) => Choose(c => c.OriginBefore = _before.Value);
        _lasts.ValueChanged += (_, _) => Choose(c => c.RorSeconds = _lasts.Value);

        _buffBox.ToolTip = "Which buff to show";
        _buffBox.SelectionChanged += (_, _) => PickBuff();
        _focus.Children.Add(FocusSection());

        var whole = new Button { Content = "Whole fight", ToolTip = "Show the stats of the whole fight again", FontSize = 12 };
        whole.Click += (_, _) => SectionsWanted?.Invoke([]);
        DockPanel.SetDock(whole, Dock.Right);
        _onlyWhat.TextTrimming = TextTrimming.CharacterEllipsis;
        _only.Child = new DockPanel { Children = { whole, _onlyWhat } };
        _only.SetResourceReference(BackgroundProperty, "Theme.AccentSoft");
        _only.SetResourceReference(BorderBrushProperty, "Theme.AccentLine");

        _partsHead = PartsHead();
        Grid.SetRow(_right, 1);
        var lists = new Grid
        {
            ColumnDefinitions = { new() { Width = new GridLength(1.15, GridUnitType.Star) }, _rightColumn },
            RowDefinitions = { new() { Height = GridLength.Auto }, new() { Height = GridLength.Auto } },
            Children = { _left, _right },
        };
        _content = new StackPanel { MaxWidth = MostContent, VerticalAlignment = VerticalAlignment.Top, Children = { _settings, _strip, _only, _tiles, _detail, _split, _compare, lists } };
        var scroller = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Content = _content };
        GentleScroll.Attach(scroller);
        var head = Head();
        DockPanel.SetDock(head, Dock.Top);
        Child = new DockPanel { Children = { head, scroller } };
        PlaceLists();
        Alone = false;
        SizeChanged += (_, _) => FitWidth();
    }

    /// <summary>A part of the fight was clicked, to be marked; null if it was marked already.</summary>
    public event Action<Span?>? PartWanted;

    /// <summary>The stats of some parts alone are asked for, taken together and in the order of time, or of the whole fight again (none).</summary>
    public event Action<IReadOnlyList<Span>>? SectionsWanted;

    /// <summary>The recording is to be shown from a moment of the fight.</summary>
    public event Action<double>? WatchWanted;

    /// <summary>The player chose which skill is what; with all choices.</summary>
    public event Action<StatChoices>? ChoicesChanged;

    /// <summary>The player picked the buff to see each time of; empty for the bind.</summary>
    public event Action<string>? BuffPicked;

    /// <summary>To a window of its own, or back beside the graph.</summary>
    public event Action? MoveWanted;

    public event Action? CloseWanted;

    /// <summary>Makes the choice of what counts as a burst, and what brings it up to date; asked for when the settings are first opened.</summary>
    public Func<(UIElement View, Action Fill)>? BurstChoice { get; init; }

    /// <summary>It fills a window of its own instead of standing beside the graph.</summary>
    public bool Alone
    {
        get => _alone;
        set
        {
            var changed = _alone != value;
            _alone = value;
            BorderThickness = value ? default : new Thickness(1, 1, 0, 0);
            var what = value ? "Put back beside the graph" : "Open in a window of its own";
            SetIcon(_move, value ? PutBack : PopOut);
            AutomationProperties.SetName(_move, what);
            ShowMove();
            _close.Visibility = value ? Visibility.Collapsed : Visibility.Visible; // the window has its own
            FitWidth();
            if (changed)
            {
                PlaceLists();
            }
            if (changed && _page is { } page)
            {
                Fill(page); // beside the graph there is less of everything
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
        _move.ToolTip = !_alone ? "Open in a window of its own. Made wide, that also compares the bursts side by side"
            : _canPutBack ? "Put back beside the graph" : "Make the graph's window wider to put it back beside the graph";
    }

    private void FitWidth()
    {
        var wide = _alone && ActualWidth >= WideFrom;
        if (wide == _wide)
        {
            return;
        }
        _wide = wide;
        _content.MaxWidth = wide ? MostWide : MostContent;
        _rightColumn.Width = wide ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        Grid.SetColumn(_right, wide ? 1 : 0);
        Grid.SetRow(_right, wide ? 0 : 1);
        if (_page is { } page)
        {
            Fill(page);
        }
    }

    // Beside the graph the list of the parts leads; in a window they are in a row on top, and the buff has the place beside the skills.
    private void PlaceLists()
    {
        _left.Children.Clear();
        _right.Children.Clear();
        foreach (var list in _alone ? [_skills] : new UIElement[] { _focus, _partsHead, _parts })
        {
            _left.Children.Add(list);
        }
        foreach (var list in _alone ? new UIElement[] { _focus, _buffs } : [_skills, _buffs])
        {
            _right.Children.Add(list);
        }
    }

    /// <summary>What is shown now.</summary>
    internal StatsPage? Page => _page;

    /// <summary>Shows a fight, also in place of another one or with other choices.</summary>
    public void Show(StatsPage page)
    {
        var (before, focused) = (_page?.Picked, IsKeyboardFocusWithin);
        (_page, _choices) = (page, Copy(page.Choices));
        FillChoices();
        Fill(page);
        _fillBurstChoice?.Invoke();
        if (page.Picked != before)
        {
            FindPicked();
        }
        if (focused && !IsKeyboardFocusWithin)
        {
            // What had the focus was drawn anew: the picked part goes on from there.
            (page.Picked is { } on && RowOf(on) is { } row ? row.Button : _settingsButton).Focus();
        }
    }

    private void Fill(StatsPage page)
    {
        _only.Visibility = page.IsSection && !_alone ? Visibility.Visible : Visibility.Collapsed; // in a window the row of parts tells
        _onlyWhat.Text = page.IsSection ? $"Only {Called(page.Stats.Sections)}" : "";
        FillStrip(page);
        FillTiles(page);
        FillDetail(page);
        FillSplit(page);
        FillCompare(page);
        FillFocus(page);
        FillParts(page);
        FillSkills(page);
        FillBuffs(page);
    }

    /// <summary>Marks another part of the fight, or none.</summary>
    public void Pick(Span? part)
    {
        _page = _page! with { Picked = part };
        ShowPicked();
        FindPicked();
    }

    // Brings the picked part into view, whatever is listed now.
    private void FindPicked()
    {
        if (_alone || _page!.Picked is not { } picked)
        {
            return;
        }
        if (_page.Whole.Parts.FirstOrDefault(p => p.Time == picked) is { } part && !Fits(part.Kind))
        {
            Filter(PartFilter.All);
        }
        Dispatcher.BeginInvoke(() => RowOf(picked)?.Box.BringIntoView(), DispatcherPriority.Loaded); // once it is laid out
    }

    // A part by its name, any other section by its times.
    private string Called(IReadOnlyList<Span> sections)
    {
        var parts = sections.Select(s => _page!.Whole.Parts.FirstOrDefault(p => p.Time == s)).ToList();
        return sections is not [var only] ? string.Join(" + ", parts.Select((p, i) => p is null ? StatsText.Between(sections[i]) : StatsText.Name(p, _page!.Whole.Bursts)))
            : parts[0] is { } part ? $"{StatsText.Name(part, _page!.Whole.Bursts)}, {StatsText.Between(only)}" : StatsText.Between(only);
    }

    private DockPanel Head()
    {
        var title = Strong("Stats", 16);
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        _settingsButton.Click += (_, _) =>
        {
            var open = _settings.Visibility != Visibility.Visible;
            if (open && _fillBurstChoice is null && BurstChoice?.Invoke() is var (view, fill))
            {
                var title = Strong("What counts as a burst", 13);
                title.Margin = new Thickness(0, 2, 0, 6);
                _burstChoice.Children.Add(title);
                _burstChoice.Children.Add(view);
                (_burstChoice.Visibility, _fillBurstChoice) = (Visibility.Visible, fill);
            }
            _settings.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            Press(_settingsButton, open);
        };
        _move.Click += (_, _) => MoveWanted?.Invoke();
        _close.Click += (_, _) => CloseWanted?.Invoke();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Children = { _settingsButton, _move, _close } };
        DockPanel.SetDock(buttons, Dock.Right);
        return new DockPanel { Margin = new Thickness(Side, 10, Side, 8), Children = { buttons, title } };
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
        List<StatsPick> picks = [new(null, "Not chosen", null), .. (here ? ids : [.. ids, chosen!]).Select(id => new StatsPick(id, _looks.Name(id, _page!.Fight), _looks.Picture(id)))];
        if (box.ItemsSource is not List<StatsPick> now || !now.SequenceEqual(picks))
        {
            box.ItemsSource = picks;
        }
        box.SelectedIndex = picks.FindIndex(p => p.Id == chosen);
    }

    private void ShowLines()
    {
        _beforeLine.Visibility = _choices.Origin is null ? Visibility.Collapsed : Visibility.Visible;
        _lastsLine.Visibility = _choices.Ror is { } ror && !_page!.BuffIds.Contains(ror) ? Visibility.Visible : Visibility.Collapsed;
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

    private static DockPanel Line(string what, FrameworkElement box)
    {
        var text = Text(what);
        (text.TextWrapping, text.Margin) = (TextWrapping.Wrap, new Thickness(0, 0, 8, 0));
        DockPanel.SetDock(box, Dock.Right);
        return new DockPanel { Margin = new Thickness(0, 4, 0, 4), Children = { box, text } };
    }
}
