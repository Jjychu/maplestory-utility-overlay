using System.Windows;

namespace MapleOverlay.App.Settings;

/// <summary>The settings shell. Hosts the pages it is given; it doesn't know about modules or the store.</summary>
public partial class SettingsWindow : Window
{
    internal SettingsWindow(IReadOnlyList<SettingsPage> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        InitializeComponent();
        PageList.ItemsSource = pages;
        if (pages.Count > 0)
        {
            PageList.SelectedIndex = 0;
        }
    }
}
