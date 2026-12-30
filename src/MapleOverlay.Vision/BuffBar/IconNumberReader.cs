using MapleOverlay.Core.Detection;

namespace MapleOverlay.Vision.BuffBar;

/// <summary>The number on an icon.</summary>
/// <param name="Time">The time left, when the icon shows it to the second.</param>
/// <param name="Minutes">The whole minutes left, when it shows only those (white). Never an exact time.</param>
/// <param name="InCorner">The number is in the icon's corner, where <see cref="Quickslot.CooldownSlotReader"/> may not see it.</param>
public readonly record struct IconNumber(TimeSpan? Time, int? Minutes, bool InCorner)
{
    public bool Shows => Time is not null || Minutes is not null;

    /// <summary>The time left or, with only minutes showing, the least it can be; null with no number.</summary>
    public TimeSpan? AtLeast => Time ?? (Minutes is { } m ? TimeSpan.FromMinutes(m) : null);

    /// <summary>The time left or, with only minutes showing, the most it can be; null with no number.</summary>
    public TimeSpan? AtMost => Time ?? (Minutes is { } m ? TimeSpan.FromMinutes(m) + TimeSpan.FromSeconds(59) : null);
}

/// <summary>
/// Reads the time left on a buff or a skill in whichever way the game is set to show it: large or small in the middle, in
/// a corner, or white minutes. Nothing has to be set or calibrated: each look differs in place, size or colour.
/// </summary>
/// <remarks>Keeps the last pixels and result, so use one instance per watched icon; not thread-safe.</remarks>
public sealed class IconNumberReader(bool onSkill)
{
    private readonly CountdownReader _large = new();
    private readonly CountdownReader _small = new();
    private readonly CountdownReader _corner = new();
    private readonly CountdownReader _minutes = new();

    public IconNumber Read(CapturedFrame frame, int x, int y, int size)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (!frame.Luma.IsEmpty)
        {
            // A video blurs colours, and only the large number was tried on one.
            return new IconNumber(Read(_large, frame, x, y, size, CountdownLayout.Centered), null, false);
        }
        // The middle of a number in one font can pass for a shorter one in the other (a small 1:08 read as a large 4, a large
        // 3:16 as a small 1), so the one with more digits found is right, even if those of the large one don't make a number.
        var large = Read(_large, frame, x, y, size, CountdownLayout.Centered);
        if (large is not null && _large.Found >= 2)
        {
            return new IconNumber(large, null, false); // the usual case: no second search. Only single digits were ever mistaken.
        }
        var small = Read(_small, frame, x, y, size, CountdownLayout.CenteredSmall);
        var isLarge = large is null ? _large.Found > _small.Found : small is null || _large.Found >= _small.Found;
        if ((isLarge ? large : small) is { } middle)
        {
            return new IconNumber(middle, null, false);
        }
        if (Read(_corner, frame, x, y, size, onSkill ? CountdownLayout.SkillCorner : CountdownLayout.BuffCorner) is { } corner)
        {
            return new IconNumber(corner, null, true);
        }
        return Read(_minutes, frame, x, y, size, onSkill ? CountdownLayout.SkillMinutes : CountdownLayout.BuffMinutes) is { } minutes
            ? new IconNumber(null, (int)minutes.TotalMinutes, true)
            : default;
    }

    private static TimeSpan? Read(CountdownReader reader, CapturedFrame frame, int x, int y, int size, CountdownLayout layout) =>
        reader.Read(frame.Pixels.Span, frame.Stride, frame.Width, frame.Height, x, y, size, layout, frame.Luma.Span);
}
