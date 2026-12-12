using System.Windows.Controls;
using MapleOverlay.App.Settings;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Updates;

/// <summary>The update options on the "General" settings page: the launch-check toggle and the running version.</summary>
internal sealed class UpdatesSettingsView : StackPanel
{
    public UpdatesSettingsView(ISettingsSection settings, ReleaseVersion current)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(current);

        CheckOnLaunch = SettingsUi.CheckBox(
            "Check for a new version when MapleOverlay starts", settings.Get<UpdateSettings>().CheckOnLaunch);
        CheckOnLaunch.ToolTip = "Only asks GitHub whether a newer release exists. It never downloads or installs anything by itself.";
        CheckOnLaunch.Checked += (_, _) => Save(settings, true);
        CheckOnLaunch.Unchecked += (_, _) => Save(settings, false);
        Children.Add(CheckOnLaunch);

        Children.Add(SettingsUi.Note($"This is version {current}."));
    }

    internal CheckBox CheckOnLaunch { get; }

    private static void Save(ISettingsSection settings, bool checkOnLaunch)
    {
        var value = settings.Get<UpdateSettings>();
        value.CheckOnLaunch = checkOnLaunch;
        settings.Set(value);
    }
}
