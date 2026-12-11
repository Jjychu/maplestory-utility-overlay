using System.Windows;

namespace MapleOverlay.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    private void OnSettingsClick(object sender, RoutedEventArgs e) => ((App)Application.Current).ShowSettings();
}
