using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using MapleOverlay.Core;

namespace MapleOverlay.Features.SkillNotifier;

/// <summary>
/// The Compact style of the Skill Notifier page: one box with a slim column of skill icons on its left (Burst and Mini burst
/// first, an alternative look right after its main skill) and the selected skill's editor beside it, its alert tabs along the
/// top. The preset, boss fight checkboxes and "Ignore mini within" sit in one header row; the bar tools are in the "..." menu.
/// It rearranges the same controls as the Normal page; nothing here changes what a setting does.
/// </summary>
public partial class SkillNotifierSettingsView
{
    private const double IconSize = 32;
    private const double PagesMaxHeight = 190;

    private bool Compact => _actions.CompactLayout;

    private WrapPanel? _iconPanel;

    private void ApplyCompactPage()
    {
        UndoButton.Content = "Undo all";
        PageHeading.FontSize = 16;

        // Header row: "+ Add skill" beside Defaults, and "Ignore mini within" after the boss fight checkboxes.
        BarHeader.Children.Remove(AddButton);
        AddButton.Margin = new Thickness(12, 0, 0, 0);
        PresetRow.Children.Insert(PresetRow.Children.IndexOf(DefaultsButton) + 1, AddButton);
        BurstRow.Children.Remove(MiniGapRow);
        MiniGapRow.Margin = new Thickness(16, 0, 0, 0);
        MiniGapRow.VerticalAlignment = VerticalAlignment.Center;
        PresetRow.Children.Add(MiniGapRow);

        // The bar tools live in the "..." menu beside the preset.
        var menu = (StackPanel)((Border)MoreMenu.Child).Child;
        menu.Children.Add(new Separator { Margin = new Thickness(4, 4, 4, 4) });
        foreach (var tool in new[] { AddAltButton, RealignButton })
        {
            BarHeader.Children.Remove(tool);
            tool.Margin = new Thickness(0);
            tool.Padding = new Thickness(8, 4, 8, 4);
            tool.HorizontalContentAlignment = HorizontalAlignment.Left;
            tool.SetResourceReference(StyleProperty, "Plain");
            menu.Children.Add(tool);
        }

        // The bar card (grid, burst chips, off-bar list) is not shown: every watched skill is an icon in the column.
        BarCard.Visibility = Visibility.Collapsed;

        _iconPanel = new WrapPanel { Width = (IconSize + 4) * 3 };
        var scroll = new ScrollViewer
        {
            Name = "SkillRows",
            Content = _iconPanel,
            MaxHeight = 330,
            VerticalAlignment = VerticalAlignment.Top,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        RegisterName("SkillRows", scroll);
        var column = new Border
        {
            Child = scroll,
            BorderThickness = new Thickness(0, 0, 1, 0),
            Padding = new Thickness(0, 0, 4, 0),
            Margin = new Thickness(0, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Stretch,
        };
        column.SetResourceReference(Border.BorderBrushProperty, "Theme.Line");

        // One box: the icon column and the editor.
        SkillsSection.Children.Remove(DetailHost);
        DetailHost.VerticalAlignment = VerticalAlignment.Top;
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(DetailHost, 1);
        grid.Children.Add(column);
        grid.Children.Add(DetailHost);
        var box = new Border
        {
            Child = grid,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(10),
        };
        box.SetResourceReference(Border.BackgroundProperty, "Theme.Card");
        box.SetResourceReference(Border.BorderBrushProperty, "Theme.Line");
        SkillsSection.Children.Add(box);
    }

    /// <summary>The editor's tabs go along its top instead of down its left side, and it shares the page box instead of having its own.</summary>
    private static void ApplyCompactDetail(DependencyObject detail)
    {
        if (detail is Border root)
        {
            root.Background = Brushes.Transparent;
            root.BorderThickness = new Thickness(0);
            root.Padding = new Thickness(0);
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
        foreach (var child in stack.Children.OfType<FrameworkElement>())
        {
            child.Margin = new Thickness(0, 0, 10, 0);
        }
        // The tabs and the buttons below stay in view; a long tab (Screen glow) scrolls inside its own area.
        grid.Children.Remove(pages);
        pages.Margin = new Thickness(0);
        var scroller = new ScrollViewer
        {
            Content = pages,
            MaxHeight = PagesMaxHeight,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Margin = new Thickness(0, 10, 0, 0),
            Padding = new Thickness(0, 0, 8, 0),
        };
        Grid.SetRow(scroller, 1);
        grid.Children.Add(scroller);
    }

    private IEnumerable<WatchedSkill> IconOrder()
    {
        foreach (var check in Settings.ReadyChecks)
        {
            yield return check;
        }
        var shown = new HashSet<WatchedSkill>();
        foreach (var main in Settings.Skills.Where(s => !s.IsAlternative))
        {
            shown.Add(main);
            yield return main;
            if (Settings.AlternativeLookOf(main) is { } look && shown.Add(look))
            {
                yield return look;
            }
        }
        foreach (var rest in Settings.Skills.Where(s => !shown.Contains(s)))
        {
            yield return rest;
        }
    }

    private void DrawList()
    {
        if (_iconPanel is null)
        {
            return;
        }
        OffBarSection.Visibility = Visibility.Collapsed; // every watched skill is in the column
        _iconPanel.Children.Clear();
        Button? selectedIcon = null;
        foreach (var skill in IconOrder())
        {
            var icon = Icon(skill);
            _iconPanel.Children.Add(icon);
            if (skill == _selected)
            {
                selectedIcon = icon;
            }
        }
        if (selectedIcon is not null)
        {
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => selectedIcon.BringIntoView());
        }
    }

    private Button Icon(WatchedSkill skill)
    {
        var picked = skill.Slot is not null || !skill.IsReadyCheck;
        var selected = skill == _selected;
        UIElement picture;
        if (skill.IsReadyCheck)
        {
            picture = Badge(skill, IconSize - 8);
        }
        else if (new SkillIconConverter().Convert(skill.Icon, typeof(ImageSource), null, CultureInfo.InvariantCulture) is ImageSource source)
        {
            picture = new Image { Source = source, Margin = new Thickness(3) };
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
        var content = new Grid { Children = { picture } };
        if (skill.IsAlternative)
        {
            // An alternative look: a small "alt" mark in the corner.
            var mark = new Border
            {
                Width = 11,
                Height = 11,
                CornerRadius = new CornerRadius(2),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Child = new TextBlock { Text = "A", FontSize = 8, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            };
            mark.SetResourceReference(Border.BackgroundProperty, "Theme.Accent");
            mark.SetResourceReference(Border.BorderBrushProperty, "Theme.Card");
            ((TextBlock)mark.Child).Foreground = Brushes.White;
            content.Children.Add(mark);
        }
        var where = skill.Slot is { } slot ? $"row {slot.Row + 1}, column {slot.Column + 1}" : "no slot yet";
        var button = new Button
        {
            Tag = skill,
            Content = content,
            Width = IconSize,
            Height = IconSize,
            Padding = new Thickness(0),
            Margin = new Thickness(2),
            BorderThickness = new Thickness(selected ? 2 : 1),
            Opacity = skill.Enabled || !picked ? 1 : 0.4,
            ToolTip = picked
                ? $"{skill.Name}{(skill.IsAlternative ? " (alternative look)" : "")}: {where}"
                : $"{skill.Name}: pick the one button that runs its sequence. It alerts when its cooldown ends.",
        };
        System.Windows.Automation.AutomationProperties.SetName(button, (string)button.ToolTip);
        button.SetResourceReference(StyleProperty, "Plain");
        button.SetResourceReference(BackgroundProperty, "Theme.Bg");
        button.SetResourceReference(BorderBrushProperty, selected ? "Theme.Accent" : "Theme.Line");
        button.Click += picked ? (_, _) => Select(skill) : OnPickSlotClick;
        return button;
    }
}
