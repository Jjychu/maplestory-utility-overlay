using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using MapleOverlay.Features.DamageGraph.Graph;
using static MapleOverlay.Features.DamageGraph.Stats.StatsParts;

namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>The kinds of parts to count, each to switch on and off, what each of them is of the fight, and the bursts among them.</summary>
internal sealed partial class StatsPanel
{
    private void FillStrip(StatsPage page)
    {
        _strip.Children.Clear();
        if (page.Whole.Parts.Count == 0)
        {
            return;
        }
        var (there, originKnown) = (PartKind.In(page.Scope), page.Choices.Origin is not null);
        var all = (there & ~page.Kinds) == 0;
        var buttons = new WrapPanel();
        Add(page.IsSection ? "Whole Section" : "Overall", "Count everything, or nothing if everything is counted", all, null, () => KindsWanted?.Invoke(all ? PartKinds.None : PartKinds.All));
        foreach (var kind in PartKind.Each)
        {
            var isThere = there.HasFlag(kind);
            // Bursts that may be minis have no button of their own: "Overall" counts them or not.
            if (kind == PartKinds.Unsure || (!isThere && kind == PartKinds.Origin && !originKnown))
            {
                continue;
            }
            var button = Add(StatsText.Name(kind, originKnown), isThere ? kind == PartKinds.Normal ? "The time outside of bursts" : "Count these, or leave them out" : $"There are none in this {page.Of}",
                isThere && page.Kinds.HasFlag(kind), ColorOf(page, kind), () => KindsWanted?.Invoke(page.Kinds ^ kind));
            button.IsEnabled = isThere;
            ToolTipService.SetShowOnDisabled(button, true);
        }
        _strip.Children.Add(new Border { Padding = new Thickness(Side, 0, Side, 4), Child = buttons });

        Button Add(string text, string tip, bool on, Brush? color, Action does)
        {
            var button = new Button { Content = text, Margin = new Thickness(0, 0, 6, 6), Padding = _alone ? new Thickness(12, 5, 12, 5) : new Thickness(9, 3, 9, 3), ToolTip = tip };
            AutomationProperties.SetName(button, text);
            AutomationProperties.SetItemStatus(button, on ? "On" : "");
            button.Click += (_, _) => does();
            if (!on)
            {
                button.SetResourceReference(BorderBrushProperty, "Theme.Line");
            }
            else if (color is null)
            {
                button.SetResourceReference(BackgroundProperty, "Theme.Text");
                button.SetResourceReference(BorderBrushProperty, "Theme.Text");
                button.SetResourceReference(Control.ForegroundProperty, "Theme.Bg");
            }
            else
            {
                (button.Background, button.BorderBrush, button.Foreground) = (color, color, InkOn(color));
            }
            buttons.Children.Add(button);
            return button;
        }
    }

    // Says how much it is also while it is counted; without any there is nothing to switch.
    private void FillLeaveOut(StatsPage page)
    {
        var there = Math.Round(page.Scope.WithoutDamage); // a moment at the edge of a section is none
        _leaveOutLine.Visibility = page.Whole.Damage is null ? Visibility.Collapsed : Visibility.Visible; // it can't be told
        (_leaveOut.IsChecked, _leaveOut.IsEnabled) = (page.Counting.LeaveOut, there > 0);
        _leaveOutLine.ToolTip = there > 0 ? "The stretches with diagonal lines on the graph: they count neither in times nor in DPS, nor in how long skills waited." : null;
        _leaveOutSays.Inlines.Clear();
        _leaveOutSays.SetResourceReference(TextBlock.ForegroundProperty, there > 0 ? "Theme.Text" : "Theme.Muted");
        _leaveOutSays.Inlines.Add("Leave out time without damage ");
        var much = new System.Windows.Documents.Run((there > 0 ? $"({GraphText.Time(there)})" : $"(none in this {page.Of})").Replace(' ', '\u00A0'));
        much.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Theme.Muted");
        _leaveOutSays.Inlines.Add(much);
    }

