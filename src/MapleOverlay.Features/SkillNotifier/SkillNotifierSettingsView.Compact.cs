using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using MapleOverlay.Core;

namespace MapleOverlay.Features.SkillNotifier;

/// <summary>
/// The Compact style of the Skill Notifier page: the mini quickslot grid above a scrolling list of small skill rows on the
/// left, the selected skill's editor on the right with its tabs along the top, so the page stays one screen tall however
/// many skills there are. It rearranges the same controls as the Normal page; nothing here changes what a setting does.
/// </summary>
public partial class SkillNotifierSettingsView
{
    private const double ListWidth = 262;
    private const double ListMaxHeight = 270;

    private bool Compact => _actions.CompactLayout;

    private StackPanel? _rows;
    private ScrollViewer? _rowScroll;

    private void ApplyCompactPage()
    {
        UndoButton.Content = "Undo all";
        PageHeading.FontSize = 16;

        // "+ Add skill" sits in the header beside Defaults.
        BarHeader.Children.Remove(AddButton);
        AddButton.Margin = new Thickness(12, 0, 0, 0);
        PresetRow.Children.Insert(PresetRow.Children.IndexOf(DefaultsButton) + 1, AddButton);

        // The bar tools (alt view, + Alt skill, Realign) live in the "..." menu beside the preset, so the list card holds only the
        // grid and the list. The bar's summary becomes the grid's tooltip.
        BarHeader.Children.Clear();
        var menu = (StackPanel)((Border)MoreMenu.Child).Child;
        menu.Children.Add(new Separator { Margin = new Thickness(4, 4, 4, 4) });
        GridBox.Visibility = Visibility.Collapsed; // the grid is not shown here: a skill's slot is picked with "Change slot"
        foreach (var tool in new[] { AddAltButton, RealignButton })
        {
            tool.Margin = new Thickness(0);
            tool.Padding = new Thickness(8, 4, 8, 4);
            tool.HorizontalContentAlignment = HorizontalAlignment.Left;
            tool.SetResourceReference(StyleProperty, "Plain");
            menu.Children.Add(tool);
        }
        BarStack.Children.Remove(BarHeader);
        BarSummary.Visibility = Visibility.Collapsed;

        // Burst and Mini burst are rows of the list; the "ignore mini within" box stays under it.
        var rowAt = BarStack.Children.IndexOf(BurstRow);
        BurstRow.Children.Clear();
        MiniGapRow.Margin = new Thickness(0, 8, 0, 0);
        MiniGapRow.HorizontalAlignment = HorizontalAlignment.Left;
        BarStack.Children.RemoveAt(rowAt);
        BarStack.Children.Insert(rowAt, MiniGapRow);

        _rows = new StackPanel();
        _rowScroll = new ScrollViewer
        {
            Name = "SkillRows",
            Content = _rows,
            MaxHeight = ListMaxHeight,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Margin = new Thickness(0, 8, 0, 0),
        };
        RegisterName("SkillRows", _rowScroll);
        BarStack.Children.Insert(BarStack.Children.IndexOf(GridBox) + 1, _rowScroll);

        // The list card on the left, the editor on the right.
        SkillsSection.Children.Remove(BarCard);
        SkillsSection.Children.Remove(DetailHost);
        BarCard.Margin = new Thickness(0, 0, 10, 0);
        BarCard.VerticalAlignment = VerticalAlignment.Top;
        DetailHost.VerticalAlignment = VerticalAlignment.Top;
        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ListWidth + 24) });
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(DetailHost, 1);
        columns.Children.Add(BarCard);
        columns.Children.Add(DetailHost);
        SkillsSection.Children.Add(columns);
    }

    /// <summary>The editor's tabs go along its top instead of down its left side.</summary>
    private static void ApplyCompactDetail(DependencyObject detail)
    {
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
        foreach (var child in stack.Children.OfType<FrameworkElement>())
        {
            child.Margin = new Thickness(0, 0, 10, 0);
        }
        pages.Margin = new Thickness(0, 10, 0, 0);
    }

    private void DrawList()
    {
        if (_rows is null)
        {
            return;
        }
        OffBarSection.Visibility = Visibility.Collapsed; // every watched skill is in the list
        _rows.Children.Clear();
        Button? selectedRow = null;
        foreach (var skill in Settings.ReadyChecks.Concat(Settings.Skills))
        {
            var row = Row(skill);
            _rows.Children.Add(row);
            if (skill == _selected)
            {
                selectedRow = row;
            }
        }
        if (selectedRow is not null)
        {
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => selectedRow.BringIntoView());
        }
    }

    private Button Row(WatchedSkill skill)
    {
        var picked = skill.Slot is not null || !skill.IsReadyCheck;
        var selected = skill == _selected;
        UIElement picture;
        if (skill.IsReadyCheck)
        {
            picture = Badge(skill, 20);
        }
        else if (new SkillIconConverter().Convert(skill.Icon, typeof(ImageSource), null, CultureInfo.InvariantCulture) is ImageSource source)
        {
            picture = new Image { Source = source, Width = 20, Height = 20 };
        }
        else
        {
            picture = new TextBlock
            {
                Text = skill.Name.Length > 2 ? skill.Name[..2] : skill.Name,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
        }
        var name = new TextBlock
        {
            Text = picked ? skill.Name : $"{skill.Name} · pick slot",
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(skill.IsAlternative ? 20 : 8, 0, 6, 0),
            Opacity = skill.Enabled || !picked ? 1 : 0.55,
        };
        var dot = new Ellipse { Width = 8, Height = 8, VerticalAlignment = VerticalAlignment.Center };
        dot.SetResourceReference(Shape.FillProperty, !picked || !skill.Enabled ? "Theme.Control" : skill.IsCalibrated ? "Theme.Ok" : "Theme.Warn");
        var content = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(dot, Dock.Right);
        content.Children.Add(dot);
        if (skill.Slot is { } slot)
        {
            // Where the skill sits on the bar: row, then column.
            var where = new TextBlock
            {
                Text = $"{slot.Row + 1}·{slot.Column + 1}",
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = $"Row {slot.Row + 1}, column {slot.Column + 1}",
            };
            where.SetResourceReference(TextBlock.ForegroundProperty, "Theme.ButtonMuted");
            DockPanel.SetDock(where, Dock.Right);
            content.Children.Add(where);
        }
        DockPanel.SetDock(picture, Dock.Left);
        content.Children.Add(picture);
        content.Children.Add(name);
        var row = new Button
        {
            Tag = skill,
            Content = content,
            Padding = new Thickness(6, 3, 8, 3),
            Margin = new Thickness(0, 1, 0, 1),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            BorderThickness = new Thickness(2, 0, 0, 0),
            ToolTip = picked ? skill.Status : "Pick the one button that runs its sequence. It alerts when its cooldown ends.",
        };
        row.SetResourceReference(StyleProperty, "Plain");
        row.SetResourceReference(BackgroundProperty, selected ? "Theme.Hover" : "Theme.Card");
        row.SetResourceReference(BorderBrushProperty, selected ? "Theme.Accent" : "Theme.Card");
        row.Click += picked ? (_, _) => Select(skill) : OnPickSlotClick;
        return row;
    }
}
