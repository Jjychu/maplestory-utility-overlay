using System.Diagnostics;

namespace MapleOverlay.App.Updates;

/// <summary>A newer release the player can be told about.</summary>
internal sealed record AvailableUpdate(ReleaseVersion Current, ReleaseVersion Latest, string PageUrl);

/// <summary>The "updates" global settings section.</summary>
public sealed class UpdateSettings
{
    /// <summary>Check GitHub Releases for a newer version when the app starts. On by default.</summary>
    public bool CheckOnLaunch { get; set; } = true;

    /// <summary>Also tell of newer beta versions. On by default.</summary>
    public bool IncludeBetas { get; set; } = true;
}

/// <summary>
/// Asks the release source for the latest release and decides whether it's newer than this build.
/// Never throws: offline, timeouts, rate limits and odd responses are logged and treated as "no update".
/// It only reads; it never downloads or installs anything.
/// </summary>
internal sealed class UpdateChecker(IReleaseSource source, ReleaseVersion current, TimeSpan timeout, Action<string>? log = null, bool includeBetas = false)
{
    /// <summary>How long the launch check waits for GitHub before giving up.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

    private readonly Action<string> _log = log ?? (message => Trace.TraceWarning(message));

    public async Task<AvailableUpdate?> CheckAsync(CancellationToken cancellationToken = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);
        try
        {
            var latest = await source.GetLatestAsync(includeBetas, cts.Token).ConfigureAwait(false);
            return Evaluate(latest, current, _log, includeBetas);
        }
        catch (Exception ex)
        {
            _log($"Update check failed: {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// The update to offer for <paramref name="latest"/>, or null if there's nothing newer. A beta is only offered with
    /// <paramref name="includeBetas"/>.
    /// </summary>
    internal static AvailableUpdate? Evaluate(ReleaseInfo? latest, ReleaseVersion current, Action<string>? log = null, bool includeBetas = false)
    {
        if (latest is null || latest.IsDraft || (latest.IsPrerelease && !includeBetas))
        {
            return null;
        }
        if (!ReleaseVersion.TryParse(latest.TagName, out var version))
        {
            log?.Invoke($"Update check: ignoring release tag '{latest.TagName}' (not a version).");
            return null;
        }
        if ((version.IsPrerelease && !includeBetas) || !(version > current))
        {
            return null;
        }
        return new AvailableUpdate(current, version, latest.PageUrl);
    }
}
