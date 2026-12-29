using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.Summons;

/// <summary>
/// The Compact style of the Summon Notifier page, laid out as the Skill Notifier's: the preset beside the title, the
/// summons' icons in a card across the top, and the selected summon's editor below in headed columns of rows
/// (the "SummonDetailCompact" template). It moves the Normal page's controls; nothing here changes what a setting does.
/// </summary>
public partial class SummonSettingsView
{
    private const double IconSize = 36;

    /// <summary>The widest the page grows: wider, and a row's label and control drift too far apart.</summary>
    private const double CompactWidth = 760;

    private void ApplyCompactPage()
    {
        var page = (Panel)Content;
        page.MaxWidth = CompactWidth;

        // The title's line: the preset, then Edit layout, Undo all and the preset menu.
        var header = (DockPanel)UndoButton.Parent;
        var heading = header.Children.OfType<StackPanel>().Single();
        ((TextBlock)heading.Children[0]).FontSize = 16;
        var presetLabel = (FrameworkElement)PresetRow.Children[0];
        var presetBox = (FrameworkElement)PresetRow.Children[1];
        presetBox.Width = 130;
        foreach (var moved in new FrameworkElement[] { presetLabel, presetBox, MoreButton, MoreMenu, CalibrateButton })
        {
            PresetRow.Children.Remove(moved);
        }
        header.Children.Remove(UndoButton);
        header.Children.Remove(EditLayoutButton);
        var tools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        EditLayoutButton.Margin = new Thickness(10, 0, 0, 0);
        UndoButton.Margin = new Thickness(6, 0, 0, 0);
        foreach (var tool in new FrameworkElement[] { presetLabel, presetBox, EditLayoutButton, UndoButton, MoreButton, MoreMenu })
        {
            tools.Children.Add(tool);
        }
        DockPanel.SetDock(tools, Dock.Right);
        header.Children.Insert(0, tools);
        header.Margin = new Thickness(0, 0, 0, 6);
        page.Children.Remove(PresetRow);
        page.Children.Remove(BuffHint); // the add button's tip says the same

        // The summons across the top, with the add button (and "Calibrate the icons" while one is missing) at the right.
        var list = (Panel)AddButton.Parent;
        list.Children.Remove(AddButton);
        list.Children.Remove(SummonList);
        SummonList.Orientation = Orientation.Horizontal;
        ListAndEditor.Children.Remove(list);
        ListAndEditor.ColumnDefinitions.RemoveAt(0);
        Grid.SetColumn(DetailHost, 0);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        AddButton.Margin = new Thickness(8, 0, 0, 0);
        CalibrateButton.Margin = new Thickness(8, 0, 0, 0);
        buttons.Children.Add(CalibrateButton);
        buttons.Children.Add(AddButton);
        DockPanel.SetDock(buttons, Dock.Right);
        var bar = new Border
        {
            Child = new DockPanel { Children = { buttons, SummonList } },
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 6, 8, 6),
            Margin = new Thickness(0, 0, 0, 8),
        };
        bar.SetResourceReference(Border.BackgroundProperty, "Theme.CardFill");
        bar.SetResourceReference(Border.BorderBrushProperty, "Theme.CardLine");
        page.Children.Insert(page.Children.IndexOf(ListAndEditor), bar);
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
            Margin = new Thickness(0, 0, 4, 0),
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
}
