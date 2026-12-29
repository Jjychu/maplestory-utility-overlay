using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using MapleOverlay.Features.DamageGraph.Graph;
using static MapleOverlay.Features.DamageGraph.Stats.StatsParts;

namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>What stands in each group.</summary>
internal sealed partial class StatsView
{
    private void FillOverview(StatsPage page)
    {
        var stats = page.Stats;
        var active = Tile(Fact("Active DPS", StatsText.Rate(stats.ActiveDps), $"{GraphText.Time(stats.ActiveSeconds)} of doing damage", size: 32),
            "Damage per second while you did damage: phase changes, times without damage and what wasn't read are left out.");
        var average = Tile(Fact("Average DPS", StatsText.Rate(stats.Dps), "without phase changes", size: 20),
            $"Damage per second over the whole {(page.IsSection ? "section" : "fight")} without phase changes. Times without damage do count in it. Active DPS also leaves out times without damage and what wasn't read.");
        var total = Tile(Fact(stats.Damage?.Certainty switch { Certainty.AtLeast => "Total damage, at least", Certainty.AtMost => "Total damage, at most", _ => "Total damage" },
            StatsText.Damage(stats.Damage?.Value), size: 20), StatsText.WhyInexact(stats.Damage));
        var length = Tile(Fact(page.IsSection ? "Section length" : "Fight length", GraphText.Time(stats.Length), size: 20), null);
        var tiles = new Grid
        {
            Margin = new Thickness(0, 0, -6, 0),
            ColumnDefinitions = { new() { Width = new GridLength(1.35, GridUnitType.Star) }, new(), new() },
            RowDefinitions = { new() { Height = GridLength.Auto }, new() { Height = GridLength.Auto } },
        };
        Grid.SetRowSpan(active, 2);
        Grid.SetColumnSpan(length, 2);
        foreach (var (tile, row, column) in new[] { (active, 0, 0), (average, 0, 1), (total, 0, 2), (length, 1, 1) })
        {
            tile.Margin = new Thickness(0, 0, 6, 6);
            Grid.SetRow(tile, row);
            Grid.SetColumn(tile, column);
            tiles.Children.Add(tile);
        }
        _overview.Children.Add(tiles);
    }

