using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.BossBar;
using MapleOverlay.Vision.BuffBar;
using MapleOverlay.Vision.Tests.Quickslot;

namespace MapleOverlay.Vision.Tests.BossBar;

/// <summary>
/// The bind detector on synthetic frames: a golden screenshot with a boss bar (or none) and a made-up icon with a drawn
/// countdown pasted under the bar's left end. No real bind frame exists yet (see docs/briefs/boss-bind-detection.md), so
/// these check the wiring, the debouncing and the number reading, not where the game puts the icon.
/// </summary>
public class BossBindDetectorTests
{
    private const string Bar720 = "03_720p_boss-bar_buff-timers.png";
    private const string NoBar720 = "01_720p_quickslot-white-flash-R_no-boss-bar.png";
    private const string Bar1440 = "09_1440p_boss-bar_buff-timers.png";
    private const string NoBar1440 = "08_1440p_no-boss-bar_cooldowns_buff-timers.png";

    [Theory]
    [InlineData(Bar720, 1, 12)]
    [InlineData(Bar720, 1, 96)]
    [InlineData(Bar1440, 2, 12)]
    [InlineData(Bar1440, 2, 8)]
    public void Finds_the_icon_under_the_bar_and_reads_its_number(string file, int scale, int seconds)
    {
        var (detector, boss) = Detectors(file, scale);
        var events = new RecordingPublisher();

        for (var i = 0; i < 4; i++)
        {
            Run(boss, detector, WithIcon(file, scale, seconds, i * 0.1), events);
        }

        Assert.Equal(
            [
                new BossBindAppeared(TimeSpan.FromSeconds(0)),
                new BossBindTimerRead(TimeSpan.FromSeconds(seconds), TimeSpan.FromSeconds(0.1)),
            ],
            events.Events.Where(e => e is not BossFightStarted).ToList());
        Assert.True(detector.BindShowing);
    }

    [Fact]
    public void A_new_number_is_reported_once_and_the_icon_going_ends_the_bind()
    {
        var (detector, boss) = Detectors(Bar720, 1);
        var events = new RecordingPublisher();
        var t = 0.0;
        foreach (var seconds in new[] { 5, 4, 3 })
        {
            for (var i = 0; i < 5; i++, t += 0.1)
            {
                Run(boss, detector, WithIcon(Bar720, 1, seconds, t), events);
            }
        }
        for (var i = 0; i < 8; i++, t += 0.1)
        {
            Run(boss, detector, GoldenFrames.Load(Bar720, TimeSpan.FromSeconds(t)), events);
        }

        var bind = events.Events.Where(e => e is BossBindAppeared or BossBindTimerRead or BossBindEnded).ToList();
        Assert.Equal(
            [5, 4, 3],
            bind.OfType<BossBindTimerRead>().Select(r => (int)r.Remaining.TotalSeconds).ToArray());
        Assert.IsType<BossBindEnded>(bind[^1]);
        Assert.False(((BossBindEnded)bind[^1]).BarLost);
        Assert.False(detector.BindShowing);
    }

    [Theory]
    [InlineData(30, 8, true)]   // 8 frames at 30 fps is 0.27 s: inside the 0.4 s grace, still showing
    [InlineData(30, 14, false)] // 14 frames is 0.47 s: ended
    [InlineData(8, 2, true)]    // at 8 fps the grace is 3 frames (0.375 s)
    [InlineData(8, 4, false)]
    [InlineData(15, 5, true)]
    [InlineData(15, 7, false)]
    public void The_grace_before_an_icon_is_called_gone_is_the_same_time_at_any_read_rate(int fps, int goneFrames, bool stillShowing)
    {
        var frame = GoldenFrames.Load(Bar720);
        var boss = new BossHpBarDetector(frame.Width, frame.Height, 1);
        var (icon, size) = Icon(1, null);
        var bind = new BossBindDetector(boss, frame.Width, frame.Height, 1, size, size, icon, new ReadRate(fps));
        var events = new RecordingPublisher();
        var dt = 1.0 / fps;
        var t = 0.0;
        for (var i = 0; i < 2 * fps; i++, t += dt)
        {
            Run(boss, bind, WithIcon(Bar720, 1, 20, t), events);
        }
        Assert.True(bind.BindShowing);

        for (var i = 0; i < goneFrames; i++, t += dt)
        {
            Run(boss, bind, GoldenFrames.Load(Bar720, TimeSpan.FromSeconds(t)), events);
        }

        Assert.Equal(stillShowing, bind.BindShowing);
    }

    [Fact]
    public void Nothing_is_looked_for_without_a_boss_bar()
    {
        var (detector, boss) = Detectors(NoBar720, 1);
        var events = new RecordingPublisher();

        for (var i = 0; i < 10; i++)
        {
            Run(boss, detector, WithIcon(NoBar720, 1, 12, i * 0.1), events);
        }

        Assert.Empty(events.Events);
    }

