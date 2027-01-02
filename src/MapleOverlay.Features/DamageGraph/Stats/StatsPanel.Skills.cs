using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using MapleOverlay.Features.DamageGraph.Graph;
using static MapleOverlay.Features.DamageGraph.Stats.StatsParts;

namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>The ways to show the skills.</summary>
public enum SkillsView
{
    /// <summary>How the uses came about.</summary>
    Bars,
    Table,

    /// <summary>The uses in each burst and mini burst.</summary>
    PerBurst,

    /// <summary>Every use over the fight.</summary>
    Timeline,

    /// <summary>How soon after coming ready they were used.</summary>
    Speed,
}

/// <summary>The skills, in the way the box beside their title says.</summary>
internal sealed partial class StatsPanel
{
    private const double LineHeight = 26, ShortName = 52;

    private const string NoReadyTimes = "Which uses came from skips and how long skills waited isn't known: this fight was logged before the app kept that.";

    private static readonly List<StatsPick> SkillPicks =
    [
        new(nameof(SkillsView.Bars), "Bars", null), new(nameof(SkillsView.Table), "Table", null), new(nameof(SkillsView.PerBurst), "Per burst", null),
        new(nameof(SkillsView.Timeline), "Timeline", null), new(nameof(SkillsView.Speed), "Speed", null),
    ];

    private static readonly (string Name, Brush Color)[]
        Ways = [("Natural CD", Solid("#4B9BF0")), ("From Skips", Solid("#E05A8A")), ("Not Seen", Solid("#8A90A0"))],
        Speeds = [("<1 s", Solid("#B9D6FB")), ("1–2 s", Solid("#7FB4F5")), ("2–5 s", Solid("#3F7FD0")), (">5 s", Solid("#24528F"))];

    private static readonly Brush Charged = Solid("#2BB39A");

    private static SolidColorBrush Solid(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    private void PickSkillsView()
    {
        if (_filling || _skillBox.SelectedIndex < 0)
        {
            return;
        }
        var view = (SkillsView)_skillBox.SelectedIndex;
        _page = _page! with { Skills = view };
        FillSkills(_page);
        SkillsPicked?.Invoke(view);
    }

    private void FillSkills(StatsPage page)
    {
        _skills.Visibility = page.IsNothing ? Visibility.Collapsed : Visibility.Visible;
        _skillList.Children.Clear();
        _filling = true;
        _skillBox.SelectedIndex = Enum.IsDefined(page.Skills) ? (int)page.Skills : 0;
        _filling = false;
        if (page.IsNothing)
        {
            return;
        }
        var stats = page.Stats;
        if (stats.Skills.Count == 0)
        {
            _skillList.Children.Add(Text(page.Kinds != PartKinds.All ? "No skill was used in what is selected." : $"No skill was logged in this {page.Of}.", "Theme.Muted"));
            return;
        }
        var view = (SkillsView)_skillBox.SelectedIndex;
        switch (view)
        {
            case SkillsView.Table:
                FillSkillTable(page);
                break;
            case SkillsView.PerBurst:
                FillPerBurst(page);
                break;
            case SkillsView.Timeline:
                FillTimeline(page);
                break;
            case SkillsView.Speed when stats.HasReadyTimes:
                FillSpeed(page);
                break;
            case SkillsView.Speed:
                break; // nothing is known of it
            default:
                FillSkillBars(page);
                break;
        }
        if (!stats.HasReadyTimes && view != SkillsView.PerBurst)
        {
            _skillList.Children.Add(Note(NoReadyTimes));
        }
    }

    // Uses, how they came about, and the average wait.
    private void FillSkillBars(StatsPage page)
    {
        var known = page.Stats.HasReadyTimes;
        foreach (var skill in page.Stats.Skills)
        {
            AddBar(page, skill, $"{skill.Uses}", known && !skill.HasCharges ? [skill.OffCooldown ?? 0, skill.FromSkips ?? 0, skill.NotSeen ?? 0] : null, Ways);
        }
        if (known)
        {
            _skillList.Children.Add(Legend(ShownWays(page)));
        }
    }

    // How soon the skills were used once they were ready.
    private void FillSpeed(StatsPage page)
    {
        foreach (var skill in page.Stats.Skills)
        {
            AddBar(page, skill, null, skill.Waits is { } w ? [w.Within1, w.Within2, w.Within5, w.Over5] : [], Speeds);
        }
        _skillList.Children.Add(Legend(Speeds));
    }

    /// <param name="counts">Null for no bar.</param>
    private void AddBar(StatsPage page, SkillStats skill, string? uses, int[]? counts, (string Name, Brush Color)[] pieces)
    {
        var named = Named(_looks.Name(skill.Id, page.Fight), _looks.Picture(skill.Id, page.Fight));
        if (uses is not null)
        {
            // Right after the name, which gives way to it.
            var number = Strong(uses, 13);
            number.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(number, Dock.Right);
            named.Children.Insert(0, number);
        }
        named.HorizontalAlignment = HorizontalAlignment.Left;
        var row = new DockPanel();
        if (counts is not null)
        {
            var seconds = Strong(StatsText.Wait(skill.Waits?.Average), 12);
            seconds.Margin = new Thickness(4, 0, 0, 0);
            var wait = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent, ToolTip = AboutWait(skill), Margin = new Thickness(8, 0, 0, 0), Children = { Text("wait", "Theme.Muted"), seconds } };
            DockPanel.SetDock(wait, Dock.Right);
            row.Children.Add(wait);
        }
        row.Children.Add(named);
        var box = new StackPanel { Margin = new Thickness(0, 0, 0, 9), Background = Brushes.Transparent, Children = { row } };
        if (counts is not null)
        {
            var says = counts.Sum() == 0 ? "It wasn't seen coming ready before any use." : string.Join(", ", counts.Select((c, i) => (Count: c, pieces[i].Name)).Where(c => c.Count > 0).Select(c => $"{c.Name}: {c.Count}"));
            var bar = new SplitBar([.. counts.Select((c, i) => (c, pieces[i].Color, InkOn(pieces[i].Color)))]) { Margin = new Thickness(0, 4, 0, 0), ToolTip = says };
            AutomationProperties.SetName(bar, says);
            box.Children.Add(bar);
        }
        _skillList.Children.Add(box);
    }

