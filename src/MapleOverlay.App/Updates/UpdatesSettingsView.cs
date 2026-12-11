using System.Windows;
using System.Windows.Controls;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Updates;

/// <summary>The "Updates" settings page: the launch-check toggle and the running version.</summary>
internal sealed class UpdatesSettingsView : StackPanel
{
    public UpdatesSettingsView(ISettingsSection settings, ReleaseVersion current)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(current);
        Margin = new Thickness(4);

        CheckOnLaunch = new CheckBox
        {
            Content = "Check for a new version when MapleOverlay starts",
            IsChecked = settings.Get<UpdateSettings>().CheckOnLaunch,
        };
        CheckOnLaunch.Checked += (_, _) => Save(settings, true);
        CheckOnLaunch.Unchecked += (_, _) => Save(settings, false);
        Children.Add(CheckOnLaunch);

        Children.Add(new TextBlock
        {
            Text = "MapleOverlay only asks GitHub whether a newer release exists and shows a prompt. "
                + "It never downloads or installs anything by itself.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 0),
        });
        Children.Add(new TextBlock { Text = $"This is version {current}.", Margin = new Thickness(0, 8, 0, 0) });
    }

    internal CheckBox CheckOnLaunch { get; }

    private static void Save(ISettingsSection settings, bool checkOnLaunch)
    {
        var value = settings.Get<UpdateSettings>();
        value.CheckOnLaunch = checkOnLaunch;
        settings.Set(value);
    }
}
