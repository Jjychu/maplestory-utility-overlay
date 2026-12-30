using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using MapleOverlay.Features.DamageGraph.Graph;
using static MapleOverlay.Features.DamageGraph.Stats.StatsParts;

namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>What stands on the page: the main numbers, the list of the parts beside the graph, the skills and the buffs.</summary>
internal sealed partial class StatsPanel
{
    private readonly List<PartRow> _rows = [];

    /// <summary>Which parts of the fight are listed.</summary>
    private enum PartFilter
    {
        All,
        Bursts,
        Minis,
    }

    /// <param name="Button">The line with its main numbers.</param>
    /// <param name="More">What opens under it while it is picked.</param>
    private sealed record PartRow(FightPart Part, Border Box, Button Button, FrameworkElement More);

    private void FillTiles(StatsPage page)
    {
        var stats = page.Stats;
        _tiles.Children.Clear();
        var active = Tile(Fact("Active DPS", StatsText.Rate(stats.ActiveDps), $"{GraphText.Time(stats.ActiveSeconds)} of doing damage", size: 30),
            "Damage per second while you did damage: phase changes, times without damage and what wasn't read are left out.");
        if (!_alone)
        {
            FillFewTiles(page);
            return;
        }
        var damage = StatsText.Short(stats.Damage, GraphText.Damage);
        var number = Strong(damage, 18);
        DockPanel.SetDock(number, Dock.Right);
        var total = Tile(_wide ? Fact("Total damage", damage, size: 18) : new DockPanel { Children = { number, Text("Total damage", "Theme.Muted") } }, StatsText.WhyInexact(stats.Damage));
        var length = Tile(Fact("Length", GraphText.Time(stats.Length), size: 18), null);
        var bursts = Tile(Fact("In bursts", StatsText.Short(stats.InBursts, StatsText.Share), size: 18),
            string.Join(" ", new[] { "The share of the damage that was done in bursts and mini bursts.", StatsText.WhyInexact(stats.InBursts) }.OfType<string>()));
        var tiles = new Grid
        {
            Margin = new Thickness(0, 0, -6, 0),
            ColumnDefinitions = { new() { Width = new GridLength(1.35, GridUnitType.Star) }, new(), new() },
            RowDefinitions = { new() { Height = GridLength.Auto }, new() { Height = GridLength.Auto } },
        };
        (FrameworkElement Tile, int Row, int Column)[] places = [(active, 0, 0), (total, 0, 1), (length, 1, 1), (bursts, 1, 2)];
        if (_wide)
        {
            tiles.ColumnDefinitions.Add(new ColumnDefinition());
            tiles.RowDefinitions.RemoveAt(1);
            places = [(active, 0, 0), (total, 0, 1), (length, 0, 2), (bursts, 0, 3)];
        }
        else
        {
            Grid.SetRowSpan(active, 2);
            Grid.SetColumnSpan(total, 2);
        }
        foreach (var (tile, row, column) in places)
        {
            tile.Margin = new Thickness(0, 0, 6, 6);
            Grid.SetRow(tile, row);
            Grid.SetColumn(tile, column);
            tiles.Children.Add(tile);
        }
        _tiles.Children.Add(tiles);
        TellUnread(page);
    }

    private void TellUnread(StatsPage page)
    {
        if (StatsText.Unread(page.Stats.ReadShare, page.IsSection) is { } unread)
        {
            _tiles.Children.Add(Note(unread));
        }
    }

