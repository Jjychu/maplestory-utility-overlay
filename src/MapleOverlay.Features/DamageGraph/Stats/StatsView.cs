using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using MapleOverlay.Features.Common;
using MapleOverlay.Features.DamageGraph.Graph;

namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>
/// The groups of numbers, one under the other, each to fold. The groups and the choices in them stay when other numbers
/// are shown: only what stands in them is built anew, so nothing folds, jumps or lets go while a choice is changed.
/// </summary>
internal sealed partial class StatsView : StackPanel
{
    private readonly ISkillLooks _looks;
    private readonly List<(Button Button, Span Time)> _times = [];
    private readonly StackPanel _overview = new(), _shares = new(), _bursts = new(), _binds = new(), _ror = new(), _skills = new(), _boss = new(), _compared = new();
    private readonly Expander _bossGroup;
    private readonly ComboBox _originBox = StatsParts.Choice("Origin skill"), _rorBox = StatsParts.Choice("Ring of Restraint");
    private readonly NumberBox _before = Seconds("Seconds before the burst", 0, StatChoices.MostBefore), _lasts = Seconds("Seconds Ring of Restraint lasts", 1, StatChoices.MostRorSeconds);
    private readonly StackPanel _beforeLine, _lastsLine;
    private StatsPage? _page;
    private StatChoices _choices = new();
    private Span? _on;
    private bool _filling;

    public StatsView(ISkillLooks looks)
    {
        _looks = looks;
        _beforeLine = Line("Also count it up to", _before, "before the burst");
        _beforeLine.ToolTip = "For classes that use Origin first and then start their burst.";
        _lastsLine = Line("Lasts", _lasts);
        Group("Overview", _overview);
        Group("Burst", _shares, Choices(Line("Origin skill", _originBox), _beforeLine), _bursts);
        Group("Bind", _binds);
        Group("Ring of Restraint", Choices(Line("Skill or buff", _rorBox), _lastsLine), _ror);
        Group("Skills and wasted time", _skills);
        _bossGroup = Group("Boss", _boss);
        Group("Compared with past fights", _compared);
        _originBox.SelectionChanged += (_, _) => Choose(c => c.Origin = Picked(_originBox));
        _rorBox.SelectionChanged += (_, _) => Choose(c => c.Ror = Picked(_rorBox));
        _before.ValueChanged += (_, _) => Choose(c => c.OriginBefore = _before.Value);
        _lasts.ValueChanged += (_, _) => Choose(c => c.RorSeconds = _lasts.Value);
    }

    /// <summary>A time was clicked; null when it was clicked again or isn't there any more.</summary>
    public event Action<Span?>? Pointed;

    public event Action<StatChoices>? ChoicesChanged;

    /// <summary>Shows a fight's numbers.</summary>
    /// <param name="another">It is another fight than before.</param>
    public void Show(StatsPage page, bool another)
    {
        (_page, _choices) = (page, Copy(page.Choices));
        _times.Clear();
        foreach (var part in new[] { _overview, _shares, _bursts, _binds, _ror, _skills, _boss })
        {
            part.Children.Clear();
        }
        FillChoices();
        FillOverview(page);
        FillShares(page);
        FillBursts(page);
        FillBinds(page);
        FillRor(page);
        FillSkills(page);
        FillBoss(page);
        if (another)
        {
            ShowComparison(null);
        }
        if (_on is { } on && (another || !_times.Exists(t => t.Time == on)))
        {
            LetGo();
        }
        MarkTimes();
    }

    /// <summary>Points at nothing any more.</summary>
    public void LetGo()
    {
        if (_on is not null)
        {
            Point(null);
        }
    }

    private void Point(Span? time)
    {
        _on = time;
        MarkTimes();
        Pointed?.Invoke(time);
    }

    private void MarkTimes()
    {
        foreach (var (button, time) in _times)
        {
            var on = time == _on;
            button.SetResourceReference(BackgroundProperty, on ? "Theme.AccentSoft" : "Theme.Hover");
            button.SetResourceReference(Control.BorderBrushProperty, on ? "Theme.Accent" : "Theme.Hover");
            AutomationProperties.SetItemStatus(button, on ? "Shown on the graph" : "");
        }
    }

    /// <summary>Something with a time that is shown on the graph when clicked.</summary>
    /// <param name="what">What a screen reader calls it, before the time.</param>
    private Button TimeButton(Span time, string what, UIElement? content = null)
    {
        var button = new Button
        {
            Content = content ?? new TextBlock { Text = StatsText.Between(time), FontSize = 12 }, Padding = new Thickness(6, 1, 6, 1),
            Cursor = Cursors.Hand, ToolTip = "Show on the graph", HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(button, $"{what}, {StatsText.Between(time)}");
        button.MouseEnter += (_, _) => button.SetResourceReference(Control.ForegroundProperty, "Theme.Accent");
        button.MouseLeave += (_, _) => button.ClearValue(Control.ForegroundProperty);
        button.Click += (_, _) => Point(_on == time ? null : time);
        _times.Add((button, time));
        return button;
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

    private static string? Picked(ComboBox box) => (box.SelectedItem as StatsPick)?.Id;

    private static StatChoices Copy(StatChoices from) =>
        new() { Origin = from.Origin, OriginBefore = from.OriginBefore, Ror = from.Ror, RorSeconds = from.RorSeconds };

    private Expander Group(string name, params UIElement[] parts)
    {
        var body = new StackPanel();
        foreach (var part in parts)
        {
            body.Children.Add(part);
        }
        var group = new Expander { Header = name, IsExpanded = true, Content = body };
        group.SetResourceReference(StyleProperty, "CompactSection");
        AutomationProperties.SetName(group, name);
        Children.Add(group);
        return group;
    }

    private static NumberBox Seconds(string label, double least, double most)
    {
        var box = new NumberBox { Minimum = least, Maximum = most, SmallChange = 1, Unit = " s", Label = label, Margin = new Thickness(6, 0, 6, 0) };
        AutomationProperties.SetName(box, label);
        return box;
    }

    private static StackPanel Line(string before, FrameworkElement box, string? after = null)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 18, 4), Children = { StatsParts.Text(before), box } };
        box.Margin = new Thickness(8, 0, 8, 0);
        if (after is not null)
        {
            line.Children.Add(StatsParts.Text(after));
        }
        return line;
    }

    private static WrapPanel Choices(params UIElement[] lines)
    {
        var panel = StatsParts.Facts(lines);
        panel.Margin = new Thickness(0, 4, 0, 4);
        return panel;
    }
}