    private void FillSkillTable(StatsPage page)
    {
        var known = page.Stats.HasReadyTimes;
        var table = new StatsTable { Between = _roomy ? 14 : 9, NarrowestName = 20 };
        string[] tips = ["", "Uses", "Uses after the cooldown had run out", "Uses after the cooldown was skipped or reset", "How long it stood ready before a use, on average", "The longest it stood ready before a use"];
        var heads = Heads(_roomy ? ["Skill", "Uses", "Natural CD", "From Skips", "Average Wait", "Longest Wait"] : ["", "Uses", "Nat.", "Skips", "Wait", "Max"]);
        for (var i = 1; i < heads.Length; i++)
        {
            heads[i].ToolTip = tips[i];
        }
        table.Add(heads, isHead: true);
        foreach (var skill in page.Stats.Skills)
        {
            var uses = Cell($"{skill.Uses}", known && skill.NotSeen > 0 ? $"How it came ready wasn't seen for {skill.NotSeen} of them" : null);
            uses.FontWeight = FontWeights.SemiBold;
            table.Add([SkillName(page, skill.Id), uses, Cell(Count(skill.OffCooldown)), Cell(Count(skill.FromSkips)),
                Cell(StatsText.Wait(skill.Waits?.Average), AboutWait(skill)), Cell(skill.Waits is { } w ? GraphText.Seconds(w.Longest) : StatsText.Unknown, AboutWait(skill))]);
        }
        _skillList.Children.Add(table);

        string Count(int? uses) => known && uses is { } u ? $"{u}" : StatsText.Unknown;
    }

    private void FillPerBurst(StatsPage page)
    {
        var stats = page.Stats;
        if (stats.Bursts.Count == 0)
        {
            _skillList.Children.Add(Text(page.Kinds != PartKinds.All ? "There is no burst in what is selected." : $"There was no burst in this {page.Of}.", "Theme.Muted"));
            return;
        }
        var columns = stats.Bursts.OrderBy(b => b.Kind == BurstKind.MiniBurst ? 2 : b.Kind == BurstKind.Unknown ? 1 : 0).ThenBy(b => b.Number).Select(b =>
        {
            var used = stats.Parts.FirstOrDefault(p => p.Kind == b.Kind && p.Number == b.Number)?.Used ?? [];
            return new BurstBlocks.Column(
                $"{b.Kind switch { BurstKind.MiniBurst => "M", BurstKind.Unknown => "?", _ => "B" }}{b.Number}", $"{StatsText.Name(b.Kind, b.Number, page.Whole.Bursts)}, {StatsText.Between(b.Time)}",
                ColorOf(page, PartKind.Of(b)), b.Kind == BurstKind.MiniBurst, [.. stats.Skills.Select(s => used.FirstOrDefault(u => u.Id == s.Id).Uses)]);
        });
        _skillList.Children.Add(new BurstBlocks([.. columns], () => [.. stats.Skills.Select(s => SkillName(page, s.Id))], Ways[0].Color));
    }

