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

    public DetectionView(Func<string> status, ReadRateSettingsView? readRate = null)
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
        Children.Add(SettingsUi.Card("Game Settings", GameSettings()));
        if (readRate is not null)
        {
            Children.Add(SettingsUi.Card("Screen Reading", readRate));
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

    /// <summary>The two of the game's own options (Settings > UI) that the numbers on skills and buffs read less well with.</summary>
    private static StackPanel GameSettings()
    {
        var panel = new StackPanel();
        void Add(string text, double above)
        {
            var line = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, above, 0, 0) };
            line.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Muted");
            panel.Children.Add(line);
        }
        Add("Every way the game shows cooldown and buff times can be read, but two choices in the game's UI settings work less well:", 0);
        Add("• Quick Slot and Buff Display Method: \"Default\" shows no seconds from one minute up. It takes 2 seconds to tell a burst "
            + "from a mini burst after you use it, and the damage graph may mark both burst and mini burst. \"Sec.\" or \"Min. + Sec.\" is better.", 6);
        Add("• UI Size: with \"Default Ratio\", some small buff times in an icon's corner can go unread for a few seconds. "
            + "\"Ideal Ratio\" is better, or show the times in the middle of the icons.", 6);
        return panel;
    }

    private void Refresh() => _text.Text = _status();
}
