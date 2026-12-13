using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Settings;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Updates;

/// <summary>What "Check now" found: a newer release, none, or no answer.</summary>
internal sealed record UpdateResult(AvailableUpdate? Update, bool Failed);

/// <summary>The update options on the "General" page: the launch check, checking now and the running version.</summary>
internal sealed class UpdatesSettingsView : StackPanel
{
    /// <param name="check">Null leaves out "Check now".</param>
    public UpdatesSettingsView(ISettingsSection settings, ReleaseVersion current, Func<Task<UpdateResult>>? check = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(current);

        CheckOnLaunch = SettingsUi.Switch(
            "Check for a new version when MapleOverlay starts", settings.Get<UpdateSettings>().CheckOnLaunch,
            on => Save(settings, on));
        CheckOnLaunch.ToolTip = "Only asks GitHub whether a newer release exists. It never downloads or installs anything by itself.";
        Children.Add(CheckOnLaunch);

        Children.Add(SettingsUi.Note($"This is version {current}."));
        if (check is null)
        {
            return;
        }
        var result = SettingsUi.Note("");
        result.VerticalAlignment = VerticalAlignment.Center;
        AvailableUpdate? found = null;
        var download = SettingsUi.Button("Download", () => UpdateCheck.OpenPage(found!), "Opens the download page in your browser.");
        download.Visibility = Visibility.Collapsed;
        Button? now = null;
        now = SettingsUi.Button("Check now", async () =>
        {
            now!.IsEnabled = false;
            result.Text = "Checking...";
            var answer = await check();
            found = answer.Update;
            result.Text = answer.Update is { } update ? $"Version {update.Latest} is available."
                : answer.Failed ? "Couldn't check. Try again later."
                : "You're up to date.";
            download.Visibility = found is null ? Visibility.Collapsed : Visibility.Visible;
            now.IsEnabled = true;
        });
        Children.Add(new WrapPanel { Margin = new Thickness(0, 6, 0, 0), Children = { now, download, result } });
    }

    internal CheckBox CheckOnLaunch { get; }

    private static void Save(ISettingsSection settings, bool checkOnLaunch)
    {
        var value = settings.Get<UpdateSettings>();
        value.CheckOnLaunch = checkOnLaunch;
        settings.Set(value);
    }
}
