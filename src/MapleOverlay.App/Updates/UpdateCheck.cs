using System.Diagnostics;
using System.Reflection;
using System.Windows.Threading;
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
    /// If the toggle (on the General settings page) is on, starts the check in the background.
    /// Call once from <c>App.OnStartup</c> on the UI thread.
    /// </summary>
    public static void Start(ISettingsSection settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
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
    /// <paramref name="onUpdate"/> once if a newer release exists (a beta only where they are asked for). Never throws.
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
            var options = settings.Get<UpdateSettings>();
            if (!options.CheckOnLaunch)
            {
                return;
            }
            var update = await new UpdateChecker(source, current, timeout ?? UpdateChecker.DefaultTimeout, log, options.IncludeBetas)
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

    /// <summary>The "Check now" button: one check, whatever the launch setting says.</summary>
    public static async Task<UpdateResult> CheckNowAsync(ISettingsSection settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var includeBetas = settings.Get<UpdateSettings>().IncludeBetas;
        var failed = false;
        using var http = GitHubReleaseSource.CreateHttpClient(UpdateChecker.DefaultTimeout);
        var update = await new UpdateChecker(new GitHubReleaseSource(http), CurrentVersion, UpdateChecker.DefaultTimeout, message =>
        {
            failed = true;
            Trace.TraceWarning(message);
        }, includeBetas).CheckAsync();
        return new UpdateResult(update, failed && update is null);
    }

    /// <summary>The prompt text shown for <paramref name="update"/>.</summary>
    internal static string PromptText(AvailableUpdate update) =>
        $"MapleOverlay {update.Latest} is available (you have {update.Current}).\n\n"
        + "\"Download\" opens the download page in your browser. MapleOverlay won't download or install anything itself.";

    private static void Prompt(AvailableUpdate update)
    {
        if (Theme.AppDialog.Ask("MapleOverlay Update", PromptText(update), "Download", "Later"))
        {
            OpenPage(update);
        }
    }

    /// <summary>Opens the release page in the player's browser.</summary>
    internal static void OpenPage(AvailableUpdate update)
    {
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