    private static Brush ColorOf(StatsPage page, PartKinds kind) => kind switch
    {
        PartKinds.Origin => page.Colors.Brush(GraphKeys.Origin),
        PartKinds.Burst => page.Colors.Brush(GraphKeys.Burst),
        PartKinds.Mini => page.Colors.Brush(GraphKeys.MiniBurst),
        PartKinds.Unsure => page.Colors.Brush(GraphKeys.UnknownBurst),
        _ => page.Colors.Normal,
    };

    // The player picks the colours of bursts: black or white, whichever can be read on it.
    private static Brush InkOn(Brush color) =>
        color is SolidColorBrush { Color: var c } && (0.3 * c.R) + (0.59 * c.G) + (0.11 * c.B) < 115 ? Brushes.White : Brushes.Black;

    private static string Called(string of) => char.ToUpperInvariant(of[0]) + of[1..];

    // What is counted, all together, and under it how much of the fight each kind did, also those that aren't counted.
    private void FillSelection(StatsPage page)
    {
        var (stats, of) = (page.Stats, page.Of);
        // Moments between parts are in none of them: everything is 100% all the same.
        Amount? share = ReferenceEquals(stats, page.Scope) && stats.Damage is not null ? new Amount(1, Certainty.Exact) : FightStats.Sum(stats.Parts.Select(p => p.Share));
        var tiles = new UniformGrid { Columns = _wide ? 4 : 2, Margin = new Thickness(0, 0, -6, 0) };
        foreach (var (what, value, tip) in new[]
        {
            ("DPS", StatsText.Short(stats.Dps, GraphText.Rate), StatsText.WhyInexact(stats.Dps) ?? "The damage divided by the time"),
            ("Damage", StatsText.Short(stats.Damage, GraphText.Damage), StatsText.WhyInexact(stats.Damage)),
            ("Time", page.IsNothing ? StatsText.Unknown : GraphText.Time(stats.Length), null),
            (_alone ? $"Share of the {Called(of)}" : $"Share of {Called(of)}", StatsText.Short(share, StatsText.Share), StatsText.WhyInexact(share)),
        })
        {
            var tile = Tile(Fact(what, value, size: _alone ? 18 : 17), page.IsNothing ? null : tip);
            (tile.Margin, tile.Padding) = (new Thickness(0, 0, 6, 6), _alone ? tile.Padding : new Thickness(10, 5, 6, 5));
            tiles.Children.Add(tile);
        }
        _tiles.Children.Add(tiles);

        var bar = new Grid { Height = 12, Margin = new Thickness(0, 6, 0, 6) };
        var legend = new WrapPanel();
        foreach (var kind in PartKind.Each.Where(k => PartKind.In(page.Scope).HasFlag(k)))
        {
            var part = FightStats.Sum(page.Scope.Parts.Where(p => PartKind.Of(p, page.Scope) == kind).Select(p => p.Share));
            var (name, color, opacity) = (StatsText.Name(kind, page.Choices.Origin is not null), ColorOf(page, kind), page.Kinds.HasFlag(kind) ? 1 : 0.3);
            var piece = new Border { Background = color, Opacity = opacity, ToolTip = $"{name}: {StatsText.Short(part, StatsText.Share)} of the {of}'s damage" };
            Grid.SetColumn(piece, bar.ColumnDefinitions.Count);
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(part?.Value ?? 0, GridUnitType.Star) });
            bar.Children.Add(piece);
            var number = Strong(StatsText.Short(part, StatsText.Share), 13);
            number.Margin = new Thickness(6, 0, 0, 0);
            legend.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 18, 2), Children = { Swatch(color), Text(name, "Theme.Muted"), number } });
        }
        if (bar.Children.Count > 0)
        {
            _tiles.Children.Add(bar);
            _tiles.Children.Add(legend);
        }
        if (page.IsNothing)
        {
            var nothing = Text("Nothing selected. Choose what to count above.", size: 13);
            nothing.Margin = new Thickness(0, 16, 0, 8);
            _tiles.Children.Add(nothing);
        }
        else
        {
            TellUnread(page);
        }
    }

    // Its head stays when other numbers are shown, so that a number in it can be dragged.
    private Border BurstSection()
    {
        var first = Text("First");
        first.Margin = new Thickness(0, 0, 8, 0);
        var says = new StackPanel { Orientation = Orientation.Horizontal, Children = { Switched(_first, first), _firstNumbers } };
        foreach (var part in new FrameworkElement[] { _originSwatch, _originSeconds, _firstSwatch, _firstSeconds, Text("s") })
        {
            _firstNumbers.Children.Add(part);
        }
        (_originSwatch.Margin, _firstSwatch.Margin) = (new Thickness(0, 0, 4, 0), new Thickness(0, 0, 4, 0));
        (_originSeconds.Margin, _firstSeconds.Margin) = (new Thickness(0, 0, 8, 0), new Thickness(0, 0, 5, 0));
        _burstFirst.Child = says;
        return HeadedList("Bursts", _burstFirst, _burstList);
    }

    private Border MiniSection() => HeadedList("Mini Bursts", _miniFirst, _miniList);

    private Border HeadedList(string head, Border first, StackPanel list)
    {
        DockPanel.SetDock(first, Dock.Right);
        var title = Fold(head, first, list);
        return Section(new StackPanel { Children = { new DockPanel { Margin = new Thickness(0, 0, 0, 8), Children = { first, title } }, list } }, 12);
    }

    private void TellFirst()
    {
        if (!_filling)
        {
            FirstWanted?.Invoke(_first.IsChecked == true, _originSeconds.Value, _firstSeconds.Value);
        }
    }

    // One number is enough for bursts of one kind. Both stay in a section, also where only one of them counts.
    private void FillFirst(StatsPage page)
    {
        var kinds = page.Whole.Bursts.Select(PartKind.Of).ToHashSet();
        var (origin, other) = (kinds.Contains(PartKinds.Origin), kinds.Any(k => k != PartKinds.Origin));
        _filling = true;
        (_first.IsChecked, _originSeconds.Value, _firstSeconds.Value) = (page.First, page.Counting.OriginFirst, page.Counting.First);
        _filling = false;
        _originSeconds.Visibility = origin ? Visibility.Visible : Visibility.Collapsed;
        _firstSeconds.Visibility = other ? Visibility.Visible : Visibility.Collapsed;
        _originSwatch.Visibility = _firstSwatch.Visibility = origin && other ? Visibility.Visible : Visibility.Collapsed;
        (_originSwatch.Background, _firstSwatch.Background) = (ColorOf(page, PartKinds.Origin), ColorOf(page, PartKinds.Burst));
        _firstNumbers.Opacity = page.First ? 1 : 0.6; // still to change: the total of the first seconds is always there
        _originSeconds.ToolTip = "The first seconds of Origin bursts";
        _firstSeconds.ToolTip = origin ? "The first seconds of all other bursts and of minis" : "The first seconds of bursts and minis";
        _first.ToolTip = "Show only the first seconds of each burst instead of all of it";
    }

    // The bursts that are counted, by kind, each with a click to look at it alone. Minis have a section of their own.
    private void FillBursts(StatsPage page)
    {
        _burstList.Children.Clear();
        _miniList.Children.Clear();
        var bursts = page.IsNothing ? [] : page.Stats.Bursts.Where(b => PartKind.Of(b) != PartKinds.Mini).ToList();
        var minis = page.IsNothing ? [] : page.Stats.Bursts.Where(b => PartKind.Of(b) == PartKinds.Mini).ToList();
        _bursts.Visibility = bursts.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        _minis.Visibility = minis.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (bursts.Count == 0 && minis.Count == 0)
        {
            return;
        }
        // The choice of first seconds is for both: it heads the bursts, or the minis where only those are.
        var (from, to) = bursts.Count > 0 ? (_miniFirst, _burstFirst) : (_burstFirst, _miniFirst);
        if (from.Child is { } choice)
        {
            from.Child = null;
            to.Child = choice;
        }
        FillFirst(page);
        if (bursts.Count > 0 && page.Stats.AllBursts is { } together)
        {
            var kinds = bursts.Where(b => b.Kind == BurstKind.Burst).Select(PartKind.Of).ToHashSet();
            var (origin, normal) = (StatsText.Number(page.Counting.OriginFirst), StatsText.Number(page.Counting.First));
            var first = kinds.Count > 1 ? _wide ? $"First {origin} s (Origin) + {normal} s (normal)" : $"First {origin} s + {normal} s" : $"First {(kinds.Contains(PartKinds.Origin) ? origin : normal)} s";
            var boxes = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, -6, 4) };
            boxes.Children.Add(TotalBox("All bursts, whole", together.Seconds, together.Damage, together.Share, together.Dps, !page.First));
            boxes.Children.Add(TotalBox(first, together.Start.Seconds, together.Start.Damage, together.Start.Share, together.Start.Dps, page.First));
            _burstList.Children.Add(boxes);
        }
        var originKnown = page.Choices.Origin is not null;
        Table(_burstList, "Burst", bursts);
        Table(_miniList, "Mini", minis);

        void Table(StackPanel list, string head, IReadOnlyList<BurstStats> of)
        {
            if (of.Count == 0)
            {
                return;
            }
            var table = new StatsTable(1, 3);
            table.AddHeads(head, "Duration", "Damage", "DPS", "Share");
            foreach (var kind in of.GroupBy(PartKind.Of).OrderBy(g => g.Key))
            {
                foreach (var burst in kind)
                {
                    Row(table, WithIgnore(page, burst, BurstButton(page, burst, ColorOf(page, kind.Key))), FightStats.SumOf([burst], page.Scope.Damage), strong: false,
                        page.Whole.Bursts.FirstOrDefault(b => b.Kind == burst.Kind && b.Number == burst.Number)?.Unseen);
                }
                if (kind.Count() > 1)
                {
                    var title = Strong(kind.Key switch { PartKinds.Origin => "All Origin Bursts", PartKinds.Burst => originKnown ? "All Normal Bursts" : "All Bursts", PartKinds.Mini => "All Minis", _ => "All of These" }, 12);
                    title.Margin = new Thickness(0, 2, 0, 2);
                    Row(table, title, FightStats.SumOf([.. kind], page.Scope.Damage), strong: true);
                }
            }
            list.Children.Add(table);
        }

        void Row(StatsTable table, FrameworkElement name, BurstSum sum, bool strong, string? unseen = null)
        {
            var start = sum.Start;
            var isPast = page.First && start.Seconds <= 0;
            var (damage, dps, share) = isPast ? (null, null, null) : page.First ? (start.Damage, start.Dps, start.Share) : (sum.Damage, sum.Dps, sum.Share);
            var lasted = isPast ? StatsText.Unknown : page.First ? StatsText.Lasted(start.Seconds, sum.Seconds) : StatsText.Lasted(sum.Seconds);
            var rate = StatsText.Short(dps, GraphText.Rate);
            List<TextBlock> cells = [Cell(lasted), Of(damage), Cell(rate, StatsText.WhyInexact(dps)), Of(share, share: true)];
            if (isPast)
            {
                cells.ForEach(c => c.ToolTip = "The section begins after its first seconds.");
            }
            if (strong)
            {
                cells.ForEach(c => c.FontWeight = FontWeights.SemiBold);
            }
            var under = Note(isPast ? "after its first seconds" : $"{lasted}, {rate}");
            under.Margin = new Thickness(16, 0, 0, 2);
            table.Add([name, .. cells], under, NotSeen(unseen));
        }
    }

    private DockPanel WithIgnore(StatsPage page, BurstStats burst, Button name)
    {
        var whole = page.Whole.Bursts.FirstOrDefault(b => b.Kind == burst.Kind && b.Number == burst.Number) ?? burst;
        var ignore = IconButton(Ignore, $"Ignore {StatsText.Name(burst.Kind, burst.Number, page.Whole.Bursts)}", "Ignore this burst: it is left out of the burst numbers, and its damage counts as normal time");
        ignore.SetResourceReference(StyleProperty, "Plain");
        ignore.SetResourceReference(Control.ForegroundProperty, "Theme.Muted");
        (ignore.Padding, ignore.Margin, ignore.VerticalAlignment, ignore.Cursor) = (new Thickness(2), default, VerticalAlignment.Center, System.Windows.Input.Cursors.Hand);
        ((FrameworkElement)ignore.Content).LayoutTransform = new ScaleTransform(0.75, 0.75);
        ignore.Click += (_, _) => IgnoreWanted?.Invoke(whole.Time.From, true);
        DockPanel.SetDock(ignore, Dock.Right);
        return new DockPanel { HorizontalAlignment = HorizontalAlignment.Left, Children = { ignore, name } };
    }

    // Those of the whole fight, whatever is selected, so that they can always be taken back.
    private void FillIgnored(StatsPage page)
    {
        _ignoredList.Children.Clear();
        _ignored.Visibility = page.Whole.Ignored.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        foreach (var burst in page.Whole.Ignored)
        {
            var name = StatsText.Name(burst.Kind, burst.Number, page.Whole.Ignored);
            var again = new Button { Content = "Count Again", FontSize = 12, Padding = new Thickness(8, 2, 8, 2), ToolTip = "Count it as a burst in the stats again", VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(again, $"Count {name} Again");
            again.Click += (_, _) => IgnoreWanted?.Invoke(burst.Time.From, false);
            DockPanel.SetDock(again, Dock.Right);
            var swatch = Swatch(ColorOf(page, PartKind.Of(burst)));
            swatch.Opacity = 0.5;
            DockPanel.SetDock(swatch, Dock.Left);
            var about = Text($"at {GraphText.Time(burst.Time.From)}, {StatsText.Lasted(burst.Seconds)}, {StatsText.Short(burst.Damage, GraphText.Damage)}", "Theme.Muted");
            about.TextWrapping = TextWrapping.Wrap;
            _ignoredList.Children.Add(new DockPanel { Margin = new Thickness(0, 3, 0, 3), Children = { again, swatch, new StackPanel { Children = { Text(name), about } } } });
        }
        if (page.Whole.Ignored.Count > 0)
        {
            _ignoredList.Children.Add(Note("Left out of the burst numbers. Their damage counts as normal time."));
        }
    }

    // The time outside of bursts that is counted, each stretch with a click to look at it alone.
    private void FillNormal(StatsPage page)
    {
        _normalList.Children.Clear();
        var parts = page.Stats.Parts.Where(p => p.Kind is null).ToList();
        _normal.Visibility = page.IsNothing || parts.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (_normal.Visibility != Visibility.Visible)
        {
            return;
        }
        var table = new StatsTable(1, 3);
        table.AddHeads("Part", "Duration", "Damage", "DPS", "Share");
        foreach (var part in parts)
        {
            Row(PartButton(page, part, ColorOf(page, PartKinds.Normal)), part.Seconds, part.Damage, part.Share, strong: false);
        }
        if (parts.Count > 1)
        {
            var title = Strong("All Normal", 12);
            title.Margin = new Thickness(0, 2, 0, 2);
            Row(title, parts.Sum(p => p.Seconds), FightStats.Sum(parts.Select(p => p.Damage)), FightStats.Sum(parts.Select(p => p.Share)), strong: true);
        }
        _normalList.Children.Add(table);

        void Row(FrameworkElement name, double seconds, Amount? damage, Amount? share, bool strong)
        {
            var dps = FightStats.Rate(damage, seconds);
            var (lasted, rate) = (StatsText.Lasted(seconds), StatsText.Short(dps, GraphText.Rate));
            List<TextBlock> cells = [Cell(lasted), Of(damage), Cell(rate, StatsText.WhyInexact(dps)), Of(share, share: true)];
            if (strong)
            {
                cells.ForEach(c => c.FontWeight = FontWeights.SemiBold);
            }
            var under = Note($"{lasted}, {rate}");
            under.Margin = new Thickness(16, 0, 0, 2);
            table.Add([name, .. cells], under);
        }
    }

    private Button PartButton(StatsPage page, FightPart part, Brush color)
    {
        var whole = page.Whole.Parts.FirstOrDefault(p => p.Kind == part.Kind && p.Number == part.Number) ?? part;
        var name = StatsText.Name(part, page.Whole.Bursts);
        var swatch = Swatch(color);
        DockPanel.SetDock(swatch, Dock.Left);
        var title = Text(name);
        var alone = page.Scope.Section == whole.Time;
        var button = new Button
        {
            Content = new DockPanel { Children = { swatch, title } }, Tag = part, Padding = new Thickness(0, 1, 4, 1), HorizontalAlignment = HorizontalAlignment.Left, Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = $"{StatsText.Between(whole.Time)}. {(alone ? "Click for the whole fight again." : "Click to highlight it on the graph and see it alone.")}",
        };
        button.SetResourceReference(StyleProperty, "Plain");
        AutomationProperties.SetName(button, $"{name}, {StatsText.Between(whole.Time)}");
        button.Click += (_, _) => SectionWanted?.Invoke(alone ? null : whole.Time);
        return button;
    }

    // What all bursts come to. The one that the lines under it add up to is outlined.
    private static Border TotalBox(string what, double seconds, Amount? damage, Amount? share, Amount? dps, bool isShown)
    {
        var part = Strong(StatsText.Short(share, StatsText.Share), 16);
        part.ToolTip = StatsText.WhyInexact(share);
        DockPanel.SetDock(part, Dock.Right);
        var done = Strong(StatsText.Short(damage, GraphText.Damage), 16);
        (done.ToolTip, done.TextTrimming) = (StatsText.WhyInexact(damage), TextTrimming.CharacterEllipsis);
        var title = Text(what, "Theme.Muted");
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        var box = Tile(new StackPanel { Children = { title, new DockPanel { Children = { part, done } }, Text($"{StatsText.Lasted(seconds)}, {StatsText.Short(dps, GraphText.Rate)}", "Theme.Muted") } }, null);
        (box.Margin, box.Padding, box.BorderThickness) = (new Thickness(0, 0, 6, 6), new Thickness(9, 5, 9, 6), new Thickness(1));
        box.SetResourceReference(BorderBrushProperty, isShown ? "Theme.Accent" : "Theme.Card");
        AutomationProperties.SetName(box, what);
        AutomationProperties.SetItemStatus(box, isShown ? "Shown in the list" : "");
        return box;
    }

    // "(end not seen)", and why on pointing; null if it was seen.
    private static TextBlock? NotSeen(string? why)
    {
        if (why is null)
        {
            return null;
        }
        var note = Text($"({GraphText.EndNotSeen})", "Theme.Warn");
        note.ToolTip = why;
        return note;
    }

    private Button BurstButton(StatsPage page, BurstStats burst, Brush color)
    {
        var whole = page.Whole.Bursts.FirstOrDefault(b => b.Kind == burst.Kind && b.Number == burst.Number) ?? burst;
        var name = StatsText.Name(burst.Kind, burst.Number, page.Whole.Bursts);
        var title = Text(name);
        title.TextWrapping = TextWrapping.Wrap; // "(Origin)" goes under it where there is no room
        var swatch = Swatch(color);
        DockPanel.SetDock(swatch, Dock.Left);
        var line = new DockPanel { Children = { swatch, title } };
        if (whole.Time != burst.Time)
        {
            title.Inlines.Add(new System.Windows.Documents.Run(" (part)") { Foreground = TryFindResource("Theme.Muted") as Brush ?? title.Foreground });
        }
        var alone = page.Scope.Section == whole.Time;
        var against = whole.Kind == BurstKind.Unknown || whole.BelowBest is null ? "" : StatsText.AgainstBest(whole.BelowBest, page.Whole.Bursts.Count(b => b.Kind == whole.Kind) == 1);
        var button = new Button
        {
            Content = line, Tag = burst, Padding = new Thickness(0, 1, 4, 1), HorizontalAlignment = HorizontalAlignment.Left, Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = $"{StatsText.Between(whole.Time)}{(against.Length > 0 ? $", {char.ToLowerInvariant(against[0])}{against[1..]}" : "")}. {(alone ? "Click for the whole fight again." : "Click to highlight it on the graph and see it alone.")}",
        };
        button.SetResourceReference(StyleProperty, "Plain");
        AutomationProperties.SetName(button, $"{name}, {StatsText.Between(whole.Time)}");
        button.Click += (_, _) => SectionWanted?.Invoke(alone ? null : whole.Time);
        return button;
    }

    // How long the picked buff was up and the damage done in that time, and each time it was, to open for the skills used in it.
    private void FillBuffDetail(StatsPage page, BuffDetail detail)
    {
        var all = detail.All;
        if (!_wide)
        {
            var tiles = new UniformGrid { Columns = 2, Margin = new Thickness(0, 2, -6, 2) };
            foreach (var (what, value, tip) in new[]
            {
                ("Duration", GraphText.Time(all.Seconds), $"{StatsText.Share(all.Share)} of the time that is counted"),
                ("Damage During It", StatsText.Short(all.Damage, GraphText.Damage), StatsText.WhyInexact(all.Damage)),
                ("DPS During It", StatsText.Short(all.Dps, GraphText.Rate), StatsText.WhyInexact(all.Dps)),
                (_alone ? $"Share of the {page.Of}" : $"Share of {page.Of}", StatsText.Short(all.DamageShare, StatsText.Share), StatsText.WhyInexact(all.DamageShare)),
            })
            {
                var tile = Tile(Fact(what, value, size: 17), tip);
                (tile.Margin, tile.Padding) = (new Thickness(0, 0, 6, 6), _alone ? tile.Padding : new Thickness(10, 5, 6, 5));
                tiles.Children.Add(tile);
            }
            _buffTimes.Children.Add(tiles);
        }
        var table = new StatsTable(1, 3, 4) { FoldsHeads = true };
        table.AddHeads("Up at", "Duration", "Damage", "DPS", "Share");
        if (detail.Times.Count > 1)
        {
            Add(null, "All Times Together", all.Seconds, all.Damage, all.Dps, all.DamageShare,
                [.. detail.Times.SelectMany(t => t.Used).GroupBy(u => u.Id).Select(g => new PartUse(g.Key, g.Sum(u => u.Uses), g.Sum(u => u.FromSkips)))]);
        }
        foreach (var time in detail.Times)
        {
            Add(time.Time.From, GraphText.Time(time.Time.From), time.Seconds, time.Damage, time.Dps, time.Share, time.Used, time.Unseen);
        }
        _buffTimes.Children.Add(table);

        void Add(double? from, string name, double seconds, Amount? damage, Amount? dps, Amount? share, IReadOnlyList<PartUse> used, string? unseen = null)
        {
            var key = (all.Id, from);
            var (arrow, title) = (Text("", "Theme.Muted"), Text(name));
            arrow.Width = 14;
            var head = new Button
            {
                Content = new DockPanel { Background = Brushes.Transparent, Children = { arrow, title } },
                HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(0, 1, 0, 1), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "The skills used in that time",
            };
            head.SetResourceReference(StyleProperty, "Plain");
            AutomationProperties.SetName(head, $"Skills used: {name}");
            var (lasted, rate, part) = (StatsText.Lasted(seconds), StatsText.Short(dps, GraphText.Rate), StatsText.Short(share, StatsText.Share));
            TextBlock[] cells = [Cell(lasted), Of(damage), Cell(rate, StatsText.WhyInexact(dps)), Of(share, share: true)];
            var under = Note($"{lasted}, {rate}, {part} of the {page.Of}");
            under.Margin = new Thickness(14, 0, 0, 2);
            if (from is null)
            {
                foreach (var text in cells.Append(title))
                {
                    text.FontWeight = FontWeights.SemiBold;
                }
            }
            var skills = Facts([.. used.Select(Used)]);
            skills.Margin = new Thickness(14, 2, 0, 3);
            if (used.Count == 0)
            {
                skills.Children.Add(Text("No skill used", "Theme.Muted"));
            }
            head.Click += (_, _) => Switch();
            foreach (var text in cells.Append(under))
            {
                text.Cursor = System.Windows.Input.Cursors.Hand;
                text.MouseLeftButtonUp += (_, _) => Switch();
            }
            Turn();
            table.Add([head, .. cells], under, NotSeen(unseen), skills);

            void Switch()
            {
                if (!_openTimes.Remove(key))
                {
                    _openTimes.Add(key);
                }
                Turn();
            }

            void Turn()
            {
                var open = _openTimes.Contains(key);
                (arrow.Text, skills.Visibility) = (open ? "▾" : "▸", open ? Visibility.Visible : Visibility.Collapsed);
                AutomationProperties.SetItemStatus(head, open ? "Open" : "Closed");
            }
        }
    }
}
