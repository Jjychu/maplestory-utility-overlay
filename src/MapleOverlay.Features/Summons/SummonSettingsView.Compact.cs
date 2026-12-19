using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.Summons;

/// <summary>
/// The Compact style of the Summon Notifier page: one box with a slim column of summon icons on the left and the selected
/// summon's editor beside it, its alert tabs along the top and its options in two columns. It rearranges the same controls
/// as the Normal page; nothing here changes what a setting does.
/// </summary>
public partial class SummonSettingsView
{
    private const double IconSize = 36;
    private const double BoxHeight = 340;

    private void ApplyCompactPage()
    {
        // The header row gets "+ Add class summon" and, while an icon is missing, "Calibrate the icons".
        foreach (var button in new Button[] { AddButton, CalibrateButton })
        {
            ((Panel)button.Parent).Children.Remove(button);
            button.Margin = new Thickness(8, 0, 0, 0);
            PresetRow.Children.Add(button);
        }

        var list = (Panel)SummonList.Parent;
        ListColumn.Width = GridLength.Auto;
        list.Margin = new Thickness(0);
        var column = new Border
        {
            BorderThickness = new Thickness(0, 0, 1, 0),
            Padding = new Thickness(0, 0, 4, 0),
            Margin = new Thickness(0, 0, 12, 0),
        };
        column.SetResourceReference(Border.BorderBrushProperty, "Theme.Line");
        var grid = ListAndEditor;
        var root = (Panel)grid.Parent;
        var at = root.Children.IndexOf(grid);
        root.Children.RemoveAt(at);
        grid.Children.Remove(list);
        column.Child = list;
        Grid.SetColumn(column, 0);
        grid.Children.Add(column);
        DetailHost.VerticalAlignment = VerticalAlignment.Stretch;
        var box = new Border
        {
            Child = grid,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(10),
            MinHeight = BoxHeight,
        };
        box.SetResourceReference(Border.BackgroundProperty, "Theme.Card");
        box.SetResourceReference(Border.BorderBrushProperty, "Theme.Line");
        root.Children.Insert(at, box);
    }

    private Button CompactRow(Summon summon, Border frame)
    {
        frame.Margin = new Thickness(0);
        frame.Width = frame.Height = IconSize - 6;
        frame.HorizontalAlignment = HorizontalAlignment.Center;
        frame.VerticalAlignment = VerticalAlignment.Center;
        var row = new Button
        {
            Tag = summon,
            Content = frame,
            Width = IconSize,
            Height = IconSize,
            Padding = new Thickness(0),
            Margin = new Thickness(0, 2, 0, 2),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
        };
        row.SetResourceReference(StyleProperty, "Plain");
        row.SetResourceReference(BackgroundProperty, "Theme.Bg");
        row.SetBinding(ToolTipProperty, new Binding(nameof(Summon.Name)) { Source = summon });
        row.SetBinding(System.Windows.Automation.AutomationProperties.NameProperty, new Binding(nameof(Summon.Name)) { Source = summon });
        row.Click += (_, _) => Select(summon);
        return row;
    }

