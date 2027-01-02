using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using MapleOverlay.Features.DamageGraph.Graph;
using static MapleOverlay.Features.DamageGraph.Stats.StatsParts;

namespace MapleOverlay.Features.DamageGraph.Stats;

/// <summary>What stands on the page: the buff and the small pieces.</summary>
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
    private Border FocusSection() => BoxSection("Buff", _buffBox, _buffTimes);

    /// <summary>A headed part of the page with a box that picks what is in it.</summary>
    private Border BoxSection(string head, ComboBox box, StackPanel content)
    {
        var title = Fold(head, content, box);
        DockPanel.SetDock(title, Dock.Left);
        title.Margin = new Thickness(0, 0, 12, 0);
        box.MaxWidth = 320;
        box.HorizontalAlignment = HorizontalAlignment.Right;
        return Section(new StackPanel { Children = { new DockPanel { Margin = new Thickness(0, 0, 0, 6), Children = { title, box } }, content } }, 12);
    }

    // A section's head, which folds what is under it away and brings it back.
    private Button Fold(string name, params FrameworkElement[] content)
    {
        var (arrow, title) = (Text("", "Theme.Muted"), Strong(name, 14));
        arrow.Width = 16;
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level2);
        var head = new Button
        {
            Content = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent, Children = { arrow, title } },
            Padding = new Thickness(0, 1, 0, 1), HorizontalAlignment = HorizontalAlignment.Left, Cursor = System.Windows.Input.Cursors.Hand,
        };
        head.SetResourceReference(StyleProperty, "Plain");
        AutomationProperties.SetName(head, $"{name} Section"); // a button above the lists has the bare name
        head.Click += (_, _) =>
        {
            var folded = !_folded.Remove(name);
            if (folded)
            {
                _folded.Add(name);
            }
            if (_page is { } page)
            {
                _page = page with { Folded = [.. _folded] };
            }
            Show();
            Folded?.Invoke(name, folded);
        };
        _folds[name] = Show;
        Show();
        return head;

        void Show()
        {
            var folded = _folded.Contains(name);
            arrow.Text = folded ? "▸" : "▾";
            head.ToolTip = folded ? "Show this section" : "Fold this section away";
            AutomationProperties.SetItemStatus(head, folded ? "Folded" : "");
            foreach (var element in content)
            {
                element.Visibility = folded ? Visibility.Collapsed : Visibility.Visible;
            }
        }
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
        List<StatsPick> picks = [.. page.Whole.Buffs.Select(b => new StatsPick(b.Id, _looks.Name(b.Id, page.Fight), _looks.Picture(b.Id, page.Fight)))];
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
        used.Children.Add(_looks.Picture(id, _page!.Fight) is { } picture
            ? new Image { Source = picture, Width = 20, Height = 20, Margin = new Thickness(0, 0, 4, 0) }
            : new TextBlock { Text = name, FontSize = 12, Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center });
        used.Children.Add(Text($"×{uses}")); // pointing at it tells of the skips
        return used;
    }

    private static TextBlock Of(Amount? amount, bool share = false) =>
        Cell(StatsText.Short(amount, share ? StatsText.Share : GraphText.Damage), StatsText.WhyInexact(amount));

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
