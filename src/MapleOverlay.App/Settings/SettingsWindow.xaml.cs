using System.Windows;

namespace MapleOverlay.App.Settings;

/// <summary>
/// The settings shell. Hosts the pages it is given, then the App-level pages from <see cref="AppSettingsPages"/>;
/// it doesn't know about modules or the store.
/// </summary>
public partial class SettingsWindow : Window
{
    internal SettingsWindow(IReadOnlyList<SettingsPage> pages)
        : this(pages, AppSettingsPages.Shared)
    {
    }

    internal SettingsWindow(IReadOnlyList<SettingsPage> pages, AppSettingsPages appPages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(appPages);
        InitializeComponent();
        pages = [.. pages, .. appPages.CreatePages()];
        PageList.ItemsSource = pages;
        if (pages.Count > 0)
        {
            PageList.SelectedIndex = 0;
        }
    }
}
