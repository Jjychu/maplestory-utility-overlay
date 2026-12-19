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
        MiniGapRow.Margin = new Thickness(16, 0, 0, 0);
        MiniGapRow.VerticalAlignment = VerticalAlignment.Center;
        PresetRow.Children.Add(MiniGapRow);

        // "Burst icons": the Burst and Mini burst icon settings (shared by every skill) in a popup.
        var burstButton = new Button
        {
            Content = "Burst icons",
            Margin = new Thickness(6, 0, 0, 0),
            ToolTip = "The buff icons that tell when a Burst or Mini burst is running",
        };
        var burstPopup = new System.Windows.Controls.Primitives.Popup
        {
            PlacementTarget = burstButton,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
            StaysOpen = false,
            AllowsTransparency = true,
        };
        burstButton.Click += (_, _) =>
        {
            var both = new Grid { Width = 520 };
            both.ColumnDefinitions.Add(new ColumnDefinition());
            both.ColumnDefinitions.Add(new ColumnDefinition());
            var burst = new BurstOptionsView("Burst", Settings.Burst, BurstSettings.IconId(_character, false), _icons, _actions) { Margin = new Thickness(0, 0, 8, 0) };
            var mini = new BurstOptionsView("Mini burst", Settings.MiniBurst, BurstSettings.IconId(_character, true), _icons, _actions) { Margin = new Thickness(8, 0, 0, 0) };
            Grid.SetColumn(mini, 1);
            both.Children.Add(burst);
            both.Children.Add(mini);
            var card = new Border { Child = both, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(10) };
            card.SetResourceReference(Border.BackgroundProperty, "Theme.Card");
            card.SetResourceReference(Border.BorderBrushProperty, "Theme.Control");
            card.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Theme.Text");
            burstPopup.Child = card;
            burstPopup.IsOpen = true;
        };
        PresetRow.Children.Insert(PresetRow.Children.IndexOf(AddButton) + 1, burstButton);
        PresetRow.Children.Add(burstPopup);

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
        foreach (var child in stack.Children.OfType<FrameworkElement>())
        {
            child.Margin = new Thickness(0, 0, 10, 0);
        }
        // An alert's option rows go in two columns, so even the Screen glow tab fits.
        foreach (var name in new[] { "GlowOptions", "GlowEarlyLook", "BorderOptions", "BorderEarlyLook" })
        {
            if (LogicalTreeHelper.FindLogicalNode(detail, name) is StackPanel options)
            {
                // The Burst and Mini burst icon settings are shared by every skill: they live in the header's "Burst icons" popup.
                foreach (var host in options.Children.OfType<FrameworkElement>().Where(c => c.Name.EndsWith("BurstHosts", StringComparison.Ordinal)).ToList())
                {
                    options.Children.Remove(host);
                }
                var two = TwoColumnPanel.Split(options);
                foreach (var row in two.Children.OfType<FrameworkElement>().Where(r => r.Name is "GlowResetRow" or "BorderResetRow"))
                {
                    TwoColumnPanel.SetWithPrevious(row, true); // "Can reset mid-cooldown" stays under "When"
                }
            }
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
}