    /// <summary>The editor shares the page box, its tabs go along its top, its buttons form a bar along the bottom and its options run in two columns.</summary>
    private static void ApplyCompactDetail(DependencyObject detail)
    {
        var root = (Border)detail;
        root.Background = Brushes.Transparent;
        root.BorderThickness = new Thickness(0);
        root.Padding = new Thickness(0);

        if (root.Child is StackPanel content
            && LogicalTreeHelper.FindLogicalNode(detail, "UndoSummonButton") is Button undo
            && undo.Parent is WrapPanel bar
            && bar.Children.OfType<Button>().LastOrDefault(b => Equals(b.Content, "Remove")) is { } remove)
        {
            bar.Children.Remove(remove);
            content.Children.Remove(bar);
            remove.Margin = new Thickness(6, 0, 0, 4);
            bar.Margin = new Thickness(0);
            DockPanel.SetDock(remove, Dock.Right);
            var dock = new DockPanel { Margin = new Thickness(0, 6, 0, 0), LastChildFill = true };
            DockPanel.SetDock(dock, Dock.Bottom);
            dock.Children.Add(remove);
            dock.Children.Add(bar);
            root.Child = null;
            var frame = new DockPanel { LastChildFill = true };
            frame.Children.Add(dock);
            frame.Children.Add(content);
            root.Child = frame;
        }
        else if (LogicalTreeHelper.FindLogicalNode(detail, "UndoSummonButton") is Button { Parent: WrapPanel only } && root.Child is StackPanel kept)
        {
            // A class summon can't be removed, so there is nothing to put at the right: the bar goes to the bottom as it is.
            kept.Children.Remove(only);
            var frame = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(only, Dock.Bottom);
            only.Margin = new Thickness(0, 6, 0, 0);
            root.Child = null;
            frame.Children.Add(only);
            frame.Children.Add(kept);
            root.Child = frame;
        }

        // Where the glow's slot is: the picture's place, then Change and Remove beside it on the same line.
        if (LogicalTreeHelper.FindLogicalNode(detail, "PickSlotButton") is Button pick
            && pick.Parent is WrapPanel slotButtons && slotButtons.Parent is StackPanel slotColumn)
        {
            slotColumn.Orientation = Orientation.Horizontal;
            foreach (var text in slotColumn.Children.OfType<TextBlock>())
            {
                text.Margin = new Thickness(0, 0, 12, 0);
                text.VerticalAlignment = VerticalAlignment.Center;
            }
            slotButtons.VerticalAlignment = VerticalAlignment.Center;
            if (slotColumn.Parent is Grid slotGrid && slotGrid.ColumnDefinitions.Count > 0)
            {
                slotGrid.ColumnDefinitions[0].Width = new GridLength(72);
                slotGrid.VerticalAlignment = VerticalAlignment.Center;
            }
        }

        foreach (var name in new[] { "GlowOptions" })
        {
            if (LogicalTreeHelper.FindLogicalNode(detail, name) is StackPanel options)
            {
                var two = TwoColumnPanel.Split(options);
                TwoColumnPanel.LookThenTiming(two);
                TwoColumnPanel.ToCards(two, "Appearance", "Timing and conditions", previewUnderLeft: true);
            }
        }
        if (LogicalTreeHelper.FindLogicalNode(detail, "BannerPanel") is StackPanel banner)
        {
            TwoColumnPanel.FirstTwoSideBySide(banner);
        }

        if (LogicalTreeHelper.FindLogicalNode(detail, "AlertGrid") is not Grid grid
            || LogicalTreeHelper.FindLogicalNode(detail, "AlertTabs") is not Border tabs
            || LogicalTreeHelper.FindLogicalNode(detail, "TabStack") is not StackPanel stack
            || LogicalTreeHelper.FindLogicalNode(detail, "AlertPages") is not Grid pages)
        {
            return;
        }
        grid.ColumnDefinitions.Clear();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition());
        Grid.SetRow(tabs, 0);
        Grid.SetRow(pages, 1);
        Grid.SetColumn(pages, 0);
        tabs.BorderThickness = new Thickness(0, 0, 0, 1);
        tabs.Padding = new Thickness(0, 0, 0, 6);
        stack.Orientation = Orientation.Horizontal;
        TightTabs(stack);
        pages.Margin = new Thickness(0, 10, 0, 0);
    }

    private static void TightTabs(StackPanel stack)
    {
        foreach (var child in stack.Children.OfType<FrameworkElement>())
        {
            child.Margin = new Thickness(0, 0, 8, 0);
            if (child is Grid tab)
            {
                tab.ColumnDefinitions[0].Width = GridLength.Auto;
                foreach (var radio in tab.Children.OfType<RadioButton>())
                {
                    radio.Padding = new Thickness(2, 0, 4, 0);
                    radio.Margin = new Thickness(2, 0, 0, 0);
                }
            }
        }
    }
}
