using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using MapleOverlay.Core;
using MapleOverlay.Features.Common;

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
    private const double BoxHeight = 340;

    private bool Compact => _actions.CompactLayout;

    private WrapPanel? _iconPanel;

    private void ApplyCompactPage()
    {
        UndoButton.Content = "Undo all";
        PageHeading.FontSize = 16;

        // Header row: "+ Add skill" and "+ Alt skill" beside Defaults, and "Ignore mini within" after the boss fight checkboxes.
        BarHeader.Children.Remove(AddButton);
        AddButton.Margin = new Thickness(12, 0, 0, 0);
        PresetRow.Children.Insert(PresetRow.Children.IndexOf(DefaultsButton) + 1, AddButton);
        BurstRow.Children.Remove(MiniGapRow);
        MiniGapRow.VerticalAlignment = VerticalAlignment.Center;

        // "+ Alt skill" is in the header; "Realign bar" is in the "..." menu beside the preset.
        var menu = (StackPanel)((Border)MoreMenu.Child).Child;
        menu.Children.Add(new Separator { Margin = new Thickness(4, 4, 4, 4) });
        BarHeader.Children.Remove(AddAltButton);
        AddAltButton.Margin = new Thickness(6, 0, 0, 0);
        PresetRow.Children.Insert(PresetRow.Children.IndexOf(AddButton) + 1, AddAltButton);
        BarHeader.Children.Remove(RealignButton);
        RealignButton.Margin = new Thickness(0);
        RealignButton.Padding = new Thickness(8, 4, 8, 4);
        RealignButton.HorizontalContentAlignment = HorizontalAlignment.Left;
        RealignButton.SetResourceReference(StyleProperty, "Plain");
        menu.Children.Add(RealignButton);

        // The bar card (grid, burst chips, off-bar list) is not shown: every watched skill is an icon in the column.
        BarCard.Visibility = Visibility.Collapsed;

        // The boss fight options and "Ignore mini within" sit together in one rounded strip under the preset row.
        PresetRow.Children.Remove(MiniGapRow);
        PresetRow.Children.Remove(BossFightRow);
        BossFightRow.Margin = new Thickness(0);
        MiniGapRow.Margin = new Thickness(12, 0, 0, 0);
        var divider = new Border { Width = 1, Margin = new Thickness(12, 2, 0, 2) };
        divider.SetResourceReference(Border.BackgroundProperty, "Theme.Line");
        var strip = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 4, 10, 4),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 0, 0, 10),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { BossFightRow, divider, MiniGapRow } },
        };
        strip.SetResourceReference(Border.BorderBrushProperty, "Theme.Line");
        var stripParent = (Panel)PresetRow.Parent;
        stripParent.Children.Insert(stripParent.Children.IndexOf(PresetRow) + 1, strip);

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
        var slotsHeading = new TextBlock { Text = "Skill slots", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) };
        var slots = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(slotsHeading, Dock.Top);
        slots.Children.Add(slotsHeading);
        column.Child = null;
        slots.Children.Add(scroll);
        column.Child = slots;

        // One box: the icon column and the editor.
        SkillsSection.Children.Remove(DetailHost);
        DetailHost.VerticalAlignment = VerticalAlignment.Stretch;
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
            MinHeight = BoxHeight,
        };
        box.SetResourceReference(Border.BackgroundProperty, "Theme.Card");
        box.SetResourceReference(Border.BorderBrushProperty, "Theme.Line");
        SkillsSection.Children.Add(box);
    }

    /// <summary>The editor's tabs go along its top instead of down its left side, and it shares the page box instead of having its own.</summary>
    private static void ApplyCompactDetail(DependencyObject detail)
    {
        var root = (Border)detail;
        {
            root.Background = Brushes.Transparent;
            root.BorderThickness = new Thickness(0);
            root.Padding = new Thickness(0);
        }
        // A larger picture and name at the top of the editor.
        if (LogicalTreeHelper.FindLogicalNode(detail, "NameText") is TextBlock nameText)
        {
            nameText.FontSize = 17;
            if (Ancestors(nameText).OfType<DockPanel>().FirstOrDefault() is { } head
                && head.Children.OfType<Border>().FirstOrDefault(b => b is { Width: 30, Height: 30 }) is { } picture)
            {
                picture.Width = picture.Height = 48;
                picture.Margin = new Thickness(0, 0, 12, 0);
            }
        }
        // The glow preview sits under the on/off switch at the top right, shown while the Glow tab is open.
        if (LogicalTreeHelper.FindLogicalNode(detail, "NameText") is TextBlock headName
            && Ancestors(headName).OfType<DockPanel>().FirstOrDefault() is { } header
            && Descendants(detail).OfType<Border>().FirstOrDefault(b => b is { Width: 64, Height: 64, ClipToBounds: true }) is { } preview
            && preview.Parent is Panel previewParent)
        {
            var rights = header.Children.Cast<UIElement>().Where(c => DockPanel.GetDock(c) == Dock.Right).ToList();
            var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            foreach (var right in rights)
            {
                header.Children.Remove(right);
            }
            for (var i = rights.Count - 1; i >= 0; i--)
            {
                line.Children.Add(rights[i]);
            }
            previewParent.Children.Remove(preview);
            preview.Margin = new Thickness(0, 6, 0, 0);
            preview.HorizontalAlignment = HorizontalAlignment.Right;
            preview.SetBinding(UIElement.VisibilityProperty, new System.Windows.Data.Binding("IsChecked")
            {
                ElementName = "GlowTab",
                Converter = new BooleanToVisibilityConverter(),
            });
            var column = new StackPanel { Children = { line, preview } };
            DockPanel.SetDock(column, Dock.Right);
            header.Children.Insert(0, column);
        }
        // The Undo, Reset and Remove buttons form a bar along the bottom of the box, Remove at the right.
        if (detail is Border { Child: StackPanel content }
            && LogicalTreeHelper.FindLogicalNode(detail, "RemoveButton") is Button remove
            && remove.Parent is WrapPanel bar)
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
        // An alert's option rows go in two columns, so even the Screen glow tab fits.
        foreach (var name in new[] { "GlowOptions", "GlowEarlyLook", "BorderOptions", "BorderEarlyLook" })
        {
            if (LogicalTreeHelper.FindLogicalNode(detail, name) is not StackPanel options)
            {
                continue;
            }
            // The Burst and Mini burst settings stack (hidden ones take no room) instead of sharing a line.
            if (options.Children.OfType<Grid>().FirstOrDefault(c => c.Name.EndsWith("BurstHosts", StringComparison.Ordinal)) is { } hosts)
            {
                StackBurstHosts(hosts);
            }
            var two = TwoColumnPanel.Split(options);
            foreach (var row in two.Children.OfType<FrameworkElement>())
            {
                if (row.Name is "GlowResetRow" or "BorderResetRow")
                {
                    TwoColumnPanel.SetWithPrevious(row, true); // "Can reset mid-cooldown" stays under "When"
                }
            }
            TwoColumnPanel.LookThenTiming(two);
            TwoColumnPanel.ToCards(two, "Appearance", "Timing and conditions", "Only during");
        }
        if (LogicalTreeHelper.FindLogicalNode(detail, "BannerPanel") is StackPanel banner)
        {
            TwoColumnPanel.FirstTwoSideBySide(banner);
        }

        // The tabs and the buttons below stay in view; a long tab (Screen glow) scrolls inside its own area.
        grid.Children.Remove(pages);
        pages.Margin = new Thickness(0);
        var scroller = new ScrollViewer
        {
            Content = pages,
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
            if (Settings.AlternativeLookOf(main) is { } look)
            {
                shown.Add(look); // drawn small in its main skill's icon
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
        var look = skill.IsReadyCheck ? null : Settings.AlternativeLookOf(skill);
        selected |= look is not null && look == _selected;
        if (look is not null)
        {
            // Its alternative look: a smaller icon in the bottom right corner, its own button.
            var corner = new Button
            {
                Tag = look,
                Width = 14,
                Height = 14,
                Padding = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Opacity = look.Enabled ? 1 : 0.5,
                BorderThickness = new Thickness(look == _selected ? 2 : 1),
                ToolTip = $"{look.Name} (alternative look)",
                Content = new SkillIconConverter().Convert(look.Icon, typeof(ImageSource), null, CultureInfo.InvariantCulture) is ImageSource lookPicture
                    ? new Image { Source = lookPicture }
                    : new TextBlock { Text = "A", FontSize = 8, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            };
            System.Windows.Automation.AutomationProperties.SetName(corner, (string)corner.ToolTip);
            corner.SetResourceReference(StyleProperty, "Plain");
            corner.SetResourceReference(BackgroundProperty, "Theme.Bg");
            corner.SetResourceReference(BorderBrushProperty, look == _selected ? "Theme.Accent" : "Theme.Control");
            corner.Click += (_, e) =>
            {
                e.Handled = true; // the click must not also reach the main skill's icon
                Select(look);
            };
            content.Children.Add(corner);
        }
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
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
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

    /// <summary>The two burst lines one under the other, always shown; each line's tick box replaces the "Only during" chips.</summary>
    private static void StackBurstHosts(Grid hosts)
    {
        hosts.Style = null;
        hosts.Visibility = Visibility.Visible;
        hosts.ColumnDefinitions.Clear();
        hosts.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        hosts.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var boxes = hosts.Children.OfType<ContentControl>().ToList();
        for (var i = 0; i < boxes.Count && i < 2; i++)
        {
            Grid.SetRow(boxes[i], i);
            Grid.SetColumn(boxes[i], 0);
            boxes[i].Margin = new Thickness(0);
            boxes[i].Style = null;
            boxes[i].Visibility = Visibility.Visible;
        }
        if (hosts.Parent is Panel panel
            && panel.Children.OfType<FrameworkElement>().FirstOrDefault(c => c.Name.EndsWith("DuringRow", StringComparison.Ordinal)) is { } chips)
        {
            chips.Visibility = Visibility.Collapsed;
            TwoColumnPanel.SetFullWidth(hosts, true); // its own card under the two: "Only during"
        }
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            yield return child;
            foreach (var deeper in Descendants(child))
            {
                yield return deeper;
            }
        }
    }

    /// <summary>The tabs sit side by side, each name right beside its on/off box.</summary>
    internal static void TightTabs(StackPanel stack)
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

    private static IEnumerable<DependencyObject> Ancestors(DependencyObject node)
    {
        for (var parent = LogicalTreeHelper.GetParent(node); parent is not null; parent = LogicalTreeHelper.GetParent(parent))
        {
            yield return parent;
        }
    }
}
