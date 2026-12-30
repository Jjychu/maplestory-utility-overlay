using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using MapleOverlay.Features.DamageGraph.Graph;
using static MapleOverlay.Features.DamageGraph.Stats.StatsParts;

namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>What stands on the page: the skills, the buff and the small pieces.</summary>
internal sealed partial class StatsPanel
{
    private void TellUnread(StatsPage page)
    {
        if (StatsText.Unread(page.Stats.ReadShare, ReferenceEquals(page.Stats, page.Scope) ? page.Of : "selection") is { } unread)
        {
            _tiles.Children.Add(Note(unread));
        }
    }

    // The buff that is picked in the box, and each time it was up.
    private Border FocusSection()
    {
        var title = Strong("Buff", 14);
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level2);
        DockPanel.SetDock(title, Dock.Left);
        title.Margin = new Thickness(0, 0, 12, 0);
        _buffBox.MaxWidth = 320;
        _buffBox.HorizontalAlignment = HorizontalAlignment.Right;
        return Section(new StackPanel { Children = { new DockPanel { Margin = new Thickness(0, 0, 0, 6), Children = { title, _buffBox } }, _buffTimes } }, 12);
    }

    private void PickBuff()
    {
        if (_filling || _buffBox.SelectedItem is not StatsPick pick)
        {
            return;
        }
        var buff = pick.Id ?? "";
        _page = _page! with { Buff = buff };
        FillBuffTimes(_page);
        BuffPicked?.Invoke(buff);
    }

    // The box has the buffs of the whole fight, so that it stays the same in a section.
    private void FillFocus(StatsPage page)
    {
        List<StatsPick> picks = [.. page.Whole.Buffs.Select(b => new StatsPick(b.Id, _looks.Name(b.Id, page.Fight), _looks.Picture(b.Id)))];
        _focus.Visibility = picks.Count > 0 && !page.IsNothing ? Visibility.Visible : Visibility.Collapsed;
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
        FillBuffTimes(page);
    }

    private void FillBuffTimes(StatsPage page)
    {
        _buffTimes.Children.Clear();
        var id = ((StatsPick)_buffBox.SelectedItem).Id;
        if (page.Stats.Details.FirstOrDefault(d => d.All.Id == id) is { } detail)
        {
            FillBuffDetail(page, detail);
        }
        else
        {
            _buffTimes.Children.Add(Text(page.Kinds != PartKinds.All ? "It wasn't up in what is selected." : $"It wasn't up in this {page.Of}.", "Theme.Muted"));
        }
        if (page.Choices.Ror is null)
        {
            _buffTimes.Children.Add(Note("Ring of Restraint isn't in the list? Choose which skill it is in the settings."));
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
        used.Children.Add(Text($"×{uses}")); // pointing at it tells of the skips
        return used;
    }

    private void FillSkills(StatsPage page)
    {
        var stats = page.Stats;
        if (page.IsNothing)
        {
            _skills.Children.Clear();
            return;
        }
        var content = Fresh(_skills, "Skills");
        if (stats.Skills.Count == 0)
        {
            content.Children.Add(Text(page.Kinds != PartKinds.All ? "No skill was used in what is selected." : $"No skill was recorded in this {page.Of}.", "Theme.Muted"));
            return;
        }
        FillSkillBars(page, content);
        if (!stats.HasReadyTimes)
        {
            content.Children.Add(Note(NoReadyTimes));
        }
    }

    private const string NoReadyTimes = "Which uses came from skips isn't known: this fight was recorded before the app kept that.";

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
