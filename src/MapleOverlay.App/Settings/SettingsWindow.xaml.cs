using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Tray;
using MapleOverlay.App.Theme;
using MapleOverlay.Core;

namespace MapleOverlay.App.Settings;

/// <summary>
/// The app's window. Hosts the pages it is given, then the App-level pages from <see cref="AppSettingsPages"/>;
/// it doesn't know about modules or the store.
/// </summary>
public partial class SettingsWindow : Window
{
    private Func<CharacterMenu>? _characters;
    private Func<bool>? _detectionOn;
    private bool _filling;
    private bool _railExpanded;
    private readonly ObservableCollection<SettingsPage> _pages;

    internal SettingsWindow(IReadOnlyList<SettingsPage> pages)
        : this(pages, AppSettingsPages.Shared)
    {
    }

    internal SettingsWindow(IReadOnlyList<SettingsPage> pages, AppSettingsPages appPages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(appPages);
        InitializeComponent();
        MapleOverlay.Features.Common.GentleScroll.Attach(PageScroller);
        MapleOverlay.Features.Common.StillDropDowns.Register();
        Theme.DarkTheme.Apply(this);
        if (Theme.AppTheme.IsCompact)
        {
            RailHeader.Visibility = Visibility.Visible;
            SidebarPanel.Margin = new Thickness(8, 10, 8, 10);
            ApplyRail(false);
        }
        _pages = [.. pages, .. appPages.CreatePages()];
        PageList.ItemsSource = _pages;
        Reorder = new PageReorder(PageList, MoveFeature);
        if (_pages.Count > 0)
        {
            PageList.SelectedIndex = 0;
        }
        PageList.SelectionChanged += (_, _) =>
        {
            PageScroller.ScrollToTop();
            RefreshDetection();
            ShowPageSwitch();
        };
        PageList.Loaded += (_, _) => RefreshDetection();
        // The page's margin on the right matches the left whether or not the (10 px) scroll bar takes some of it.
        PageScroller.ScrollChanged += (_, _) =>
        {
            var right = PageScroller.ComputedVerticalScrollBarVisibility == Visibility.Visible ? 14 : 24;
            if (PageHost.Margin.Right != right)
            {
                PageHost.Margin = new Thickness(24, 12, right, 12);
            }
        };
        _ = new ComboReorder(CharacterBox, MoveCharacter);
        CharacterBox.SelectionChanged += (_, _) =>
        {
            if (!_filling && CharacterBox.SelectedItem is ComboBoxItem { Tag: string id })
            {
                _characters?.Invoke().Select(id);
            }
        };
    }

    /// <summary>Compact style: the rail shows icons only, or icons with the page names and switches.</summary>
    private void ApplyRail(bool expanded)
    {
        _railExpanded = expanded;
        SidebarColumn.Width = new GridLength(expanded ? 200 : 52);
        if (TryFindResource(expanded ? "RailItemExpanded" : "RailItemCollapsed") is Style style)
        {
            PageList.ItemContainerStyle = style;
        }
        UpdateCharacterControls();
    }

    private void UpdateCharacterControls()
    {
        var has = _characters is not null;
        var compact = Theme.AppTheme.IsCompact;
        CharacterRow.Visibility = has && (!compact || _railExpanded) ? Visibility.Visible : Visibility.Collapsed;
        CharacterBadge.Visibility = has && compact && !_railExpanded ? Visibility.Visible : Visibility.Collapsed;
        if (_characters?.Invoke() is { } menu)
        {
            var name = menu.Characters.FirstOrDefault(c => c.Id == menu.ActiveId).Name;
            CharacterBadge.Content = string.IsNullOrEmpty(name) ? "?" : name[..1].ToUpperInvariant();
            CharacterBadge.ToolTip = name is null ? "Character" : $"Character: {name}";
        }
    }

    /// <summary>The player reordered the features: their ids as now listed.</summary>
    internal Action<IReadOnlyList<string>>? FeaturesReordered { get; set; }

    internal PageReorder Reorder { get; }

