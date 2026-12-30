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
internal sealed record StatsPage(SavedFight Fight, FightStats Whole, FightStats Stats, StatChoices Choices,
    IReadOnlyList<string> SkillIds, IReadOnlyList<string> BuffIds, GraphColors Colors, Span? Picked)
{
    public bool IsSection => Stats.Section is not null;
}

/// <summary>
/// The fight in numbers, beside its graph or in a window of its own: the main numbers, the parts of the fight, the skills and the buffs. What is
/// picked is the graph's to say: the panel only asks for it. The settings and the place on the page stay when other numbers are shown.
/// </summary>
internal sealed partial class StatsPanel : Border
{
    /// <summary>How wide it is beside the graph where there is room, and at the least.</summary>
    public const double Widest = 468, Narrowest = 340;

    private const double Side = 14, MostContent = 760;

    private readonly ISkillLooks _looks;
    private readonly Button _settingsButton = IconButton(Sliders, "Stats settings", "Which skill is Origin, and which is Ring of Restraint");
    private readonly Button _move = IconButton(PopOut, "", null), _close = IconButton(Cross, "Close stats", null);
    private readonly Border _settings = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(Side, 0, Side, 12), Padding = new Thickness(12, 8, 12, 8), CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1) };
    private readonly ComboBox _originBox = Choice("Origin skill"), _rorBox = Choice("Ring of Restraint");
    private readonly NumberBox _before = Seconds("Seconds before the burst", 0, StatChoices.MostBefore), _lasts = Seconds("Seconds Ring of Restraint lasts", 1, StatChoices.MostRorSeconds);
    private readonly DockPanel _beforeLine, _lastsLine;
    private readonly Border _only = new() { Margin = new Thickness(Side, 0, Side, 10), Padding = new Thickness(12, 5, 5, 5), CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1) };
    private readonly TextBlock _onlyWhat = Text("", "Theme.AccentBright");
    private readonly StackPanel _tiles = new() { Margin = new Thickness(Side, 0, Side, 12) }, _parts = new(), _skills = new(), _buffs = new();
    private readonly List<(PartFilter Filter, Button Button)> _filters = [];
    private StatsPage? _page;
    private StatChoices _choices = new();
    private PartFilter _filter;
    private bool _filling, _alone;

    public StatsPanel(ISkillLooks looks)
    {
        _looks = looks;
        SetResourceReference(BackgroundProperty, "Theme.Panel");
        SetResourceReference(BorderBrushProperty, "Theme.Line");

        _beforeLine = Line("Also count it up to this long before the burst", _before);
        _beforeLine.ToolTip = "For classes that use Origin first and then start their burst.";
        _lastsLine = Line("Ring of Restraint lasts", _lasts);
        var remembered = Note("Remembered for this character.");
        _settings.Child = new StackPanel { Children = { Line("Origin skill", _originBox), _beforeLine, Line("Ring of Restraint", _rorBox), _lastsLine, remembered } };
        _settings.SetResourceReference(BackgroundProperty, "Theme.Card");
        _settings.SetResourceReference(BorderBrushProperty, "Theme.Line");
        _originBox.SelectionChanged += (_, _) => Choose(c => c.Origin = Chosen(_originBox));
        _rorBox.SelectionChanged += (_, _) => Choose(c => c.Ror = Chosen(_rorBox));
        _before.ValueChanged += (_, _) => Choose(c => c.OriginBefore = _before.Value);
        _lasts.ValueChanged += (_, _) => Choose(c => c.RorSeconds = _lasts.Value);

        var whole = new Button { Content = "Whole fight", ToolTip = "Show the stats of the whole fight again", FontSize = 12 };
        whole.Click += (_, _) => SectionWanted?.Invoke(null);
        DockPanel.SetDock(whole, Dock.Right);
        _onlyWhat.TextTrimming = TextTrimming.CharacterEllipsis;
        _only.Child = new DockPanel { Children = { whole, _onlyWhat } };
        _only.SetResourceReference(BackgroundProperty, "Theme.AccentSoft");
        _only.SetResourceReference(BorderBrushProperty, "Theme.AccentLine");

        var page = new StackPanel { MaxWidth = MostContent, VerticalAlignment = VerticalAlignment.Top, Children = { _settings, _only, _tiles, PartsHead(), _parts, _skills, _buffs } };
        var scroller = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Content = page };
        GentleScroll.Attach(scroller);
        var head = Head();
        DockPanel.SetDock(head, Dock.Top);
        Child = new DockPanel { Children = { head, scroller } };
        Alone = false;
    }

    /// <summary>A part of the fight was clicked, to be marked; null if it was marked already.</summary>
    public event Action<Span?>? PartWanted;

    /// <summary>The stats of one part alone are asked for, or of the whole fight again (null).</summary>
    public event Action<Span?>? SectionWanted;

    /// <summary>The recording is to be shown from a moment of the fight.</summary>
    public event Action<double>? WatchWanted;

    /// <summary>The player chose which skill is what; with all choices.</summary>
    public event Action<StatChoices>? ChoicesChanged;

    /// <summary>To a window of its own, or back beside the graph.</summary>
    public event Action? MoveWanted;

    public event Action? CloseWanted;

    /// <summary>It fills a window of its own instead of standing beside the graph.</summary>
    public bool Alone
    {
        get => _alone;
        set
        {
            _alone = value;
            BorderThickness = value ? default : new Thickness(1, 1, 0, 0);
            var what = value ? "Put back beside the graph" : "Open in a window of its own";
            SetIcon(_move, value ? PutBack : PopOut);
            _move.ToolTip = what;
            AutomationProperties.SetName(_move, what);
            _close.Visibility = value ? Visibility.Collapsed : Visibility.Visible; // the window has its own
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
        _only.Visibility = page.IsSection ? Visibility.Visible : Visibility.Collapsed;
        _onlyWhat.Text = page.Stats.Section is { } section ? $"Only {Called(section)}" : "";
        FillTiles(page);
        FillParts(page);
        FillSkills(page);
        FillBuffs(page);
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
        if (_page!.Picked is not { } picked)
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
    private string Called(Span section) =>
        _page!.Whole.Parts.FirstOrDefault(p => p.Time == section) is { } part ? $"{StatsText.Name(part)}, {StatsText.Between(section)}" : StatsText.Between(section);

    private DockPanel Head()
    {
        var title = Strong("Stats", 16);
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        _settingsButton.Click += (_, _) =>
        {
            var open = _settings.Visibility != Visibility.Visible;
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