    private void FillShares(StatsPage page)
    {
        var (stats, colors) = (page.Stats, page.Colors);
        if (stats.Bursts.Count == 0)
        {
            _shares.Children.Add(Text($"No burst was recorded {StatsText.In(page.IsSection)}.", "Theme.Muted"));
            return;
        }
        var parts = new[]
        {
            ("In burst", stats.BurstShare, colors.Brush(GraphKeys.Burst)), ("In mini burst", stats.MiniBurstShare, colors.Brush(GraphKeys.MiniBurst)),
            ("In one of the two", stats.UnknownShare, colors.Brush(GraphKeys.UnknownBurst)), ("Outside", stats.OutsideShare, (Brush?)null),
        }.Where(p => p.Item2 is not null).ToList();
        if (parts.Count > 0)
        {
            _shares.Children.Add(Divided(10, [.. parts.Select(p => (p.Item2!.Value.Value, p.Item3))]));
            var legend = Facts([.. parts.Select(p =>
            {
                var share = Strong(StatsText.Short(p.Item2, StatsText.Share), 12);
                share.Margin = new Thickness(6, 0, 0, 0);
                return new StackPanel
                {
                    Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 18, 0), Background = Brushes.Transparent, ToolTip = StatsText.WhyInexact(p.Item2),
                    Children = { Swatch(p.Item3), Text(p.Item1, "Theme.Muted"), share },
                };
            })]);
            legend.Margin = new Thickness(0, 6, 0, 12);
            _shares.Children.Add(legend);
        }
        var speeds = Facts(Fact("DPS in burst", StatsText.Rate(stats.BurstDps), StatsText.Times(stats.BurstDps, stats.NormalDps)));
        if (stats.MiniBurstDps is not null)
        {
            speeds.Children.Add(Fact("DPS in mini burst", StatsText.Rate(stats.MiniBurstDps), StatsText.Times(stats.MiniBurstDps, stats.NormalDps)));
        }
        speeds.Children.Add(Fact("Normal DPS", StatsText.Rate(stats.NormalDps), "outside of bursts"));
        _shares.Children.Add(speeds);
    }

    private void FillBursts(StatsPage page)
    {
        var stats = page.Stats;
        if (stats.Bursts.Count == 0)
        {
            return;
        }
        // A single burst of each kind is its own best, worst and average: the list of bursts says it all.
        if (stats.Groups.Any(g => g.Count > 1))
        {
            var groups = Table([.. Enumerable.Range(5, FightStats.Openings.Length)]);
            groups.Add(Heads(["", "Counted", "Best", "Average", "Worst", .. FightStats.Openings.Select((s, i) => i == 0 ? $"First {s:0} s" : $"{s:0} s")]));
            foreach (var group in stats.Groups)
            {
                groups.Add([Text(group.Name), Cell($"{group.Count}"), Cell(StatsText.Damage(group.Best)), Cell(StatsText.Damage(group.Average)), Cell(StatsText.Damage(group.Worst)),
                    .. group.AverageOpening.Select(o => Cell(StatsText.Damage(o)))], Under(group.AverageOpening.Select(StatsText.Damage), 0));
            }
            _bursts.Children.Add(groups);
            var about = Note("The first seconds are averages. Bursts that were cut short or not fully read aren't counted here.");
            about.Margin = new Thickness(0, 4, 0, 14);
            _bursts.Children.Add(about);
        }

        var (origin, hp) = (page.Choices.Origin is not null, stats.Bursts.Any(b => b.HpLost is not null));
        List<string> heads = ["", "Time", .. origin ? ["Origin"] : Array.Empty<string>(), "Damage", "Share"];
        var first = heads.Count;
        heads.AddRange(FightStats.Openings.Select((s, i) => i == 0 ? $"First {s:0} s" : $"{s:0} s"));
        if (hp)
        {
            heads.Add("Boss HP lost");
        }
        var compared = stats.Bursts.Any(b => b.BelowBest is > 0); // else each is the only one of its kind
        List<int> folding = [.. Enumerable.Range(first, FightStats.Openings.Length)];
        if (compared)
        {
            folding.Add(heads.Count);
            heads.Add("");
        }
        var table = Table([.. folding]);
        var headings = Heads([.. heads]);
        (headings[1].HorizontalAlignment, headings[1].Margin) = (HorizontalAlignment.Left, new Thickness(7, 0, 0, 0)); // over the text in the buttons
        table.Add(headings);
        foreach (var burst in stats.Bursts)
        {
            var name = StatsText.Name(burst);
            var only = stats.Bursts.Count(b => b.Kind == burst.Kind) == 1;
            var words = StatsText.AgainstBest(burst.BelowBest, only);
            var against = Cell(words, burst.BelowBest is null ? "Cut short or not fully read, so it can't be compared." : null,
                burst.BelowBest is 0 ? "Theme.Ok" : "Theme.Muted");
            var under = Under(burst.Opening.Select(o => StatsText.Short(o, GraphText.Damage)), 16, compared && words.Length > 1 ? $"  •  {words}" : "");
            table.Add(
                [
                    new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { Swatch(page.Colors.Brush(GraphKeys.Of(burst.Kind))), Text(name) } },
                    TimeButton(burst.Time, name),
                    .. origin ? [Cell(burst.WithOrigin switch { true => "yes", false => "no", _ => StatsText.Unknown })] : Array.Empty<FrameworkElement>(),
                    Of(burst.Damage), Of(burst.Share, share: true),
                    .. burst.Opening.Select(o => Of(o)),
                    .. hp ? [Cell(StatsText.Short(burst.HpLost, GraphText.Percent), StatsText.WhyInexact(burst.HpLost))] : Array.Empty<FrameworkElement>(),
                    .. compared ? [against] : Array.Empty<FrameworkElement>(),
                ], under);
        }
        _bursts.Children.Add(table);
    }

    // Each burst and the times between them, with the skills used in it.
    private void FillParts(StatsPage page)
    {
        var parts = page.Stats.Parts;
        if (!parts.Any(p => p.Used.Count > 0))
        {
            _parts.Children.Add(Text($"No skill was recorded {StatsText.In(page.IsSection)}.", "Theme.Muted"));
            return;
        }
        foreach (var part in parts)
        {
            var name = StatsText.Name(part);
            var title = new StackPanel { Orientation = Orientation.Horizontal, Width = 118, Children = { Swatch(part.Kind is { } kind ? page.Colors.Brush(GraphKeys.Of(kind)) : null), Strong(name, 12) } };
            var time = TimeButton(part.Time, $"Skills in {name}");
            time.Margin = new Thickness(0, 0, 14, 0);
            var line = Facts(title, time);
            if (part.Time != page.Stats.Section)
            {
                var only = new Button { Content = "Only this", FontSize = 12, Margin = new Thickness(8, 0, 0, 0), ToolTip = "Show the stats of this part alone" };
                only.SetResourceReference(StyleProperty, "Plain");
                AutomationProperties.SetName(only, $"Only {name}");
                only.Click += (_, _) => SectionWanted?.Invoke(part.Time);
                line.Children.Add(only);
            }
            var used = Facts([.. part.Used.Select(Used)]);
            used.Margin = new Thickness(16, 3, 0, 0);
            if (part.Used.Count == 0)
            {
                used.Children.Add(Text("No skill used", "Theme.Muted"));
            }
            var row = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 5, 0, 4), Child = new StackPanel { Children = { line, used } } };
            row.SetResourceReference(Border.BorderBrushProperty, "Theme.Line");
            _parts.Children.Add(row);
        }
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
        used.Children.Add(Text($"×{uses}"));
        if (skips > 0)
        {
            var skipped = Text($"({skips} {(skips == 1 ? "skip" : "skips")})", "Theme.Muted");
            skipped.Margin = new Thickness(4, 0, 0, 0);
            used.Children.Add(skipped);
        }
        return used;
    }

    private void FillBinds(StatsPage page)
    {
        var stats = page.Stats;
        if (stats.Binds.Count == 0)
        {
            _binds.Children.Add(Text($"No bind was recorded {StatsText.In(page.IsSection)}.", "Theme.Muted"));
            return;
        }
        _binds.Children.Add(Facts(
            Fact("Binds", $"{stats.Binds.Count}"), Fact("Time bound", GraphText.Time(stats.BindSeconds)),
            Fact("Damage while bound", StatsText.Short(stats.BindDamage, GraphText.Damage), tip: StatsText.WhyInexact(stats.BindDamage)),
            Fact("Share of all damage", StatsText.Short(stats.BindShare, StatsText.Share), tip: StatsText.WhyInexact(stats.BindShare))));
        _binds.Children.Add(Stretches("Bind", stats.Binds));
    }

    private void FillRor(StatsPage page)
    {
        var stats = page.Stats;
        if (page.Choices.Ror is null)
        {
            _ror.Children.Add(Text("Choose which skill or buff it is to see the damage you do during it.", "Theme.Muted"));
            return;
        }
        if (stats.Ror.Count == 0)
        {
            _ror.Children.Add(Text($"It wasn't used {StatsText.In(page.IsSection)}.", "Theme.Muted"));
            return;
        }
        _ror.Children.Add(Facts(
            Fact("Uses", $"{stats.Ror.Count}"),
            Fact("Damage during it", StatsText.Short(stats.RorDamage, GraphText.Damage), tip: StatsText.WhyInexact(stats.RorDamage)),
            Fact("Share of all damage", StatsText.Short(stats.RorShare, StatsText.Share), tip: StatsText.WhyInexact(stats.RorShare))));
        _ror.Children.Add(Stretches("Ring of Restraint", stats.Ror));
    }

    private void FillSkills(StatsPage page)
    {
        var stats = page.Stats;
        if (stats.Damage is null)
        {
            _skills.Children.Add(Fact("Time without damage", StatsText.Unknown));
        }
        else if (stats.NoDamage.Count == 0)
        {
            _skills.Children.Add(Text("No time of 3 s or more without damage."));
        }
        else
        {
            var longest = stats.NoDamage.MaxBy(s => s.Seconds);
            var button = TimeButton(longest, "Longest time without damage");
            button.Margin = new Thickness(8, 0, 0, 0);
            var value = new StackPanel { Orientation = Orientation.Horizontal, Children = { Strong(StatsText.Seconds(longest.Seconds), 16), button } };
            _skills.Children.Add(Facts(
                Fact("Time without damage", GraphText.Time(stats.NoDamage.Sum(s => s.Seconds)), tip: "All times of 3 s or more, without phase changes."),
                Fact("Longest", value)));
        }

        if (stats.Skills.Count > 0)
        {
            var table = stats.HasReadyTimes ? Table(2, 3) : Table();
            table.Add(Heads(["Skill", "Uses", .. stats.HasReadyTimes ? ["Off cooldown", "From skips"] : Array.Empty<string>(), "In burst", .. stats.HasReadyTimes ? ["Average delay", "Missed uses"] : Array.Empty<string>()]));
            foreach (var skill in stats.Skills)
            {
                table.Add(
                    [
                        Named(skill.Id), Cell($"{skill.Uses}"),
                        .. stats.HasReadyTimes
                            ? [Cell(StatsText.Count(skill.OffCooldown), StatsText.Unsplit(skill)), Cell(StatsText.Count(skill.FromSkips), StatsText.Unsplit(skill))]
                            : Array.Empty<FrameworkElement>(),
                        Cell($"{skill.InBurst}"),
                        .. stats.HasReadyTimes
                            ? [Cell(skill.Delay is { } d ? $"{StatsText.Seconds(d)} after ready" : StatsText.Unknown), Cell(StatsText.Missed(skill.Missed))]
                            : Array.Empty<FrameworkElement>(),
                    ], stats.HasReadyTimes && skill.OffCooldown is not null ? Split(skill) : null);
            }
            table.Margin = new Thickness(0, 8, 0, 0);
            _skills.Children.Add(table);
            _skills.Children.Add(Note(stats.HasReadyTimes
                ? "Off cooldown: used after the cooldown ran out. From skips: used after it was skipped or reset. Holding a skill for a burst also counts as delay."
                : "Skips, delay and missed uses need a fight recorded from now on."));
        }
        if (stats.Buffs.Count > 0)
        {
            var table = Table();
            table.Add([.. Heads("Buff", "", "Uptime", "Time")]);
            foreach (var buff in stats.Buffs)
            {
                var bar = new Border { Width = 130, Height = 6, CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
                bar.SetResourceReference(Border.BackgroundProperty, "Theme.Hover");
                bar.Child = new Border
                {
                    Width = bar.Width * Math.Clamp(buff.Share, 0, 1), CornerRadius = bar.CornerRadius, HorizontalAlignment = HorizontalAlignment.Left,
                    Background = page.Colors.Brush(GraphKeys.Buff(buff.Id)),
                };
                table.Add([Named(buff.Id), bar, Cell(StatsText.Share(buff.Share)), Cell(GraphText.Time(buff.Seconds))]);
            }
            table.Margin = new Thickness(0, 14, 0, 0);
            _skills.Children.Add(table);
        }
    }

    // The times something was on, each with its damage.
    private StatsTable Stretches(string what, IReadOnlyList<DamageStretch> stretches)
    {
        var table = Table();
        table.Add(Heads("Time", "Length", "Damage", "Share", "In burst"));
        for (var i = 0; i < stretches.Count; i++)
        {
            var stretch = stretches[i];
            table.Add([TimeButton(stretch.Time, $"{what} {i + 1}"), Cell(StatsText.Seconds(stretch.Time.Seconds)), Of(stretch.Damage), Of(stretch.Share, share: true), Cell(StatsText.InBurst(stretch))]);
        }
        return table;
    }

    // The first seconds in a line under a row whose columns gave way.
    private static TextBlock Under(IEnumerable<string> openings, double left, string after = "")
    {
        var under = Note("First " + string.Join(", ", FightStats.Openings.Zip(openings, (s, o) => $"{s:0} s: {o}")) + after);
        under.Margin = new Thickness(left, 2, 0, 2);
        return under;
    }

    // The two kinds of uses in a line under a row whose columns gave way.
    private static TextBlock Split(SkillStats skill)
    {
        var split = Note($"{skill.OffCooldown} off cooldown, {skill.FromSkips} from skips");
        (split.Margin, split.ToolTip) = (new Thickness(28, 0, 0, 2), StatsText.Unsplit(skill)); // under the name
        return split;
    }

    private DockPanel Named(string id) => StatsParts.Named(_looks.Name(id, _page!.Fight), _looks.Picture(id));

    private static TextBlock Of(Amount? amount, bool share = false) =>
        Cell(StatsText.Short(amount, share ? StatsText.Share : GraphText.Damage), StatsText.WhyInexact(amount));

    private static StatsTable Table(params int[] folding) => new(folding) { HorizontalAlignment = HorizontalAlignment.Left };

    private static Border Tile(StackPanel fact, string? tip)
    {
        fact.Margin = default;
        fact.VerticalAlignment = VerticalAlignment.Center;
        var tile = new Border { Child = fact, ToolTip = tip, Padding = new Thickness(12, 8, 12, 8), CornerRadius = new CornerRadius(6) };
        tile.SetResourceReference(Border.BackgroundProperty, "Theme.Panel");
        return tile;
    }
}
