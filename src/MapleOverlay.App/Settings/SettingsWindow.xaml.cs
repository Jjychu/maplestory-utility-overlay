using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Tray;
using MapleOverlay.Core;

namespace MapleOverlay.App.Settings;

/// <summary>
/// The app's window. Hosts the pages it is given, then the App-level pages from <see cref="AppSettingsPages"/>;
/// it doesn't know about modules or the store.
/// </summary>
public partial class SettingsWindow : Window
{
    private Func<CharacterMenu>? _characters;
    private bool _filling;

    internal SettingsWindow(IReadOnlyList<SettingsPage> pages)
        : this(pages, AppSettingsPages.Shared)
    {
    }

    internal SettingsWindow(IReadOnlyList<SettingsPage> pages, AppSettingsPages appPages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(appPages);
        InitializeComponent();
        Theme.DarkTheme.Apply(this);
        pages = [.. pages, .. appPages.CreatePages()];
        PageList.ItemsSource = pages;
        if (pages.Count > 0)
        {
            PageList.SelectedIndex = 0;
        }
        PageList.SelectionChanged += (_, _) => PageScroller.ScrollToTop();
        // The page's margin on the right matches the left whether or not the (10 px) scroll bar takes some of it.
        PageScroller.ScrollChanged += (_, _) =>
        {
            var right = PageScroller.ComputedVerticalScrollBarVisibility == Visibility.Visible ? 14 : 24;
            if (PageHost.Margin.Right != right)
            {
                PageHost.Margin = new Thickness(24, 12, right, 12);
            }
        };
        CharacterBox.SelectionChanged += (_, _) =>
        {
            if (!_filling && CharacterBox.SelectedItem is ComboBoxItem { Tag: string id })
            {
                _characters?.Invoke().Select(id);
            }
        };
    }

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
        CharacterRow.Visibility = Visibility.Visible;
        RefreshCharacters();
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
    }

    /// <summary>A feature was switched on or off somewhere else.</summary>
    internal void RefreshSwitches()
    {
        foreach (var page in PageList.Items.OfType<SettingsPage>())
        {
            page.Switch?.Refresh();
        }
    }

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
        Add("New character...", menu.New);
        Add("Rename...", menu.Rename);
        Add("Delete...", menu.Delete, menu.Characters.Count > 1);
        CharacterMenuPopup.IsOpen = !CharacterMenuPopup.IsOpen;
    }
}
