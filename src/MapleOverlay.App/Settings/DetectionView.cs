using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace MapleOverlay.App.Settings;

/// <summary>
/// The "Detection" entry under Home: the switch is in the sidebar beside it, this page says what detection is doing.
/// While it is off the feature pages are greyed out.
/// </summary>
internal sealed class DetectionView : StackPanel
{
    private readonly Func<string> _status;
    private readonly TextBlock _text = new() { TextWrapping = TextWrapping.Wrap };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };

    public DetectionView(Func<string> status, ReadRateSettingsView? readRate = null, bool compact = false)
    {
        _status = status ?? throw new ArgumentNullException(nameof(status));
        _text.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        var note = new TextBlock
        {
            Text = "Turn detection on or off with the switch beside Detection in the list on the left. While it is off nothing is read "
                + "from the screen and the features are greyed out; their settings are kept.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 0),
        };
        note.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
        Children.Add(SettingsUi.Title("Detection"));
        Children.Add(SettingsUi.Box(new StackPanel { Children = { _text, note } }));
        if (readRate is not null)
        {
            Children.Add(compact ? SettingsUi.Section("Screen Reading", readRate, open: true) : SettingsUi.Card("Screen Reading", readRate));
        }
        _timer.Tick += (_, _) => Refresh();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible)
            {
                Refresh();
                _timer.Start();
            }
            else
            {
                _timer.Stop();
            }
        };
        Refresh();
    }

    private void Refresh() => _text.Text = _status();
}