    [Fact]
    public void A_short_gap_in_the_bar_keeps_the_bind_and_a_long_one_ends_it()
    {
        var (detector, boss) = Detectors(Bar720, 1);
        var events = new RecordingPublisher();
        var t = 0.0;
        for (var i = 0; i < 5; i++, t += 0.1)
        {
            Run(boss, detector, WithIcon(Bar720, 1, 20, t), events);
        }
        Assert.True(detector.BindShowing);

        // A second without the bar (a skill effect over it): the bind stays.
        for (var end = t + 1; t < end; t += 0.1)
        {
            Run(boss, detector, WithIcon(NoBar720, 1, 20, t), events);
        }
        Assert.True(detector.BindShowing);
        Assert.DoesNotContain(events.Events, e => e is BossBindEnded);

        // Three: the fight has moved on, and it isn't known that the bind ran out.
        for (var end = t + 2; t < end; t += 0.1)
        {
            Run(boss, detector, WithIcon(NoBar720, 1, 20, t), events);
        }
        var ended = Assert.Single(events.Events.OfType<BossBindEnded>());
        Assert.True(ended.BarLost);
        Assert.False(detector.BindShowing);
    }

    [Fact]
    public void The_search_box_stays_inside_the_game_and_under_the_bar_strip()
    {
        foreach (var (width, height, scale) in new[] { (1280, 720, 1.0), (1920, 1080, 1.0), (2560, 1440, 2.0), (1024, 768, 1.0) })
        {
            var box = BossBindDetector.SearchBox(width, height, scale);
            Assert.True(box.X >= 0 && box.Y == 0 && box.X + box.Width <= width && box.Height <= height, $"{width}x{height}: {box}");
            Assert.True(box.Height > BossBarFinderStrip(width, height, scale), $"{width}x{height}: {box}");
        }
    }

    private static int BossBarFinderStrip(int width, int height, double scale) => BossBindDetector.SearchBox(width, height, scale).Y
        + (int)Math.Ceiling(58 * scale);

    private static void Run(BossHpBarDetector boss, BossBindDetector bind, CapturedFrame frame, RecordingPublisher events)
    {
        boss.Process(frame, events);
        bind.Process(frame, events);
    }

    internal static (BossBindDetector Bind, BossHpBarDetector Boss) Detectors(string file, int scale)
    {
        var frame = GoldenFrames.Load(file);
        var boss = new BossHpBarDetector(frame.Width, frame.Height, scale);
        var (icon, size) = Icon(scale, null);
        return (new BossBindDetector(boss, frame.Width, frame.Height, scale, size, size, icon), boss);
    }

    /// <summary>A made-up debuff icon: a textured, blue-grey square (never yellow), with or without a drawn number.</summary>
    private static (byte[] Bgra, int Size) Icon(int scale, int? seconds)
    {
        var size = 32 * scale;
        var bgra = new byte[size * size * 4];
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var u = x / scale;
                var v = y / scale;
                var level = 40 + ((u * 37 + v * 91 + u * v * 13) % 120);
                var i = (y * size + x) * 4;
                bgra[i] = (byte)(level + 40);
                bgra[i + 1] = (byte)(level + 10);
                bgra[i + 2] = (byte)level;
                bgra[i + 3] = 255;
            }
        }
        if (seconds is { } number)
        {
            DrawNumber(bgra, size, scale, number.ToString());
        }
        return (bgra, size);
    }

    private static void DrawNumber(byte[] bgra, int size, int scale, string text)
    {
        var glyphs = text.Select(c => CountdownGlyphs.Debuff.Single(g => g.Character == c).Rows).ToArray();
        var x = 2; // the number starts at the icon's left edge, in its lower left corner
        foreach (var rows in glyphs)
        {
            for (var row = 0; row < rows.Length; row++)
            {
                for (var column = 0; column < rows[row].Length; column++)
                {
                    var cell = rows[row][column];
                    if (cell == '.')
                    {
                        continue;
                    }
                    var value = (cell - '0') / 9f;
                    for (var dy = 0; dy < scale; dy++)
                    {
                        for (var dx = 0; dx < scale; dx++)
                        {
                            var px = (x + column) * scale + dx;
                            var py = (22 + row) * scale + dy;
                            var i = (py * size + px) * 4;
                            bgra[i] = 12;
                            bgra[i + 1] = (byte)(12 + value * 223);
                            bgra[i + 2] = (byte)(12 + value * 238);
                        }
                    }
                }
            }
            x += rows[0].Length + 4;
        }
    }

    /// <summary>The golden frame with the icon (showing <paramref name="seconds"/>) pasted in the search box.</summary>
    internal static CapturedFrame WithIcon(string file, int scale, int seconds, double timestamp)
    {
        var source = GoldenFrames.Load(file);
        var pixels = source.Pixels.ToArray();
        var box = BossBindDetector.SearchBox(source.Width, source.Height, scale);
        var (icon, size) = Icon(scale, seconds);
        var left = box.X + 60 * scale;
        var top = 70 * scale;
        for (var y = 0; y < size; y++)
        {
            Buffer.BlockCopy(icon, y * size * 4, pixels, (top + y) * source.Stride + left * 4, size * 4);
        }
        return new CapturedFrame(source.Width, source.Height, source.Stride, pixels, TimeSpan.FromSeconds(timestamp));
    }
}