    private void MoveFeature(SettingsPage page, int index)
    {
        var features = _pages.Where(p => p.ModuleId is not null).ToList();
        var heading = features.Select(p => p.Group).FirstOrDefault(g => g is not null);
        var hadFocus = PageList.IsKeyboardFocusWithin;
        _pages.Move(_pages.IndexOf(page), _pages.IndexOf(features[index]));
        features = _pages.Where(p => p.ModuleId is not null).ToList();
        for (var i = 0; i < features.Count; i++)
        {
            features[i].Group = i == 0 ? heading : null;
        }
        // The moved row is drawn anew: grey it again if detection is off, and keep the keyboard on it.
        PageList.UpdateLayout();
        RefreshDetection();
        if (hadFocus)
        {
            (PageList.ItemContainerGenerator.ContainerFromItem(PageList.SelectedItem) as UIElement)?.Focus();
        }
        FeaturesReordered?.Invoke(features.Select(p => p.ModuleId!).ToList());
    }

    /// <summary>Compact style: the rail shows the page names.</summary>
    internal bool RailExpanded => _railExpanded;

    private void OnRailToggleClick(object sender, RoutedEventArgs e) => ApplyRail(!_railExpanded);

    private void MoveCharacter(string id, int index) => _characters?.Invoke().Move?.Invoke(id, index);

    /// <summary>The title of the page that is showing, if any.</summary>
    internal string? SelectedPageTitle => (PageList.SelectedItem as SettingsPage)?.Title;

    /// <summary>Selects the page with this title, if there is one, and opens <paramref name="section"/> on it.</summary>
    internal void SelectPage(string title, string? section = null)
    {
        if (PageList.ItemsSource is IEnumerable<SettingsPage> pages && pages.FirstOrDefault(p => p.Title == title) is { } page)
        {
            PageList.SelectedItem = page;
            if (section is not null && page.Content is ISectionedSettingsView view)
            {
                // After layout, so there is something to scroll to.
                Dispatcher.BeginInvoke(() => view.ShowSection(section), System.Windows.Threading.DispatcherPriority.Loaded);
            }
        }
    }

    /// <summary>Shows the character picker above the pages.</summary>
    internal void SetCharacters(Func<CharacterMenu> characters)
    {
        _characters = characters ?? throw new ArgumentNullException(nameof(characters));
        UpdateCharacterControls();
        RefreshCharacters();
        CharacterDetect.Visibility = characters().Detect is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>The characters or the active one changed.</summary>
    internal void RefreshCharacters()
    {
        if (_characters?.Invoke() is not { } menu)
        {
            return;
        }
        _filling = true;
        CharacterBox.Items.Clear();
        foreach (var (id, name) in menu.Characters)
        {
            CharacterBox.Items.Add(new ComboBoxItem { Content = name, Tag = id, IsSelected = id == menu.ActiveId });
        }
        _filling = false;
        UpdateCharacterControls();
    }

    /// <summary>Tells the window how to ask whether detection is on, so the features look greyed out while it is off.</summary>
    internal void SetDetectionSource(Func<bool> detectionOn)
    {
        _detectionOn = detectionOn ?? throw new ArgumentNullException(nameof(detectionOn));
        RefreshDetection();
    }

    /// <summary>
    /// Compact: a page with an on/off switch gets a checkbox right after its title, in the same row, so it sits the same
    /// way on every page. It is added once per page and stays with the page.
    /// </summary>
    private void ShowPageSwitch()
    {
        if (!AppTheme.IsCompact || PageList.SelectedItem is not SettingsPage { Switch: { } pageSwitch, Content: DependencyObject content })
        {
            return;
        }
        var style = TryFindResource("PageTitle");
        var title = Logical(content).OfType<TextBlock>().FirstOrDefault(t => Equals(t.Tag, SettingsUi.TitleTag) || (style is not null && ReferenceEquals(t.Style, style)));
        if (title?.Parent is not Panel parent || parent is { Tag: PageSwitchRowTag })
        {
            return;
        }
        // On the bottom of the title's line (just above where its letters' tails go), whatever size the page gives its title.
        var box = new CheckBox
        {
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(12, 0, 0, Math.Round(title.FontSize * 0.22)),
            ToolTip = "This feature on or off",
        };
        box.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new System.Windows.Data.Binding(nameof(PageSwitch.IsOn)) { Source = pageSwitch, Mode = System.Windows.Data.BindingMode.TwoWay });
        var row = new StackPanel { Orientation = Orientation.Horizontal, Tag = PageSwitchRowTag, Margin = title.Margin, VerticalAlignment = VerticalAlignment.Top };
        DockPanel.SetDock(row, DockPanel.GetDock(title));
        var at = parent.Children.IndexOf(title);
        title.Margin = new Thickness(0);
        parent.Children.RemoveAt(at);
        row.Children.Add(title);
        row.Children.Add(box);
        parent.Children.Insert(at, row);
    }

