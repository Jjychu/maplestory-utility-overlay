using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;

namespace MapleOverlay.Features.Fatal;

/// <summary>The Fatal tracker's settings page. Its DataContext is a <see cref="FatalSettings"/>.</summary>
public partial class FatalSettingsView : UserControl
{
    public FatalSettingsView()
    {
        InitializeComponent();
        LeadChoice.ItemsSource = Enumerable.Range(FatalSettings.MinLeadSeconds, FatalSettings.MaxLeadSeconds - FatalSettings.MinLeadSeconds + 1).ToList();
        LeadChoice.SelectedItem = 5;
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is FatalSettings old)
            {
                old.LeadAlertSeconds.CollectionChanged -= OnLeadsChanged;
            }
            if (e.NewValue is FatalSettings now)
            {
                now.LeadAlertSeconds.CollectionChanged += OnLeadsChanged;
            }
            UpdateEmptyHint();
        };
    }

    private FatalSettings? Settings => DataContext as FatalSettings;

    private void OnResetDigitSizeClick(object sender, RoutedEventArgs e)
    {
        if (Settings is { } settings)
        {
            settings.DigitSizePercent = FatalSettings.DefaultDigitSizePercent;
        }
    }

    private void OnLeadsChanged(object? sender, NotifyCollectionChangedEventArgs e) => UpdateEmptyHint();

    private void UpdateEmptyHint() =>
        NoLeadsText.Visibility = Settings is { LeadAlertSeconds.Count: > 0 } ? Visibility.Collapsed : Visibility.Visible;

    private void OnAddLeadClick(object sender, RoutedEventArgs e)
    {
        if (Settings is { } settings && LeadChoice.SelectedItem is int seconds)
        {
            settings.AddLeadAlert(seconds);
        }
    }

    private void OnRemoveLeadClick(object sender, RoutedEventArgs e)
    {
        if (Settings is { } settings && sender is FrameworkElement { Tag: int seconds })
        {
            settings.RemoveLeadAlert(seconds);
        }
    }
}
