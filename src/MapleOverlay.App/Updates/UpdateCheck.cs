using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using MapleOverlay.App.Overlay;
using MapleOverlay.App.Settings;
using MapleOverlay.Core.Settings;

namespace MapleOverlay.App.Updates;

/// <summary>
/// The launch-time update check. Off the UI thread, short timeout, quiet on failure, and it only ever shows
/// a prompt that can open the release page; it never downloads or installs anything.
/// </summary>
internal static class UpdateCheck
{
    /// <summary>The settings section that holds <see cref="UpdateSettings"/>.</summary>
    public const string SettingsKey = "updates";

    /// <summary>This build's version (from the assembly's informational version, set by the release workflow).</summary>
    public static ReleaseVersion CurrentVersion { get; } = ReadCurrentVersion();

    /// <summary>
    /// Registers the Updates settings page and, if the toggle is on, starts the check in the background.
    /// Call once from <c>App.OnStartup</c> on the UI thread.
    /// </summary>
    public static void Start(ISettingsSection settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        AppSettingsPages.Shared.Register("Updates", () => new UpdatesSettingsView(settings, CurrentVersion));

        var dispatcher = Dispatcher.CurrentDispatcher;
        _ = Task.Run(async () =>
        {
            using var http = GitHubReleaseSource.CreateHttpClient(UpdateChecker.DefaultTimeout);
            await RunAsync(
                settings,
                new GitHubReleaseSource(http),
                CurrentVersion,
                update => dispatcher.InvokeAsync(() => Prompt(update))).ConfigureAwait(false);
        });
    }

    /// <summary>
    /// Runs one check: does nothing (no network call) if the toggle is off; otherwise calls
    /// <paramref name="onUpdate"/> once if a newer stable release exists. Never throws.
    /// </summary>
    internal static async Task RunAsync(
        ISettingsSection settings,
        IReleaseSource source,
        ReleaseVersion current,
        Action<AvailableUpdate> onUpdate,
        TimeSpan? timeout = null,
        Action<string>? log = null)
    {
        log ??= message => Trace.TraceWarning(message);
        try
        {
            if (!settings.Get<UpdateSettings>().CheckOnLaunch)
            {
                return;
            }
            var update = await new UpdateChecker(source, current, timeout ?? UpdateChecker.DefaultTimeout, log)
                .CheckAsync().ConfigureAwait(false);
            if (update is not null)
            {
                onUpdate(update);
            }
        }
        catch (Exception ex)
        {
            log($"Update check failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>The prompt text shown for <paramref name="update"/>.</summary>
    internal static string PromptText(AvailableUpdate update) =>
        $"MapleOverlay {update.Latest} is available (you have {update.Current}).\n\n"
        + "Open the download page in your browser? MapleOverlay won't download or install anything itself.";

    private static void Prompt(AvailableUpdate update)
    {
        var answer = TopmostMessageBox.Show(
            PromptText(update), "MapleOverlay update", MessageBoxButton.YesNo, MessageBoxImage.Information);
        if (answer != MessageBoxResult.Yes)
        {
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(update.PageUrl) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"Couldn't open the release page: {ex.Message}");
        }
    }

    private static ReleaseVersion ReadCurrentVersion()
    {
        var assembly = typeof(UpdateCheck).Assembly;
        var text = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString();
        return ReleaseVersion.TryParse(text, out var version) ? version : ReleaseVersion.Parse("0.0.0");
    }
}
