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
        Add(page.IsSection ? "Whole section" : "Overall", "Count everything, or nothing if everything is counted", all, null, () => KindsWanted?.Invoke(all ? PartKinds.None : PartKinds.All));
        foreach (var kind in PartKind.Each)
        {
            var isThere = there.HasFlag(kind);
            if (!isThere && (kind == PartKinds.Unsure || (kind == PartKinds.Origin && !originKnown)))
            {
                continue; // rare, or not told apart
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

    private static Brush ColorOf(StatsPage page, PartKinds kind) => kind switch
    {
        PartKinds.Origin => page.Colors.Origin,
        PartKinds.Burst => page.Colors.Brush(GraphKeys.Burst),
        PartKinds.Mini => page.Colors.Brush(GraphKeys.MiniBurst),
        PartKinds.Unsure => page.Colors.Brush(GraphKeys.UnknownBurst),
        _ => page.Colors.Normal,
    };

    // The player picks the colours of bursts: black or white, whichever can be read on it.
    private static Brush InkOn(Brush color) =>
        color is SolidColorBrush { Color: var c } && (0.3 * c.R) + (0.59 * c.G) + (0.11 * c.B) < 115 ? Brushes.White : Brushes.Black;

    // What is counted, all together, and under it how much of the fight each kind did, also those that aren't counted.
    private void FillSelection(StatsPage page)
    {
        var (stats, of) = (page.Stats, page.Of);
        // Moments between parts are in none of them: everything is 100% all the same.
        Amount? share = ReferenceEquals(stats, page.Scope) && stats.Damage is not null ? new Amount(1, Certainty.Exact) : FightStats.Sum(stats.Parts.Select(p => p.Share));
        var tiles = new UniformGrid { Columns = _wide ? 4 : 2, Margin = new Thickness(0, 0, -6, 0) };
        foreach (var (what, value, tip) in new[]
        {
            ("Active DPS", StatsText.Rate(stats.ActiveDps), $"Over the {GraphText.Time(stats.ActiveSeconds)} in which you did damage: phase changes, times without damage and what wasn't read are left out."),
            ("Damage", StatsText.Short(stats.Damage, GraphText.Damage), StatsText.WhyInexact(stats.Damage)),
            ("Time", page.IsNothing ? StatsText.Unknown : GraphText.Time(stats.Length), null),
            (_alone ? $"Share of the {of}" : $"Share of {of}", StatsText.Short(share, StatsText.Share), StatsText.WhyInexact(share)),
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

    // The bursts that are counted, by kind, each with a click to look at it alone.
    private void FillBursts(StatsPage page)
    {
        _bursts.Children.Clear();
        if (page.IsNothing || page.Stats.Bursts.Count == 0)
        {
            return;
        }
        var bursts = page.Stats.Bursts;
        var (hasBurst, hasOrigin) = (bursts.Any(b => b.Kind == BurstKind.Burst), bursts.Any(b => b.WithOrigin == true && b.Kind == BurstKind.Burst));
        var table = new StatsTable(2, 3) { HorizontalAlignment = HorizontalAlignment.Left };
        table.Add(Heads(["Burst", "Damage", "Share", "DPS", .. hasBurst ? [First(FightStats.NormalSeconds)] : Array.Empty<string>(), .. hasOrigin ? [First(FightStats.OriginSeconds)] : Array.Empty<string>()]));
        var originKnown = page.Choices.Origin is not null;
        foreach (var kind in bursts.GroupBy(PartKind.Of).OrderBy(g => g.Key))
        {
            foreach (var burst in kind)
            {
                Row(BurstButton(page, burst, ColorOf(page, kind.Key)), FightStats.SumOf(BurstSet.All, [burst], page.Scope.Damage), strong: false);
            }
            if (kind.Count() > 1)
            {
                Total(kind.Key switch { PartKinds.Origin => "All Origin bursts", PartKinds.Burst => originKnown ? "All normal bursts" : "All bursts", PartKinds.Mini => "All minis", _ => "All of these" }, [.. kind]);
            }
            if (kind.Key == PartKinds.Burst && page.Stats.Split.Count > 1)
            {
                Total("All bursts", [.. bursts.Where(b => b.Kind == BurstKind.Burst)]); // right under its two kinds
            }
        }
        var content = Fresh(_bursts, "Bursts");
        content.Children.Add(table);
        if (hasBurst)
        {
            content.Children.Add(Note($"First {FightStats.NormalSeconds:0} s{(hasOrigin ? $" and first {FightStats.OriginSeconds:0} s" : "")}: the share of the {page.Of}'s damage done in that time from the start of the burst.{(hasOrigin ? $" The {FightStats.OriginSeconds:0} s are only for Origin bursts." : "")}"));
        }

        string First(double seconds) => _alone ? $"First {seconds:0} s" : $"{seconds:0} s"; // no room for more beside the graph

        void Total(string name, IReadOnlyList<BurstStats> some)
        {
            var title = Strong(name, 12);
            title.Margin = new Thickness(0, 2, 0, 2);
            Row(title, FightStats.SumOf(BurstSet.All, some, page.Scope.Damage), strong: true);
        }

        void Row(FrameworkElement name, BurstSum sum, bool strong)
        {
            var rate = StatsText.Short(sum.Dps, GraphText.Rate);
            List<TextBlock> cells = [Of(sum.Damage), Of(sum.Share, share: true), Cell(rate, StatsText.WhyInexact(sum.Dps))];
            if (hasBurst)
            {
                cells.Add(OfFirst(sum.NormalShare, bursts: name is Button { Tag: BurstStats { Kind: not BurstKind.Burst } } ? 0 : sum.NormalShare is null && strong ? 0 : 1));
            }
            if (hasOrigin)
            {
                cells.Add(OfFirst(sum.OriginShare, bursts: name is Button { Tag: BurstStats { Kind: BurstKind.Burst, WithOrigin: true } } || sum.OriginShare is not null ? 1 : 0));
            }
            if (strong)
            {
                cells.ForEach(c => c.FontWeight = FontWeights.SemiBold);
            }
            var under = Note($"{StatsText.Short(sum.Share, StatsText.Share)} of the {page.Of}, {rate}");
            under.Margin = new Thickness(16, 0, 0, 2);
            table.Add([name, .. cells], under);
        }

        static TextBlock OfFirst(Amount? share, int bursts) => bursts == 0 ? Text("")
            : Cell(StatsText.Short(share, StatsText.Share), share is null ? "This wasn't read, or the section cuts it off." : StatsText.WhyInexact(share));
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
        if (whole.Unseen is not null)
        {
            // In the name, so that it goes under it where there is no room; its own spaces don't break, to keep it in one piece.
            title.Inlines.Add(new System.Windows.Documents.Run(" "));
            var unseen = new System.Windows.Documents.Run($"({GraphText.EndNotSeen})".Replace(' ', '\u00A0')) { ToolTip = whole.Unseen };
            unseen.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Theme.Warn");
            title.Inlines.Add(unseen);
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

    private static readonly Brush[] WayColors = [Solid("#4B9BF0"), Solid("#E05A8A"), Solid("#8A90A0")];

    private static SolidColorBrush Solid(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    // Each skill with a bar of how it came ready for its uses.
    private void FillSkillBars(StatsPage page, StackPanel content)
    {
        var stats = page.Stats;
        string[] ways = ["off cooldown", "from skips", "not seen directly"];
        var shown = stats.Skills.Any(s => s.NotSeen > 0) ? 3 : 2;
        foreach (var skill in stats.Skills)
        {
            var row = new DockPanel();
            var numbers = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(numbers, Dock.Right);
            row.Children.Add(numbers);
            row.Children.Add(Named(_looks.Name(skill.Id, page.Fight), _looks.Picture(skill.Id)));
            numbers.Children.Add(Strong($"{skill.Uses}", 13));
            var box = new StackPanel { Margin = new Thickness(0, 0, 0, 9), Background = Brushes.Transparent, Children = { row } };
            if (stats.HasReadyTimes)
            {
                int[] uses = [skill.OffCooldown ?? 0, skill.FromSkips ?? 0, skill.NotSeen ?? skill.Uses];
                var split = Text(string.Join(" / ", uses.Take(shown)), "Theme.Muted");
                split.Margin = new Thickness(8, 0, 0, 0);
                numbers.Children.Add(split);
                var bar = new Grid { Height = 5, Margin = new Thickness(0, 3, 0, 0) };
                for (var i = 0; i < uses.Length; i++)
                {
                    bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(uses[i], GridUnitType.Star) });
                    var piece = new Border { Background = WayColors[i] };
                    Grid.SetColumn(piece, i);
                    bar.Children.Add(piece);
                }
                box.Children.Add(bar);
                box.ToolTip = string.Join(", ", uses.Take(shown).Select((u, i) => $"{u} {ways[i]}"));
            }
            content.Children.Add(box);
        }
        if (stats.HasReadyTimes)
        {
            var legend = new WrapPanel();
            for (var i = 0; i < shown; i++)
            {
                legend.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 0), Children = { Swatch(WayColors[i]), Text($"{char.ToUpperInvariant(ways[i][0])}{ways[i][1..]}", "Theme.Muted") } });
            }
            content.Children.Add(legend);
        }
    }

    // How long the picked buff was up and the damage done in that time, and each time it was, to open for the skills used in it.
    private void FillBuffDetail(BuffDetail detail)
    {
        var tiles = new UniformGrid { Columns = 2, Margin = new Thickness(0, 2, -6, 2) };
        foreach (var (what, value, tip) in new[]
        {
            ("Duration", GraphText.Time(detail.All.Seconds), $"{StatsText.Share(detail.All.Share)} of the time that is counted"),
            ("Damage during it", StatsText.Short(detail.All.Damage, GraphText.Damage), StatsText.WhyInexact(detail.All.Damage)),
        })
        {
            var tile = Tile(Fact(what, value, size: 18), tip);
            (tile.Margin, tile.Padding) = (new Thickness(0, 0, 6, 6), _alone ? tile.Padding : new Thickness(10, 5, 6, 5));
            tiles.Children.Add(tile);
        }
        _buffTimes.Children.Add(tiles);
        if (detail.Times.Count > 1)
        {
            Add(null, "All times together", detail.All.Seconds, detail.All.Damage,
                [.. detail.Times.SelectMany(t => t.Used).GroupBy(u => u.Id).Select(g => new PartUse(g.Key, g.Sum(u => u.Uses), g.Sum(u => u.FromSkips)))]);
        }
        foreach (var time in detail.Times)
        {
            Add(time.Time.From, GraphText.Time(time.Time.From), time.Seconds, time.Damage, time.Used, time.Unseen);
        }

        void Add(double? from, string name, double seconds, Amount? damage, IReadOnlyList<PartUse> used, string? unseen = null)
        {
            var key = (detail.All.Id, from);
            var (arrow, number, title) = (Text("", "Theme.Muted"), Of(damage), Text(name, size: 13));
            arrow.Width = 14;
            number.FontWeight = FontWeights.SemiBold;
            DockPanel.SetDock(number, Dock.Right);
            var lasted = Text($"for {GraphText.Seconds(seconds)}" + (unseen is null ? "" : $", {GraphText.EndNotSeen}"), unseen is null ? "Theme.Muted" : "Theme.Warn");
            lasted.ToolTip = unseen;
            lasted.Margin = new Thickness(8, 0, 0, 0);
            var head = new Button
            {
                Content = new DockPanel { Background = Brushes.Transparent, Children = { number, arrow, title, lasted } },
                HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(0, 4, 0, 4), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = "The skills used in that time",
            };
            head.SetResourceReference(StyleProperty, "Plain");
            AutomationProperties.SetName(head, $"Skills used: {name}");
            var skills = Facts([.. used.Select(Used)]);
            skills.Margin = new Thickness(14, 2, 0, 6);
            if (used.Count == 0)
            {
                skills.Children.Add(Text("No skill used", "Theme.Muted"));
            }
            head.Click += (_, _) =>
            {
                if (!_openTimes.Remove(key))
                {
                    _openTimes.Add(key);
                }
                Turn();
            };
            Turn();
            var row = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Child = new StackPanel { Children = { head, skills } } };
            row.SetResourceReference(BorderBrushProperty, "Theme.Line");
            _buffTimes.Children.Add(row);

            void Turn()
            {
                var open = _openTimes.Contains(key);
                (arrow.Text, skills.Visibility) = (open ? "▾" : "▸", open ? Visibility.Visible : Visibility.Collapsed);
                AutomationProperties.SetItemStatus(head, open ? "Open" : "Closed");
            }
        }
    }
}