    // Beside the graph: two by two, all alike.
    private void FillFewTiles(StatsPage page)
    {
        var stats = page.Stats;
        var tiles = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, -6, 0) };
        foreach (var (what, value, tip) in new[]
        {
            ("Active DPS", StatsText.Rate(stats.ActiveDps), $"Over the {GraphText.Time(stats.ActiveSeconds)} in which you did damage: phase changes, times without damage and what wasn't read are left out."),
            ("Total damage", StatsText.Short(stats.Damage, GraphText.Damage), StatsText.WhyInexact(stats.Damage)),
            ("Length", GraphText.Time(stats.Length), null),
            ("In bursts", StatsText.Short(stats.InBursts, StatsText.Share), "The share of the damage that was done in bursts and mini bursts."),
        })
        {
            var tile = Tile(Fact(what, value, size: 17), tip);
            (tile.Margin, tile.Padding) = (new Thickness(0, 0, 6, 6), new Thickness(10, 5, 6, 5));
            tiles.Children.Add(tile);
        }
        _tiles.Children.Add(tiles);
        TellUnread(page);
    }

    // The buff that is picked in the box: all together in a line, and each time it was up folded under it.
    private Border FocusSection()
    {
        var title = Strong("Buff", 14);
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level2);
        DockPanel.SetDock(title, Dock.Left);
        title.Margin = new Thickness(0, 0, 12, 0);
        _buffBox.MaxWidth = 320;
        _buffBox.HorizontalAlignment = HorizontalAlignment.Right;
        DockPanel.SetDock(_buffQuick, Dock.Left);
        return Section(new StackPanel { Children = { new DockPanel { Margin = new Thickness(0, 0, 0, 6), Children = { title, _buffQuick, _buffBox } }, _buffTimes } }, 12);
    }

    private void PickBuff()
    {
        if (_filling || _buffBox.SelectedItem is not StatsPick pick)
        {
            return;
        }
        var buff = pick.Id ?? "";
        _page = _page! with { Buff = buff };
        PressQuick();
        FillBuffTimes(_page);
        BuffPicked?.Invoke(buff);
    }

    // The box has the buffs of the whole fight, so that it stays the same in a section.
    private void FillFocus(StatsPage page)
    {
        List<StatsPick> picks = [.. page.Whole.Buffs.Select(b => new StatsPick(b.Id, _looks.Name(b.Id, page.Fight), _looks.Picture(b.Id)))];
        _focus.Visibility = picks.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (picks.Count == 0)
        {
            return;
        }
        // Another fight may not have the picked one: then Ring of Restraint, else the first. The choice stays.
        var at = page.Buff is { } buff ? picks.FindIndex(p => (p.Id ?? "") == buff) : -1;
        if (at < 0 && page.Choices.Ror is { } ror)
        {
            at = picks.FindIndex(p => p.Id == ror);
        }
        _filling = true;
        if (_buffBox.ItemsSource is not List<StatsPick> now || !now.SequenceEqual(picks))
        {
            _buffBox.ItemsSource = picks;
        }
        _buffBox.SelectedIndex = Math.Max(at, 0);
        _filling = false;
        FillQuick(page, picks);
        FillBuffTimes(page);
    }

    // Ring of Restraint and the bind have a button each beside the box, where there is room.
    private void FillQuick(StatsPage page, List<StatsPick> picks)
    {
        _buffQuick.Children.Clear();
        foreach (var pick in picks.Where(p => _alone && (p.Id is null || p.Id == page.Choices.Ror)).OrderBy(p => p.Id is null))
        {
            var button = new Button { Content = pick.Name, Tag = pick, FontSize = 12, Margin = new Thickness(0, 0, 6, 0) };
            AutomationProperties.SetName(button, $"Show {pick.Name}");
            button.Click += (_, _) => _buffBox.SelectedItem = pick;
            _buffQuick.Children.Add(button);
        }
        PressQuick();
    }

    private void PressQuick()
    {
        foreach (var button in _buffQuick.Children.OfType<Button>())
        {
            Press(button, Equals(button.Tag, _buffBox.SelectedItem));
        }
    }

    private void FillBuffTimes(StatsPage page)
    {
        _buffTimes.Children.Clear();
        var (id, name, _) = (StatsPick)_buffBox.SelectedItem;
        if (page.Stats.Details.FirstOrDefault(d => d.All.Id == id) is { } detail)
        {
            var open = _alone != _turned;
            var head = new Button { Content = Summary("Damage in it", detail.All, page.Colors.Brush(id is null || page.BuffIds.Contains(id) ? GraphKeys.Buff(id) : GraphKeys.Skill(id)), open ? "▾" : "▸"), HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(0, 3, 0, 3), Cursor = Cursors.Hand, ToolTip = "Each time it was up" };
            head.SetResourceReference(StyleProperty, "Plain");
            AutomationProperties.SetName(head, $"{name}: each time it was up");
            AutomationProperties.SetItemStatus(head, open ? "Open" : "Closed");
            head.Click += (_, _) =>
            {
                _turned = !_turned;
                FillBuffTimes(_page!);
                _buffTimes.Children[0].Focus(); // it was drawn anew
            };
            _buffTimes.Children.Add(head);
            if (open)
            {
                _buffTimes.Children.Add(Times(detail.Times, page.Whole.Bursts));
            }
            if (detail.InBind is { } both)
            {
                var together = Summary("With the bind", both, null, " ");
                (together.Margin, together.ToolTip) = (new Thickness(0, 3, 0, 3), $"While {name} and the bind were up at the same time. This is part of the line above.");
                _buffTimes.Children.Add(together);
            }
        }
        else
        {
            _buffTimes.Children.Add(Text($"It wasn't up {StatsText.In(page.IsSection)}.", "Theme.Muted"));
        }
        if (page.Choices.Ror is null)
        {
            _buffTimes.Children.Add(Note("Ring of Restraint isn't in the list? Choose which skill it is in the settings above."));
        }
    }

    private static Grid Summary(string name, BuffStats all, Brush? color, string arrow)
    {
        var title = Strong(name, 13);
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        var damage = Of(all.Damage);
        (damage.FontSize, damage.FontWeight, damage.Margin) = (13, FontWeights.SemiBold, new Thickness(8, 0, 0, 0));
        var share = Of(all.DamageShare, share: true);
        (share.MinWidth, share.TextAlignment) = (38, TextAlignment.Right);
        share.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        var rate = all.Damage is { } d && all.Seconds > 0 ? StatsText.Short(d with { Value = d.Value / all.Seconds }, GraphText.Rate) : StatsText.Unknown;
        var about = Text($"Up {GraphText.Time(all.Seconds)} ({StatsText.Share(all.Share)}), {rate} in it", "Theme.Muted");
        var turn = Text(arrow, "Theme.Muted");
        turn.Width = 14;
        var line = new Grid
        {
            Background = Brushes.Transparent, RowDefinitions = { new() { Height = GridLength.Auto }, new() { Height = GridLength.Auto } },
            ColumnDefinitions = { new() { Width = GridLength.Auto }, new() { Width = GridLength.Auto }, new(), new() { Width = GridLength.Auto }, new() { Width = GridLength.Auto } },
        };
        foreach (var (cell, row, column) in new (FrameworkElement, int, int)[] { (turn, 0, 0), (Swatch(color), 0, 1), (title, 0, 2), (damage, 0, 3), (share, 0, 4), (about, 1, 2) })
        {
            Grid.SetRow(cell, row);
            Grid.SetColumn(cell, column);
            line.Children.Add(cell);
        }
        Grid.SetColumnSpan(about, 3);
        return line;
    }

    private static StatsTable Times(IReadOnlyList<BuffTime> times, IReadOnlyList<BurstStats> bursts)
    {
        var table = new StatsTable(3, 5) { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(14, 0, 0, 8) };
        table.Add(Heads("At", "Up", "Damage", "Share", "DPS", "In burst"));
        var rates = times.Select(t => t.Dps).Where(d => d is { Certainty: Certainty.Exact }).Select(d => d!.Value.Value).ToList();
        foreach (var time in times)
        {
            var best = rates.Count > 1 && time.Dps is { Certainty: Certainty.Exact } r && r.Value >= rates.Max();
            var damage = Of(time.Damage);
            damage.FontWeight = FontWeights.SemiBold;
            var rate = Cell(StatsText.Short(time.Dps, GraphText.Rate), best ? "The most damage per second of them" : StatsText.WhyInexact(time.Dps), best ? "Theme.Ok" : "Theme.Text");
            var (where, tip) = (StatsText.InBurst(time, bursts), $"{GraphText.Seconds(time.InBurst)} of its {GraphText.Seconds(time.Seconds)} were in a burst or mini burst");
            var under = Note($"{StatsText.Short(time.Share, StatsText.Share)} of the damage, {(time.Burst is null ? "outside bursts" : "in " + where)}");
            (under.Margin, under.ToolTip) = (new Thickness(0, 0, 0, 2), tip);
            table.Add([Text(GraphText.Time(time.Time.From)), Cell(GraphText.Seconds(time.Seconds)), damage, Of(time.Share, share: true), rate, Cell(where, tip)], under);
        }
        return table;
    }

    private static string FirstSeconds { get; } = $"First {FightStats.OriginSeconds:0}/{FightStats.NormalSeconds:0} s";

    // Bursts with Origin, those without and all together.
    private void FillSplit(StatsPage page)
    {
        _split.Children.Clear();
        var split = page.Stats.Split;
        if (split.Sum(s => s.Set == BurstSet.All ? 0 : s.Count) < 2)
        {
            return; // one alone is told of already
        }
        var table = new StatsTable(1, 5, 6) { HorizontalAlignment = HorizontalAlignment.Left };
        table.Add(Heads("Bursts", "Count", "Damage", "Share", FirstSeconds, "Average", "DPS"));
        foreach (var set in split)
        {
            var all = set.Set == BurstSet.All;
            var (name, damage, rate) = (Text(StatsText.Name(set.Set)), Of(set.Damage), StatsText.Short(set.Dps, GraphText.Rate));
            damage.FontWeight = FontWeights.SemiBold;
            name.FontWeight = all ? FontWeights.SemiBold : FontWeights.Normal;
            var mean = set.Average is { } known ? GraphText.Damage(known) : StatsText.Unknown;
            var under = Note($"{set.Count} {(set.Count == 1 ? "burst" : "bursts")}, average {mean}, {rate}");
            under.Margin = new Thickness(0, 0, 0, 2);
            table.Add([
                name, Cell($"{set.Count}"), damage, Of(set.Share, share: true), MainPart(set),
                Cell(mean, "Damage of one burst. Those that were cut short or not fully read don't count here."),
                Cell(rate, StatsText.WhyInexact(set.Dps)),
            ], under);
        }
        var fresh = Fresh(_split, "Origin and normal bursts");
        fresh.Children.Add(table);
        var note = Note($"{FirstSeconds}: how much of the whole fight's damage was done in the first {FightStats.OriginSeconds:0} s of each Origin burst and the first {FightStats.NormalSeconds:0} s of each normal burst.");
        note.TextWrapping = TextWrapping.Wrap;
        fresh.Children.Add(note);

        static TextBlock MainPart(BurstSum set)
        {
            var cell = Of(set.MainShare, share: true);
            cell.FontWeight = FontWeights.SemiBold;
            return cell;
        }
    }

    // The bursts of the whole fight, or those among the picked parts.
    private void FillCompare(StatsPage page)
    {
        _compare.Children.Clear();
        var bursts = page.Whole.Bursts.Where(b => !page.IsSection || page.Stats.Sections.Contains(b.Time)).ToList();
        if (!_wide || bursts.Count < (page.IsSection ? 2 : 1)) // one alone has its numbers above
        {
            return;
        }
        var (hasHp, hasOrigin) = (bursts.Exists(b => b.HpLost is not null), bursts.Exists(b => b.WithOrigin is not null));
        var table = new StatsTable { HorizontalAlignment = HorizontalAlignment.Left };
        table.Add(Heads([
            "Burst", "Time", "Damage", "Share", "DPS", .. FightStats.Openings.Select((o, i) => i == 0 ? $"First {o:0} s" : $"{o:0} s"),
            .. hasHp ? ["Boss HP lost"] : Array.Empty<string>(), .. hasOrigin ? [FirstSeconds + ", %"] : Array.Empty<string>(), "Against best"]));
        foreach (var kind in BurstComparison.Of(bursts))
        {
            foreach (var (burst, numbers, best) in kind.Bursts)
            {
                var name = StatsText.Name(burst.Kind, burst.Number, page.Whole.Bursts);
                table.Add([
                    Titled(kind.Kind, Text(name)), Cell(StatsText.Between(burst.Time), brush: "Theme.Muted"), .. Numbers().Select(i => Compared(i, numbers[i], best[i])),
                    .. hasOrigin ? [burst.MainSeconds is { } main ? Cell(StatsText.Short(burst.MainShare, StatsText.Share), $"Share of the whole fight's damage in its first {main:0} s") : Text("")] : Array.Empty<FrameworkElement>(),
                    Against(page, burst),
                ]);
            }
            if (kind.Kind == BurstKind.Burst && page.Whole.Split.Count > 1)
            {
                AddAverage(kind.Kind, "Average (Origin)", BurstComparison.AverageOf(bursts.Where(b => b.Kind == kind.Kind && b.WithOrigin == true)));
                AddAverage(kind.Kind, "Average (normal)", BurstComparison.AverageOf(bursts.Where(b => b.Kind == kind.Kind && b.WithOrigin == false)));
            }
            AddAverage(kind.Kind, kind.Kind == BurstKind.MiniBurst ? "Average mini" : "Average burst", kind.Average);
        }
        Fresh(_compare, "Bursts side by side").Children.Add(table);

        void AddAverage(BurstKind kind, string name, IReadOnlyList<double?>? numbers)
        {
            if (numbers is { } average)
            {
                var cells = Numbers().Select(i => Averaged(i, average[i]));
                table.Add([
                    Titled(kind, Strong(name, 12)), Text(""), .. cells,
                    .. hasOrigin ? [Text("")] : Array.Empty<FrameworkElement>(), Text(""),
                ]);
            }
        }

        IEnumerable<int> Numbers() => Enumerable.Range(0, hasHp ? BurstNumbers.Count : BurstNumbers.HpLost);

        DockPanel Titled(BurstKind kind, TextBlock name)
        {
            var swatch = Swatch(page.Colors.Brush(GraphKeys.Of(kind)));
            DockPanel.SetDock(swatch, Dock.Left);
            return new DockPanel { MinHeight = 20, Children = { swatch, name } };
        }

        static Func<double, string> Written(int number) =>
            number == BurstNumbers.Share ? StatsText.Share : number == BurstNumbers.Dps ? GraphText.Rate : number == BurstNumbers.HpLost ? GraphText.Percent : GraphText.Damage;

        static TextBlock Compared(int number, Amount? amount, bool best)
        {
            var tip = amount is null && BurstNumbers.IsOpening(number) ? "It was shorter than that, or this wasn't read." : StatsText.WhyInexact(amount);
            var cell = Cell(StatsText.Short(amount, Written(number)), best ? "The best of its kind" : tip, best ? "Theme.Ok" : "Theme.Text");
            cell.FontWeight = best ? FontWeights.SemiBold : FontWeights.Normal;
            return cell;
        }

        static TextBlock Averaged(int number, double? average)
        {
            var cell = Cell(average is { } a ? Written(number)(a) : StatsText.Unknown, "Those that were cut short or not fully read don't count here.");
            cell.FontWeight = FontWeights.SemiBold;
            return cell;
        }
    }

    private Border PartsHead()
    {
        var title = Strong("Fight parts", 14);
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level2);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var filter in Enum.GetValues<PartFilter>())
        {
            var button = new Button { Content = filter.ToString(), FontSize = 12, Margin = new Thickness(6, 0, 0, 0) };
            AutomationProperties.SetName(button, filter switch { PartFilter.All => "All parts", PartFilter.Bursts => "Only bursts", _ => "Only mini bursts" });
            button.Click += (_, _) => Filter(filter);
            Press(button, filter == _filter);
            _filters.Add((filter, button));
            buttons.Children.Add(button);
        }
        DockPanel.SetDock(buttons, Dock.Right);
        return Section(new DockPanel { Children = { buttons, title } }, 10);
    }

    private void Filter(PartFilter filter)
    {
        _filter = filter;
        _filters.ForEach(f => Press(f.Button, f.Filter == filter));
        FillParts(_page!);
    }

    private bool Fits(BurstKind? kind) => _filter switch
    {
        PartFilter.Bursts => kind == BurstKind.Burst,
        PartFilter.Minis => kind == BurstKind.MiniBurst,
        _ => true,
    };

    // Beside the graph: always those of the whole fight, so that another one can be picked.
    private void FillParts(StatsPage page)
    {
        _parts.Children.Clear();
        _rows.Clear();
        if (_alone)
        {
            return;
        }
        var (whole, listed) = (page.Whole, page.Whole.Parts.Where(p => Fits(p.Kind)).ToList());
        if (_filter != PartFilter.All && whole.Groups.FirstOrDefault(g => Fits(g.Kind)) is { Count: > 1 } group)
        {
            var summary = new UniformGrid
            {
                Rows = 1, Margin = new Thickness(Side, 0, Side, 10), Background = Brushes.Transparent, ToolTip = "Those that were cut short or not fully read don't count here.",
                Children = { Beside("Best", group.Best), Beside("Avg", group.Average), Beside("Worst", group.Worst) },
            };
            _parts.Children.Add(summary);
        }
        if (listed.Count == 0)
        {
            var none = Text(_filter switch { PartFilter.Bursts => "No burst was recorded in this fight.", PartFilter.Minis => "No mini burst was recorded in this fight.", _ => "Nothing was recorded in this fight." }, "Theme.Muted");
            none.Margin = new Thickness(Side, 0, Side, 12);
            _parts.Children.Add(none);
        }
        var list = new StackPanel();
        Grid.SetIsSharedSizeScope(list, true);
        foreach (var part in listed)
        {
            var row = Row(page, part);
            _rows.Add(row);
            list.Children.Add(row.Box);
        }
        _parts.Children.Add(list);
        ShowPicked();

        static StackPanel Beside(string what, double damage)
        {
            var number = Strong(GraphText.Damage(damage), 12);
            number.Margin = new Thickness(6, 0, 0, 0);
            return new StackPanel { Orientation = Orientation.Horizontal, Children = { Text(what, "Theme.Muted"), number } };
        }
    }

    private PartRow? RowOf(Span time) => _rows.Find(r => r.Part.Time == time);

    private void ShowPicked()
    {
        foreach (var (part, box, button, more) in _rows)
        {
            var on = part.Time == _page!.Picked;
            more.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (on)
            {
                box.SetResourceReference(BackgroundProperty, "Theme.Hover");
            }
            else
            {
                box.ClearValue(BackgroundProperty);
            }
            AutomationProperties.SetItemStatus(button, on ? "Marked on the graph" : "");
        }
    }

    private PartRow Row(StatsPage page, FightPart part)
    {
        var burst = page.Whole.Bursts.FirstOrDefault(b => b.Kind == part.Kind && b.Time == part.Time);
        var name = StatsText.Name(part, page.Whole.Bursts);
        var title = Strong(name, 13);
        (title.TextWrapping, title.MaxWidth) = (TextWrapping.Wrap, 68); // "(Origin)" under the name: beside it there is no room
        if (part.Kind == BurstKind.Unknown)
        {
            // Its whole name would take the room of what stands right of it in every row.
            (title.Text, title.ToolTip) = ($"Burst? {part.Number}", $"{name}: which of the two it was wasn't read");
        }
        var line = new Grid();
        var cells = new List<FrameworkElement> { Swatch(part.Kind is { } kind ? page.Colors.Brush(GraphKeys.Of(kind)) : null), title, Text(GraphText.Time(part.Time.From), "Theme.Muted", 13), Of(part.Damage), Of(part.Share, share: true) };
        ((TextBlock)cells[3]).FontWeight = FontWeights.SemiBold;
        ((TextBlock)cells[4]).SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        cells.Add(burst is null ? Text("") : Against(page, burst));
        for (var i = 0; i < cells.Count; i++)
        {
            // As wide as in the other rows; what is left is for how it compares.
            line.ColumnDefinitions.Add(i == cells.Count - 1 ? new ColumnDefinition() : new ColumnDefinition { Width = GridLength.Auto, SharedSizeGroup = $"Part{i}" });
            cells[i].Margin = new Thickness(0, 0, i is 0 ? 8 : i == cells.Count - 1 ? 0 : 9, 0);
            Grid.SetColumn(cells[i], i);
            line.Children.Add(cells[i]);
        }
        var used = Facts([.. part.Used.Select(Used)]);
        used.Margin = new Thickness(18, 5, 0, 0);
        if (part.Used.Count == 0)
        {
            used.Children.Add(Text("No skill used", "Theme.Muted"));
        }

        var button = new Button
        {
            Content = new StackPanel { Children = { line, used } }, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(Side - 1, 6, Side - 1, 4),
            Cursor = Cursors.Hand, ToolTip = "Mark it on the graph, and go to it in the recording while that is open",
        };
        button.SetResourceReference(StyleProperty, "Plain");
        AutomationProperties.SetName(button, $"{name}, {StatsText.Between(part.Time)}");
        button.Click += (_, _) => PartWanted?.Invoke(_page!.Picked == part.Time ? null : part.Time);

        var more = More(page, part, burst, name);
        var box = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Child = new StackPanel { Children = { button, more } } };
        box.SetResourceReference(BorderBrushProperty, "Theme.Line");
        return new PartRow(part, box, button, more);
    }

    private TextBlock Against(StatsPage page, BurstStats burst)
    {
        var only = page.Whole.Bursts.Count(b => b.Kind == burst.Kind) == 1;
        var against = Cell(burst.Kind == BurstKind.Unknown ? "" : StatsText.AgainstBest(burst.BelowBest, only, _alone), burst.BelowBest is null ? "Cut short or not fully read, so it can't be compared." : null,
            burst.BelowBest switch { null => "Theme.Muted", <= 0 => "Theme.Ok", _ => "Theme.Warn" });
        against.TextTrimming = TextTrimming.CharacterEllipsis;
        against.ToolTip ??= against.Text.Length > 0 ? StatsText.AgainstBest(burst.BelowBest, only) : null;
        return against;
    }

    // What opens under a part: how a burst went, and what can be done with the part.
    private StackPanel More(StatsPage page, FightPart part, BurstStats? burst, string name)
    {
        var more = new StackPanel { Margin = new Thickness(Side + 18, 2, Side, 10) };
        if (burst is not null)
        {
            more.Children.Add(BurstFacts(burst));
        }
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        if (part.Time != page.Stats.Section)
        {
            buttons.Children.Add(Do("Only this", $"Only {name}", "Show the stats of this part alone", () => SectionsWanted?.Invoke([part.Time])));
        }
        buttons.Children.Add(WatchButton(page, part, name));
        more.Children.Add(buttons);
        return more;
    }

    private static WrapPanel BurstFacts(BurstStats burst)
    {
        var facts = new WrapPanel { Margin = new Thickness(0, 0, 0, 2) };
        for (var i = 0; i < FightStats.Openings.Length; i++)
        {
            Add(i == 0 ? $"First {FightStats.Openings[i]:0} s" : $"{FightStats.Openings[i]:0} s", StatsText.Short(burst.Opening[i], GraphText.Damage),
                burst.Opening[i] is null ? "It was shorter than that, or this wasn't read." : StatsText.WhyInexact(burst.Opening[i]));
        }
        if (burst.MainSeconds is { } main)
        {
            Add($"First {main:0} s, %", StatsText.Short(burst.MainShare, StatsText.Share), $"Share of the whole fight's damage done in its first {main:0} s");
        }
        if (burst.HpLost is not null)
        {
            Add("Boss HP lost", StatsText.Short(burst.HpLost, GraphText.Percent), StatsText.WhyInexact(burst.HpLost));
        }
        if (burst.WithOrigin is { } origin)
        {
            Add("Origin", origin ? "Used" : "Not used", null);
        }
        return facts;

        void Add(string what, string value, string? tip)
        {
            var fact = Fact(what, value, size: 13, tip: tip);
            (fact.Margin, fact.MinWidth) = (new Thickness(0, 0, 6, 4), 76); // five side by side, less where there is no room
            facts.Children.Add(fact);
        }
    }

    private Button WatchButton(StatsPage page, FightPart part, string name)
    {
        var linked = page.Fight.Recording is not null;
        var watch = Do("Watch in recording", $"Watch {name} in the recording", linked ? null : "Link a video of this fight first, with \"Recording\" over the graph", () => WatchWanted?.Invoke(part.Time.From));
        watch.IsEnabled = linked;
        ToolTipService.SetShowOnDisabled(watch, true);
        return watch;
    }

    private static Button Do(string text, string called, string? tip, Action does)
    {
        var button = new Button { Content = text, FontSize = 12, ToolTip = tip, Margin = new Thickness(0, 0, 6, 0) };
        button.SetResourceReference(BackgroundProperty, "Theme.Card");
        button.SetResourceReference(Control.BorderBrushProperty, "Theme.Control");
        AutomationProperties.SetName(button, called);
        button.Click += (_, _) => does();
        return button;
    }

    // A skill's picture, or its name without one, how often it was used and how much of that came from skips.
    private StackPanel Used(PartUse use)
    {
        var (id, uses, skips) = use;
        var name = _looks.Name(id, _page!.Fight);
        var used = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 12, 3), Background = Brushes.Transparent, ToolTip = $"{name}, used {(uses == 1 ? "once" : $"{uses} times")}{(skips > 0 ? $", {skips} from skips" : "")}" };
        AutomationProperties.SetName(used, (string)used.ToolTip);
        used.Children.Add(_looks.Picture(id) is { } picture
            ? new Image { Source = picture, Width = 20, Height = 20, Margin = new Thickness(0, 0, 4, 0) }
            : new TextBlock { Text = name, FontSize = 12, Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center });
        used.Children.Add(Text($"×{uses}")); // pointing at it tells of the skips
        return used;
    }

    private void FillSkills(StatsPage page)
    {
        var stats = page.Stats;
        var content = Fresh(_skills, "Skills");
        if (stats.Skills.Count == 0)
        {
            content.Children.Add(Text($"No skill was recorded {StatsText.In(page.IsSection)}.", "Theme.Muted"));
            return;
        }
        var hasUnseen = stats.HasReadyTimes && stats.Skills.Any(s => s.NotSeen > 0);
        var table = !stats.HasReadyTimes ? new StatsTable() : hasUnseen ? new StatsTable(2, 3, 4) : new StatsTable(2, 3);
        table.HorizontalAlignment = HorizontalAlignment.Left;
        table.Add(Heads(["Skill", "Uses", .. stats.HasReadyTimes ? ["Off cooldown", "From skips"] : Array.Empty<string>(), .. hasUnseen ? ["Not seen"] : Array.Empty<string>(), "In burst"]));
        foreach (var skill in stats.Skills)
        {
            var uses = Cell($"{skill.Uses}");
            uses.FontWeight = FontWeights.SemiBold;
            table.Add(
                [
                    Named(_looks.Name(skill.Id, page.Fight), _looks.Picture(skill.Id)), uses,
                    .. stats.HasReadyTimes
                        ? [Cell(StatsText.Count(skill.OffCooldown), StatsText.Unsplit(skill)), Cell(StatsText.Count(skill.FromSkips), StatsText.Unsplit(skill))]
                        : Array.Empty<FrameworkElement>(),
                    .. hasUnseen ? [Cell(StatsText.Count(skill.NotSeen), StatsText.Unsplit(skill))] : Array.Empty<FrameworkElement>(),
                    Cell($"{skill.InBurst}"),
                ], stats.HasReadyTimes && skill.OffCooldown is not null ? Split(skill) : null);
        }
        content.Children.Add(table);
        content.Children.Add(Note(stats.HasReadyTimes
            ? "Off cooldown: used after the cooldown ran out. From skips: used after it was skipped or reset." + (hasUnseen ? " Not seen: the quickslots were out of view, so it could be either." : "")
            : "Which uses came from skips isn't known: this fight was recorded before the app kept that."));
    }

    private void FillBuffs(StatsPage page)
    {
        var stats = page.Stats;
        if (stats.Buffs.Count == 1) // the box above it tells the same
        {
            _buffs.Children.Clear();
            return;
        }
        var content = Fresh(_buffs, stats.Buffs.Count > 0 ? "All buffs" : "Buffs and binds");
        if (stats.Buffs.Count == 0)
        {
            content.Children.Add(Text("No buff or bind was recorded in this fight.", "Theme.Muted"));
            return;
        }
        var table = new StatsTable(1) { HorizontalAlignment = HorizontalAlignment.Left };
        table.Add(Heads("Buff", "Up", "Uptime", _alone ? "Damage in it" : "Damage", "Share"));
        foreach (var buff in stats.Buffs)
        {
            var name = Text(_looks.Name(buff.Id, page.Fight));
            (name.TextTrimming, name.ToolTip) = (TextTrimming.CharacterEllipsis, name.Text);
            var swatch = Swatch(page.Colors.Brush(buff.Id is null || page.BuffIds.Contains(buff.Id) ? GraphKeys.Buff(buff.Id) : GraphKeys.Skill(buff.Id)));
            DockPanel.SetDock(swatch, Dock.Left);
            var damage = Of(buff.Damage);
            damage.FontWeight = FontWeights.SemiBold;
            table.Add([new DockPanel { MinHeight = 20, Children = { swatch, name } }, Cell(GraphText.Time(buff.Seconds)), Cell(StatsText.Share(buff.Share), $"Up for {GraphText.Time(buff.Seconds)}"), damage, Of(buff.DamageShare, share: true)]);
        }
        content.Children.Add(table);
        content.Children.Add(Note(_alone ? "Damage in it: all the damage done while it was up." : "Damage: all the damage done while it was up."));
    }

    // The two kinds of uses in a line under a row whose columns gave way.
    private static TextBlock Split(SkillStats skill)
    {
        var split = Note($"{skill.OffCooldown} off cooldown, {skill.FromSkips} from skips" + (skill.NotSeen > 0 ? $", {skill.NotSeen} not seen" : ""));
        (split.Margin, split.ToolTip) = (new Thickness(28, 0, 0, 2), StatsText.Unsplit(skill)); // under the name
        return split;
    }

    private static TextBlock Of(Amount? amount, bool share = false) =>
        Cell(StatsText.Short(amount, share ? StatsText.Share : GraphText.Damage), StatsText.WhyInexact(amount));

    /// <summary>A headed part of the page, emptied.</summary>
    private static StackPanel Fresh(StackPanel part, string title)
    {
        part.Children.Clear();
        var head = Strong(title, 14);
        head.Margin = new Thickness(0, 0, 0, 6);
        AutomationProperties.SetHeadingLevel(head, AutomationHeadingLevel.Level2);
        var content = new StackPanel { Children = { head } };
        part.Children.Add(Section(content, 12));
        return content;
    }

    private static Border Section(UIElement content, double above)
    {
        var section = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(Side, above, Side, above), Child = content };
        section.SetResourceReference(BorderBrushProperty, "Theme.Line");
        return section;
    }

    private static Border Tile(FrameworkElement content, string? tip)
    {
        content.Margin = default;
        content.VerticalAlignment = VerticalAlignment.Center;
        var tile = new Border { Child = content, ToolTip = tip, Padding = new Thickness(12, 7, 12, 7), CornerRadius = new CornerRadius(6) };
        tile.SetResourceReference(BackgroundProperty, "Theme.Card");
        return tile;
    }
}
