using System.Globalization;

namespace MapleOverlay.App.FightVideos;

/// <summary>The part of a video that is read, in the video's own time.</summary>
/// <param name="To">Where it ends; null: with the video.</param>
internal sealed record VideoSection(TimeSpan From, TimeSpan? To)
{
    /// <summary>The shortest section that can be chosen.</summary>
    public const double Shortest = 1;

    public static VideoSection Whole { get; } = new(TimeSpan.Zero, null);

    public bool Holds(TimeSpan time) => time >= From && !(time >= To);

    /// <summary>The moment at a share of the section; <paramref name="length"/> is the video's.</summary>
    public TimeSpan At(double share, TimeSpan length) => From + (((To ?? length) - From) * share);

    /// <summary>
    /// The section after its start was set to a second of the video: always inside the video, in whole seconds. A start
    /// that isn't before the end begins another section, up to the video's end.
    /// </summary>
    public VideoSection StartingAt(double seconds, double length)
    {
        var from = Math.Clamp(Math.Floor(seconds), 0, Math.Max(0, Math.Floor(length) - Shortest));
        return new(TimeSpan.FromSeconds(from), To is { } to && to.TotalSeconds >= from + Shortest ? To : null);
    }

    /// <summary>The same for its end; one that isn't after the start begins another section, from the video's beginning.</summary>
    public VideoSection EndingAt(double seconds, double length)
    {
        var to = Math.Max(Shortest, Math.Ceiling(seconds));
        var from = From.TotalSeconds <= to - Shortest ? From : TimeSpan.Zero;
        // The video's last, broken second is written as the whole one before it.
        return new(from, to >= Math.Floor(length) ? null : TimeSpan.FromSeconds(to));
    }

    /// <summary>A second of the video as the graph writes times: 2:10, 62:10.</summary>
    public static string Written(double seconds) => string.Create(CultureInfo.InvariantCulture, $"{(long)seconds / 60}:{(long)seconds % 60:00}");

    /// <summary>The seconds of a time as typed: "2:10", "1:02:10", or just seconds. Null if it isn't one.</summary>
    public static double? Typed(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var parts = text.Trim().Split(':');
        if (parts.Length > 3)
        {
            return null;
        }
        var seconds = 0.0;
        for (var i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out var part) || (i > 0 && part > 59))
            {
                return null;
            }
            seconds = (seconds * 60) + part;
        }
        return seconds;
    }
}
