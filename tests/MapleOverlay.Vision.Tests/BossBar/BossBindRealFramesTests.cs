using MapleOverlay.Core.Events;
using MapleOverlay.Vision.BossBar;
using MapleOverlay.Vision.BuffBar;
using MapleOverlay.Vision.Tests.Quickslot;

namespace MapleOverlay.Vision.Tests.BossBar;

/// <summary>
/// The maintainer's 720p frames of a Hard Altar of Desire practice run (2026-12-18): a row of debuff icons under the boss
/// HP bar, the blue one a bind counting down 12, 10, 7, 5, 3, then no number while it flashes, then gone. Only the top
/// strip is kept in the fixtures (37-45). Icons are 32 px, the first at x 279, y 20, side by side.
/// </summary>
public class BossBindRealFramesTests
{
    private const int IconX = 279;
    private const int IconY = 20;
    private const int IconSize = 32;

    private static readonly string[] Frames =
    [
        "37_720p_boss-bind_12.png", "38_720p_boss-bind_10.png", "39_720p_boss-bind_7.png", "40_720p_boss-bind_5.png",
        "41_720p_boss-bind_3.png", "42_720p_boss-bind_none-flash-a.png", "43_720p_boss-bind_none-flash-b.png",
        "44_720p_boss-bind_gone.png",
    ];

    /// <summary>The number on each icon of the row, left to right (null: none shown), in frames 37-45.</summary>
    public static TheoryData<string, int, int?> Numbers => new()
    {
        { "37_720p_boss-bind_12.png", 0, 12 }, { "37_720p_boss-bind_12.png", 1, 37 }, { "37_720p_boss-bind_12.png", 2, 99 },
        { "37_720p_boss-bind_12.png", 3, null }, { "37_720p_boss-bind_12.png", 4, 28 },
        { "38_720p_boss-bind_10.png", 0, 10 }, { "38_720p_boss-bind_10.png", 1, 35 }, { "38_720p_boss-bind_10.png", 2, 96 },
        { "38_720p_boss-bind_10.png", 3, 26 },
        { "39_720p_boss-bind_7.png", 0, 7 }, { "39_720p_boss-bind_7.png", 1, 32 }, { "39_720p_boss-bind_7.png", 2, 94 },
        { "39_720p_boss-bind_7.png", 3, 23 },
        { "40_720p_boss-bind_5.png", 0, 5 }, { "40_720p_boss-bind_5.png", 1, 30 }, { "40_720p_boss-bind_5.png", 2, 91 },
        { "40_720p_boss-bind_5.png", 3, 21 },
        { "41_720p_boss-bind_3.png", 0, 3 }, { "41_720p_boss-bind_3.png", 1, 28 }, { "41_720p_boss-bind_3.png", 2, 89 },
        { "41_720p_boss-bind_3.png", 3, 18 },
        { "42_720p_boss-bind_none-flash-a.png", 0, null }, { "42_720p_boss-bind_none-flash-a.png", 1, 26 },
        { "42_720p_boss-bind_none-flash-a.png", 2, 87 }, { "42_720p_boss-bind_none-flash-a.png", 3, 17 },
        { "43_720p_boss-bind_none-flash-b.png", 0, null }, { "43_720p_boss-bind_none-flash-b.png", 1, 24 },
        { "43_720p_boss-bind_none-flash-b.png", 2, 86 }, { "43_720p_boss-bind_none-flash-b.png", 3, 15 },
        { "44_720p_boss-bind_gone.png", 0, 22 }, { "44_720p_boss-bind_gone.png", 1, 83 }, { "44_720p_boss-bind_gone.png", 2, 13 },
        { "45_720p_boss-bind_gone-later.png", 0, 19 }, { "45_720p_boss-bind_gone-later.png", 1, 80 },
        { "45_720p_boss-bind_gone-later.png", 2, 9 },
    };

    [Theory]
    [MemberData(nameof(Numbers))]
    public void Reads_the_number_on_each_debuff_icon_in_the_row(string file, int index, int? expected)
    {
        var frame = GoldenFrames.Load(file);

        var read = new CountdownReader().Read(
            frame.Pixels.Span, frame.Stride, frame.Width, frame.Height, IconX + index * IconSize, IconY, IconSize, CountdownLayout.BottomLeft);

        Assert.Equal(expected is { } seconds ? TimeSpan.FromSeconds(seconds) : null, read);
    }

    [Fact]
    public void Follows_the_bind_down_through_the_flash_to_its_end()
    {
        var first = GoldenFrames.Load(Frames[0]);
        var icon = new byte[IconSize * IconSize * 4];
        for (var y = 0; y < IconSize; y++)
        {
            first.Pixels.Span.Slice((IconY + y) * first.Stride + IconX * 4, IconSize * 4).CopyTo(icon.AsSpan(y * IconSize * 4));
        }
        var boss = new BossHpBarDetector(1280, 720, 1);
        var bind = new BossBindDetector(boss, 1280, 720, 1, IconSize, IconSize, icon);
        var events = new RecordingPublisher();

        // Each picture was taken about two seconds apart: show each for a few frames at 15 fps.
        var t = 0.0;
        foreach (var file in Frames)
        {
            for (var i = 0; i < 8; i++, t += 1 / 15.0)
            {
                var frame = GoldenFrames.Load(file, TimeSpan.FromSeconds(t));
                boss.Process(frame, events);
                bind.Process(frame, events);
            }
        }

        var seen = events.Events.Where(e => e is BossBindAppeared or BossBindTimerRead or BossBindEnded).ToList();
        Assert.IsType<BossBindAppeared>(seen[0]);
        Assert.Equal([12, 10, 7, 5, 3], seen.OfType<BossBindTimerRead>().Select(r => (int)r.Remaining.TotalSeconds).ToArray());
        var ended = Assert.IsType<BossBindEnded>(seen[^1]);
        Assert.False(ended.BarLost);
        // The flash frames kept it showing: the end comes with the gone frame, not before.
        Assert.Single(seen.OfType<BossBindEnded>());
        Assert.True(ended.Timestamp >= TimeSpan.FromSeconds(7 * 8 / 15.0));
    }
}
