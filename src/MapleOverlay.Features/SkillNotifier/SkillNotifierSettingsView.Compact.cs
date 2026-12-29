using System.Windows;
using System.Windows.Controls;
using MapleOverlay.Features.Common;

namespace MapleOverlay.Features.SkillNotifier;

/// <summary>
/// The Compact style of the Skill Notifier page: the preset beside the title, the quickslot grid as the list with the
/// boss fight options under it, and the selected skill's editor below, each tab in headed columns of rows
/// (the "SkillDetailCompact" template). It moves the Normal page's controls; nothing here changes what a setting does.
/// </summary>
public partial class SkillNotifierSettingsView
{
    /// <summary>The widest the page grows: wider, and a row's label and control drift too far apart.</summary>
    private const double CompactWidth = 760;

    private bool Compact => _actions.CompactLayout;

    private RadioButton? _mainSet;
    private RadioButton? _altSet;

    private void ApplyCompactPage()
    {
        var page = (FrameworkElement)Content;
        page.MaxWidth = CompactWidth;
        PageHeading.FontSize = 16;

        // The title's line: the preset, then Edit layout, Undo all and the "..." menu.
        var title = (DockPanel)((FrameworkElement)PageHeading.Parent).Parent;
        var presetLabel = (TextBlock)PresetRow.Children[0];
        var presetBox = (FrameworkElement)PresetRow.Children[1];
        presetBox.Width = 130;
        foreach (var moved in new FrameworkElement[] { presetLabel, presetBox, MoreButton, MoreMenu })
        {
            PresetRow.Children.Remove(moved);
        }
        title.Children.Remove(UndoButton);
        title.Children.Remove(EditLayoutButton);
        title.Children.Remove(ManageEffectsButton);
        var tools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        EditLayoutButton.Margin = new Thickness(10, 0, 0, 0);
        UndoButton.Margin = new Thickness(6, 0, 0, 0);
        MoreButton.ToolTip = "Presets, effects and defaults";
        foreach (var tool in new FrameworkElement[] { presetLabel, presetBox, EditLayoutButton, UndoButton, MoreButton, MoreMenu })
        {
            tools.Children.Add(tool);
        }
        DockPanel.SetDock(tools, Dock.Right);
        title.Children.Insert(0, tools);
        title.Margin = new Thickness(0, 0, 0, 6);
        PresetRow.Visibility = Visibility.Collapsed;

        // "Manage effects", "Defaults" and "Realign bar" go into the menu.
        var menu = (StackPanel)((Border)MoreMenu.Child).Child;
        menu.Children.Add(new Separator { Margin = new Thickness(4) });
        PresetRow.Children.Remove(DefaultsButton);
        BarHeader.Children.Remove(RealignButton);
        foreach (var item in new[] { ManageEffectsButton, DefaultsButton, RealignButton })
        {
            item.Margin = new Thickness(0);
            item.Padding = new Thickness(8, 4, 8, 4);
            item.HorizontalContentAlignment = HorizontalAlignment.Left;
            item.SetResourceReference(StyleProperty, "Plain");
            menu.Children.Add(item);
        }
        foreach (var item in menu.Children.OfType<Button>())
        {
            item.Click += (_, _) => MoreMenu.IsOpen = false;
        }

        // The bar card's top line: Skills or Alt skills, the columns, then Burst setup and the two add buttons.
        BarCard.Padding = new Thickness(8);
        PresetRow.Children.Remove(BurstSetupButton);
        BurstSetupButton.Content = "Burst setup";
        BurstSetupButton.Margin = new Thickness(0, 0, 6, 0);
        BurstSetupButton.Padding = new Thickness(10, 2, 10, 3);
        DockPanel.SetDock(BurstSetupButton, Dock.Right);
        AltViewToggle.Visibility = Visibility.Collapsed; // the two segments below set it
        _mainSet = SetSegment("Skills", false);
        _altSet = SetSegment("Alt skills", true);
        var sets = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 0), Children = { _mainSet, _altSet } };
        DockPanel.SetDock(sets, Dock.Left);
        BarHeader.Children.Insert(BarHeader.Children.IndexOf(BarSummary), sets);
        BarHeader.Children.Insert(BarHeader.Children.IndexOf(AddAltButton) + 1, BurstSetupButton);
        GridBox.HorizontalAlignment = HorizontalAlignment.Center;

        // Under the grid: what waits for a boss fight, and "Ignore mini within".
        PresetRow.Children.Remove(BossFightRow);
        BurstRow.Children.Remove(MiniGapRow);
        BossFightRow.Margin = new Thickness(0);
        var boss = new DockPanel { LastChildFill = false };
        DockPanel.SetDock(BossFightRow, Dock.Left);
        DockPanel.SetDock(MiniGapRow, Dock.Right);
        boss.Children.Add(MiniGapRow);
        boss.Children.Add(BossFightRow);
        var line = new Border { Child = boss, BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 6, 0, 0), Margin = new Thickness(0, 6, 0, 0) };
        line.SetResourceReference(Border.BorderBrushProperty, "Theme.Line");
        BarStack.Children.Insert(BarStack.Children.IndexOf(BurstRow) + 1, line);
    }

    private RadioButton SetSegment(string text, bool alternatives)
    {
        var segment = new RadioButton { Content = text, GroupName = "skill-set-" + GetHashCode() };
        segment.SetResourceReference(StyleProperty, "Segment");
        segment.Click += (sender, e) =>
        {
            AltViewToggle.IsChecked = alternatives;
            OnAltViewClick(sender, e);
        };
        return segment;
    }

    private void ShowSkillSet()
    {
        if (_mainSet is not null && _altSet is not null)
        {
            (_showAlt ? _altSet : _mainSet).IsChecked = true;
        }
    }
}
