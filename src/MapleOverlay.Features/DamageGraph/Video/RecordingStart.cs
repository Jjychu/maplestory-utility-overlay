using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace MapleOverlay.Features.DamageGraph.Video;

/// <summary>Where a fight starts in a video of it, from when each of them began.</summary>
public static partial class RecordingStart
{
    private const double BeforeVideo = 30, LongestVideo = 12 * 3600;

    /// <summary>
    /// The second of the video at which the fight starts (below 0: it started before the video), or null if neither the
    /// date and time in the file's name nor the file's creation time fits the fight. A clock change in between isn't
    /// allowed for.
    /// </summary>
    /// <param name="createdLocal">When the file was created, in the PC's own time.</param>
    /// <param name="videoSeconds">The video's length; null if it isn't known.</param>
    public static double? Guess(string path, DateTimeOffset fightStartedUtc, DateTime createdLocal, double? videoSeconds)
    {
        var fight = fightStartedUtc.LocalDateTime;
        return From(Named(path)) ?? From(createdLocal);

        double? From(DateTime? video) =>
            video is { } began && (fight - began).TotalSeconds is var start && start >= -BeforeVideo && start <= (videoSeconds ?? LongestVideo)
                ? start
                : null;
    }

    /// <summary>
    /// When a video began, in the PC's own time: by its name, or else by the file's times. A copied file is created
    /// late, but still says when the video was last written, which is its end.
    /// </summary>
    public static DateTime Began(string path, DateTime createdLocal, DateTime writtenLocal, TimeSpan? length)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Named(path) ?? (writtenLocal - (length ?? TimeSpan.Zero) is var began && began < createdLocal ? began : createdLocal);
    }

    // The first date and time in the file's name, as recorders write them.
    private static DateTime? Named(string path)
    {
        foreach (Match match in Stamp().Matches(Path.GetFileName(path)))
        {
            var digits = string.Concat(new[] { "y", "mo", "d", "h", "mi", "s" }.Select(part => match.Groups[part].Value));
            if (DateTime.TryParseExact(digits, "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            {
                return time;
            }
        }
        return null;
    }

    [GeneratedRegex(@"(?<![0-9])(?<y>20[0-9]{2})(?<a>[-._]?)(?<mo>[0-9]{2})\k<a>(?<d>[0-9]{2})(?: ?- ?|[ _T])(?<h>[0-9]{2})(?<b>[-._]?)(?<mi>[0-9]{2})\k<b>(?<s>[0-9]{2})(?![0-9])")]
    private static partial Regex Stamp();
}
