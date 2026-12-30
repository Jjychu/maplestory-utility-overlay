using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using MapleOverlay.Features.DamageGraph.Graph;
using static MapleOverlay.Features.DamageGraph.Stats.StatsParts;

namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>What stands on the page: the main numbers, the parts of the fight, the skills and the buffs.</summary>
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
        var number = Strong(StatsText.Short(stats.Damage, GraphText.Damage), 18);
        DockPanel.SetDock(number, Dock.Right);
        var total = Tile(new DockPanel { Children = { number, Text("Total damage", "Theme.Muted") } }, StatsText.WhyInexact(stats.Damage));
        var length = Tile(Fact("Length", GraphText.Time(stats.Length), size: 18), null);
        var bursts = Tile(Fact("In bursts", StatsText.Short(stats.InBursts, StatsText.Share), size: 18),
            string.Join(" ", new[] { "The share of the damage that was done in bursts and mini bursts.", StatsText.WhyInexact(stats.InBursts) }.OfType<string>()));
        var tiles = new Grid
        {
            Margin = new Thickness(0, 0, -6, 0),
            ColumnDefinitions = { new() { Width = new GridLength(1.35, GridUnitType.Star) }, new(), new() },
            RowDefinitions = { new() { Height = GridLength.Auto }, new() { Height = GridLength.Auto } },
        };
        Grid.SetRowSpan(active, 2);
        Grid.SetColumnSpan(total, 2);
        foreach (var (tile, row, column) in new[] { (active, 0, 0), (total, 0, 1), (length, 1, 1), (bursts, 1, 2) })
        {
            tile.Margin = new Thickness(0, 0, 6, 6);
            Grid.SetRow(tile, row);
            Grid.SetColumn(tile, column);
            tiles.Children.Add(tile);
        }
        _tiles.Children.Add(tiles);
        if (StatsText.Unread(stats.ReadShare, page.IsSection) is { } unread)
        {
            _tiles.Children.Add(Note(unread));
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

    // Always those of the whole fight, so that another one can be picked.
    private void FillParts(StatsPage page)
    {
        _parts.Children.Clear();
        _rows.Clear();
        var (whole, listed) = (page.Whole, page.Whole.Parts.Where(p => Fits(p.Kind)).ToList());
        if (_filter != PartFilter.All && whole.Groups.FirstOrDefault(g => Fits(g.Kind)) is { Count: > 1 } group)
        {
            var summary = new UniformGrid
            {
                Rows = 1, Margin = new Thickness(Side, 0, Side, 10), Background = Brushes.Transparent, ToolTip = "Those that were cut short or not fully read don't count here.",
                Children = { Beside("Best", group.Best), Beside("Average", group.Average), Beside("Worst", group.Worst) },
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
        var name = StatsText.Name(part);
        var line = new Grid();
        var cells = new List<FrameworkElement> { Swatch(part.Kind is { } kind ? page.Colors.Brush(GraphKeys.Of(kind)) : null), Strong(name, 13), Text(StatsText.Between(part.Time), "Theme.Muted", 13), Of(part.Damage), Of(part.Share, share: true) };
        ((TextBlock)cells[3]).FontWeight = FontWeights.SemiBold;
        ((TextBlock)cells[4]).SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        cells.Add(burst is null ? Text("") : Against(page, burst));
        for (var i = 0; i < cells.Count; i++)
        {
            // As wide as in the other rows; what is left is for how it compares.
            line.ColumnDefinitions.Add(i == cells.Count - 1 ? new ColumnDefinition() : new ColumnDefinition { Width = GridLength.Auto, SharedSizeGroup = $"Part{i}" });
            cells[i].Margin = new Thickness(0, 0, i is 0 ? 8 : i == cells.Count - 1 ? 0 : 12, 0);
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

    private static TextBlock Against(StatsPage page, BurstStats burst)
    {
        var only = page.Whole.Bursts.Count(b => b.Kind == burst.Kind) == 1;
        var against = Cell(burst.Kind == BurstKind.Unknown ? "" : StatsText.AgainstBest(burst.BelowBest, only), burst.BelowBest is null ? "Cut short or not fully read, so it can't be compared." : null,
            burst.BelowBest switch { null => "Theme.Muted", <= 0 => "Theme.Ok", _ => "Theme.Warn" });
        against.TextTrimming = TextTrimming.CharacterEllipsis;
        against.ToolTip ??= against.Text.Length > 0 ? against.Text : null;
        return against;
    }

    // What opens under a part: how a burst went, and what can be done with the part.
    private StackPanel More(StatsPage page, FightPart part, BurstStats? burst, string name)
    {
        var more = new StackPanel { Margin = new Thickness(Side + 18, 2, Side, 10) };
        if (burst is not null)
        {
            var facts = new WrapPanel { Margin = new Thickness(0, 0, 0, 2) };
            for (var i = 0; i < FightStats.Openings.Length; i++)
            {
                Add(i == 0 ? $"First {FightStats.Openings[i]:0} s" : $"{FightStats.Openings[i]:0} s", StatsText.Short(burst.Opening[i], GraphText.Damage),
                    burst.Opening[i] is null ? "It was shorter than that, or this wasn't read." : StatsText.WhyInexact(burst.Opening[i]));
            }
            if (burst.HpLost is not null)
            {
                Add("Boss HP lost", StatsText.Short(burst.HpLost, GraphText.Percent), StatsText.WhyInexact(burst.HpLost));
            }
            if (burst.WithOrigin is { } origin)
            {
                Add("Origin", origin ? "Used" : "Not used", null);
            }
            more.Children.Add(facts);

            void Add(string what, string value, string? tip)
            {
                var fact = Fact(what, value, size: 13, tip: tip);
                (fact.Margin, fact.MinWidth) = (new Thickness(0, 0, 6, 4), 76); // five side by side, less where there is no room
                facts.Children.Add(fact);
            }
        }

        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        if (part.Time != page.Stats.Section)
        {
            buttons.Children.Add(Do("Only this", $"Only {name}", "Show the stats of this part alone", () => SectionWanted?.Invoke(part.Time)));
        }
        var linked = page.Fight.Recording is not null;
        var watch = Do("Watch in recording", $"Watch {name} in the recording", linked ? null : "Link a video of this fight first, with \"Recording\" over the graph", () => WatchWanted?.Invoke(part.Time.From));
        watch.IsEnabled = linked;
        ToolTipService.SetShowOnDisabled(watch, true);
        buttons.Children.Add(watch);
        more.Children.Add(buttons);
        return more;

        static Button Do(string text, string called, string? tip, Action does)
        {
            var button = new Button { Content = text, FontSize = 12, ToolTip = tip, Margin = new Thickness(0, 0, 6, 0) };
            button.SetResourceReference(BackgroundProperty, "Theme.Card");
            button.SetResourceReference(Control.BorderBrushProperty, "Theme.Control");
            AutomationProperties.SetName(button, called);
            button.Click += (_, _) => does();
            return button;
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

    private void FillSkills(StatsPage page)
    {
        var stats = page.Stats;
        var content = Fresh(_skills, "Skills");
        if (stats.Skills.Count == 0)
        {
            content.Children.Add(Text($"No skill was recorded {StatsText.In(page.IsSection)}.", "Theme.Muted"));
            return;
        }
        var table = stats.HasReadyTimes ? new StatsTable(2, 3) : new StatsTable();
        table.HorizontalAlignment = HorizontalAlignment.Left;
        table.Add(Heads(["Skill", "Uses", .. stats.HasReadyTimes ? ["Off cooldown", "From skips"] : Array.Empty<string>(), "In burst"]));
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
                    Cell($"{skill.InBurst}"),
                ], stats.HasReadyTimes && skill.OffCooldown is not null ? Split(skill) : null);
        }
        content.Children.Add(table);
        content.Children.Add(Note(stats.HasReadyTimes
            ? "Off cooldown: used after the cooldown ran out. From skips: used after it was skipped or reset."
            : "Which uses came from skips isn't known: this fight was recorded before the app kept that."));
    }

    private void FillBuffs(StatsPage page)
    {
        var stats = page.Stats;
        var content = Fresh(_buffs, "Buffs and binds");
        if (stats.Buffs.Count == 0)
        {
            content.Children.Add(Text("No buff or bind was recorded in this fight.", "Theme.Muted"));
            return;
        }
        var table = new StatsTable { HorizontalAlignment = HorizontalAlignment.Left };
        table.Add(Heads("Buff", "Up", "Uptime", "Damage in it", "Share"));
        foreach (var buff in stats.Buffs)
        {
            var name = Text(_looks.Name(buff.Id, page.Fight));
            (name.TextTrimming, name.ToolTip) = (TextTrimming.CharacterEllipsis, name.Text);
            var swatch = Swatch(page.Colors.Brush(buff.Id is null || page.BuffIds.Contains(buff.Id) ? GraphKeys.Buff(buff.Id) : GraphKeys.Skill(buff.Id)));
            DockPanel.SetDock(swatch, Dock.Left);
            var damage = Of(buff.Damage);
            damage.FontWeight = FontWeights.SemiBold;
            table.Add([new DockPanel { MinHeight = 20, Children = { swatch, name } }, Cell(GraphText.Time(buff.Seconds)), Cell(StatsText.Share(buff.Share)), damage, Of(buff.DamageShare, share: true)]);
        }
        content.Children.Add(table);
        content.Children.Add(Note("Damage in it: all the damage done while it was up."));
        if (page.Choices.Ror is null)
        {
            content.Children.Add(Note("To see Ring of Restraint on top, choose which one it is in the settings above."));
        }
    }

    // The two kinds of uses in a line under a row whose columns gave way.
    private static TextBlock Split(SkillStats skill)
    {
        var split = Note($"{skill.OffCooldown} off cooldown, {skill.FromSkips} from skips");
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