    private const string PageSwitchRowTag = "PageSwitchRow";

    private static IEnumerable<DependencyObject> Logical(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            yield return child;
            foreach (var deeper in Logical(child))
            {
                yield return deeper;
            }
        }
    }

    /// <summary>Detection was switched on or off: the features are greyed out (still editable) while it is off.</summary>
    internal void RefreshDetection()
    {
        var off = _detectionOn is not null && !_detectionOn();
        foreach (var page in PageList.Items.OfType<SettingsPage>())
        {
            if (page.ModuleId is not null && PageList.ItemContainerGenerator.ContainerFromItem(page) is UIElement row)
            {
                row.Opacity = off ? 0.45 : 1;
            }
        }
        PageHost.Opacity = off && PageList.SelectedItem is SettingsPage { ModuleId: not null } ? 0.45 : 1;
        PageHost.ToolTip = PageHost.Opacity < 1 ? "Detection is off, so nothing here will alert. Turn it on from Home." : null;
    }

    /// <summary>A feature was switched on or off somewhere else.</summary>
    internal void RefreshSwitches()
    {
        foreach (var page in PageList.Items.OfType<SettingsPage>())
        {
            page.Switch?.Refresh();
        }
    }

    private void OnCharacterDetectClick(object sender, RoutedEventArgs e) => _characters?.Invoke().Detect?.Invoke();

    private void OnCharacterMoreClick(object sender, RoutedEventArgs e)
    {
        if (_characters?.Invoke() is not { } menu)
        {
            return;
        }
        // The app's own menu, like the preset one on the feature pages: not the default Windows one.
        CharacterMenuItems.Children.Clear();
        void Add(string text, Action action, bool enabled = true)
        {
            var item = new Button { Content = text, IsEnabled = enabled, Padding = new Thickness(8, 4, 8, 4), HorizontalContentAlignment = HorizontalAlignment.Left };
            item.SetResourceReference(StyleProperty, "Plain");
            item.Click += (_, _) =>
            {
                CharacterMenuPopup.IsOpen = false;
                action();
            };
            CharacterMenuItems.Children.Add(item);
        }
        // The collapsed rail has no picker, so its character button lists the characters here too.
        var fromBadge = ReferenceEquals(sender, CharacterBadge);
        if (fromBadge)
        {
            foreach (var (id, name) in menu.Characters)
            {
                var picked = id;
                Add((id == menu.ActiveId ? "✓ " : "    ") + name, () => menu.Select(picked));
            }
            if (menu.Detect is { } detect)
            {
                Add("Detect character", detect);
            }
        }
        CharacterMenuPopup.PlacementTarget = (UIElement)sender;
        CharacterMenuPopup.Placement = fromBadge
            ? System.Windows.Controls.Primitives.PlacementMode.Right
            : System.Windows.Controls.Primitives.PlacementMode.Bottom;
        Add("New character...", menu.New);
        Add("Rename...", menu.Rename);
        Add("Delete...", menu.Delete, menu.Characters.Count > 1);
        CharacterMenuPopup.IsOpen = !CharacterMenuPopup.IsOpen;
    }
}