    private void FillTimeline(StatsPage page)
    {
        var (stats, scope) = (page.Stats, page.Scope);
        var time = scope.Sections.Count > 0 ? new Span(scope.Sections[0].From, scope.Sections.Max(s => s.To)) : new Span(0, page.Fight.Seconds);
        List<(Span, Brush)> shades = [.. scope.Bursts.Select(b => (b.Time, Soft(ColorOf(page, PartKind.Of(b))))), .. scope.NoDamage.Select(s => (s, page.Colors.Stripes(GraphKeys.NoDamage)))];
        var ids = stats.Skills.Select(s => s.Id).ToList();
        var chart = new UseTimeline(time, shades, [.. stats.Uses.Where(u => ids.Contains(u.Id)).Select(u => (ids.IndexOf(u.Id), u.Seconds, u.Way == UseWay.Charge ? Charged : Ways[(int)u.Way].Color, u.Way == UseWay.Skip))], ids.Count, LineHeight)
        {
            ToolTip = "Every use of the skills. Shaded are bursts and minis, and with stripes the time without damage.",
        };
        chart.SetResourceReference(UseTimeline.InkProperty, "Theme.Muted");
        AutomationProperties.SetName(chart, "Every use of the skills over time");
        var grid = new Grid { ColumnDefinitions = { new() { Width = GridLength.Auto }, new() } };
        var first = _roomy ? 1 : 0;
        if (_roomy)
        {
            grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
            Put(Cell("Uses", brush: "Theme.Muted"), 0, 2, 20);
            Put(Cell("Average wait", brush: "Theme.Muted"), 0, 3, 20);
        }
        for (var i = 0; i < ids.Count; i++)
        {
            var skill = stats.Skills[i];
            grid.RowDefinitions.Add(new() { Height = new GridLength(LineHeight) });
            var name = SkillName(page, skill.Id);
            Put(name, first + i, 0, 0);
            name.Margin = new Thickness(0, 0, 8, 0);
            if (_roomy)
            {
                var uses = Cell($"{skill.Uses}");
                uses.FontWeight = FontWeights.SemiBold;
                Put(uses, first + i, 2, 20);
                Put(Cell(StatsText.Wait(skill.Waits?.Average), AboutWait(skill)), first + i, 3, 20);
            }
        }
        grid.RowDefinitions.Add(new() { Height = new GridLength(UseTimeline.Under) }); // not by its content: the lines would move apart
        Put(chart, first, 1, 0);
        Grid.SetRowSpan(chart, ids.Count + 1);
        _skillList.Children.Add(grid);
        if (stats.HasReadyTimes)
        {
            var legend = Legend(ShownWays(page));
            legend.Margin = new Thickness(0, 6, 0, 0);
            _skillList.Children.Add(legend);
        }

        void Put(FrameworkElement element, int row, int column, double before)
        {
            element.Margin = new Thickness(before, 0, 0, 0);
            Grid.SetRow(element, row);
            Grid.SetColumn(element, column);
            grid.Children.Add(element);
        }

        static Brush Soft(Brush brush)
        {
            var soft = brush.Clone();
            soft.Opacity = 0.2;
            soft.Freeze();
            return soft;
        }
    }

    // Beside the graph there is room for the picture alone, or for the start of the name of a skill without one.
    private FrameworkElement SkillName(StatsPage page, string id)
    {
        var (name, picture) = (_looks.Name(id, page.Fight), _looks.Picture(id, page.Fight));
        if (_roomy)
        {
            return Named(name, picture);
        }
        FrameworkElement brief;
        if (picture is null)
        {
            var text = Text(name);
            (text.MaxWidth, text.TextTrimming) = (ShortName, TextTrimming.CharacterEllipsis);
            brief = text;
        }
        else
        {
            brief = Named("", picture);
            AutomationProperties.SetName(brief, name);
        }
        (brief.ToolTip, brief.HorizontalAlignment) = (name, HorizontalAlignment.Left);
        return brief;
    }

    private static string AboutWait(SkillStats skill) => skill.HasCharges ? "It has charges, so there is no cooldown to wait for." : skill.Waits is not { } w ? "It wasn't seen coming ready before any use."
        : $"Used {StatsText.Wait(w.Average)} after coming ready on average, {StatsText.Wait(w.Longest)} at the longest. It was seen coming ready for {w.Within1 + w.Within2 + w.Within5 + w.Over5} of {skill.Uses} uses.";

    private static (string Name, Brush Color)[] ShownWays(StatsPage page) => [.. page.Stats.Skills.Any(s => s.NotSeen > 0) ? Ways : Ways[..2], .. page.Stats.Skills.Any(s => s.HasCharges) ? [("Charges", Charged)] : Array.Empty<(string, Brush)>()];

    private static WrapPanel Legend((string Name, Brush Color)[] pieces)
    {
        var legend = new WrapPanel();
        foreach (var (name, color) in pieces)
        {
            legend.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 0), Children = { Swatch(color), Text(name, "Theme.Muted") } });
        }
        return legend;
    }
}
