using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Tray;
using MapleOverlay.App.Theme;
using MapleOverlay.Core;
using MapleOverlay.Features.Common;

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

    private void UpdateCharacterControls() => CharacterRow.Visibility = _characters is not null ? Visibility.Visible : Visibility.Collapsed;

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
        CharacterMenuPopup.PlacementTarget = (UIElement)sender;
        CharacterMenuPopup.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        Add("New character...", menu.New);
        Add("Rename...", menu.Rename);
        Add("Delete...", menu.Delete, menu.Characters.Count > 1);
        OpenToggle.Toggle(CharacterMore, CharacterMenuPopup);
    }
}
