using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using MapleOverlay.Features.DamageGraph.Graph;
using static MapleOverlay.Features.DamageGraph.Stats.StatsParts;

namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>In a window of its own: all parts of the fight in a row, each to switch on and off. Everything under it is of those that are on, together.</summary>
internal sealed partial class StatsPanel
{
    private readonly List<(Span Time, Button Button)> _chips = [];

    /// <summary>Switches a part on or off among those the numbers are of; with none left they are of the whole fight.</summary>
    internal void Toggle(params Span[] parts)
    {
        // A section that is no part goes: its times would overlap theirs.
        var on = On(_page!);
        var now = Array.TrueForAll(parts, on.Contains) ? on.Except(parts) : on.Union(parts);
        SectionsWanted?.Invoke([.. now.OrderBy(s => s.From)]);
    }

    private static List<Span> On(StatsPage page) => [.. page.Stats.Sections.Where(s => page.Whole.Parts.Any(p => p.Time == s))];

    private void FillStrip(StatsPage page)
    {
        var focused = _chips.Find(c => c.Button.IsKeyboardFocused).Button is { } old ? AutomationProperties.GetName(old) : null;
        _strip.Children.Clear();
        _chips.Clear();
        if (!_alone || page.Whole.Parts.Count == 0)
        {
            return;
        }
        var on = On(page);
        var quick = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        quick.Children.Add(Switch("Overall", "Overall, the whole fight", "The stats of the whole fight", !page.IsSection, () => SectionsWanted?.Invoke([])));
        var bursts = page.Whole.Bursts.Where(b => b.Kind == BurstKind.Burst).ToLookup(b => b.WithOrigin == true, b => b.Time);
        var isSplit = bursts.Count == 2; // some with Origin, some without
        foreach (var (text, all, least) in new[]
        {
            ("All bursts", Of(BurstKind.Burst), 2), (StatsText.Name(BurstSet.Origin), [.. bursts[true]], isSplit ? 1 : int.MaxValue), (StatsText.Name(BurstSet.Normal), [.. bursts[false]], isSplit ? 1 : int.MaxValue),
            ("All minis", Of(BurstKind.MiniBurst), 2), ("Outside bursts", Of(null), 2),
        })
        {
            if (all.Length >= least)
            {
                quick.Children.Add(Switch(text, text, "Switch all of these on or off", Array.TrueForAll(all, on.Contains), () => Toggle(all)));
            }
        }
        var chips = new WrapPanel { Margin = new Thickness(0, 0, -6, 0) };
        foreach (var part in page.Whole.Parts)
        {
            var chip = Chip(page, part, on.Contains(part.Time));
            _chips.Add((part.Time, chip));
            chips.Children.Add(chip);
        }
        _strip.Children.Add(new StackPanel { Margin = new Thickness(Side, 0, Side, 8), Children = { quick, chips } });
        _chips.Find(c => AutomationProperties.GetName(c.Button) == focused).Button?.Focus();

        Span[] Of(BurstKind? kind) => [.. page.Whole.Parts.Where(p => p.Kind == kind).Select(p => p.Time)];

        static Button Switch(string text, string name, string tip, bool on, Action does)
        {
            var button = new Button { Content = text, FontSize = 12, Margin = new Thickness(0, 0, 6, 0), ToolTip = tip };
            AutomationProperties.SetName(button, name);
            button.Click += (_, _) => does();
            Press(button, on);
            return button;
        }
    }

    private Button Chip(StatsPage page, FightPart part, bool on)
    {
        var name = StatsText.Name(part, page.Whole.Bursts);
        var time = Text(GraphText.Time(part.Time.From), "Theme.Muted", 11);
        time.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(time, Dock.Right);
        var swatch = Swatch(part.Kind is { } kind ? page.Colors.Brush(GraphKeys.Of(kind)) : null);
        DockPanel.SetDock(swatch, Dock.Left);
        var share = Of(part.Share, share: true);
        share.Margin = new Thickness(8, 0, 0, 0);
        share.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        DockPanel.SetDock(share, Dock.Right);
        var damage = Strong(StatsText.Short(part.Damage, GraphText.Damage), 13);
        var chip = new Button
        {
            MinWidth = 118, Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(0, 0, 6, 6), HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = new StackPanel { Children = { new DockPanel { Children = { time, swatch, Text(name) } }, new DockPanel { Margin = new Thickness(0, 2, 0, 0), Children = { share, damage } } } },
        };
        var burst = page.Whole.Bursts.FirstOrDefault(b => b.Kind == part.Kind && b.Time == part.Time);
        var against = burst is null || burst.Kind == BurstKind.Unknown || burst.BelowBest is null ? ""
            : StatsText.AgainstBest(burst.BelowBest, page.Whole.Bursts.Count(b => b.Kind == burst.Kind) == 1);
        chip.ToolTip = StatsText.Between(part.Time) + (against.Length > 0 ? $", {char.ToLowerInvariant(against[0])}{against[1..]}" : "") + ". Click to add it or take it out.";
        AutomationProperties.SetName(chip, $"{name}, {StatsText.Between(part.Time)}");
        chip.Click += (_, _) => Toggle(part.Time);
        Press(chip, on);
        return chip;
    }

    // What the numbers above are of, and what there is to tell of a part that is on alone.
    private void FillDetail(StatsPage page)
    {
        _detail.Children.Clear();
        if (!_alone)
        {
            return;
        }
        var what = Strong(!page.IsSection ? "Overall" : Called(page.Stats.Sections), 14);
        (what.TextWrapping, what.Margin) = (TextWrapping.Wrap, new Thickness(0, 0, 0, 6));
        AutomationProperties.SetHeadingLevel(what, AutomationHeadingLevel.Level2);
        _tiles.Children.Insert(0, what);
        if (page.Stats.Section is not { } only || page.Whole.Parts.FirstOrDefault(p => p.Time == only) is not { } part)
        {
            return;
        }
        var detail = new StackPanel { Margin = new Thickness(Side, 0, Side, 10) };
        if (page.Whole.Bursts.FirstOrDefault(b => b.Kind == part.Kind && b.Time == part.Time) is { } burst)
        {
            detail.Children.Add(BurstFacts(burst));
        }
        var watch = WatchButton(page, part, StatsText.Name(part, page.Whole.Bursts));
        watch.HorizontalAlignment = HorizontalAlignment.Left;
        detail.Children.Add(watch);
        _detail.Children.Add(detail);
    }
}
