using MapleOverlay.Core;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.BossBar;
using MapleOverlay.Vision.Tests.Quickslot;

namespace MapleOverlay.Vision.Tests.BossBar;

public class BossHpDetectorTests
{
    private const string Hp997 = "03_720p_boss-bar_buff-timers.png";
    private const string Hp942 = "41_720p_boss-bind_3.png";
    private const string Hp941 = "42_720p_boss-bind_none-flash-a.png";
    private const string NoBoss = "10_720p_quickslots-at-rest_favorites-no-fatal.png";

    [Theory]
    [MemberData(nameof(BossHpReaderTests.Shown), MemberType = typeof(BossHpReaderTests))]
    public void Publishes_the_number_on_the_real_screenshots(string file, int scale, int tenths)
    {
        var frame = GoldenFrames.Load(file, TimeSpan.FromSeconds(3));
        var rig = new Rig(frame.Width, frame.Height, scale);

        rig.Show(frame);

        Assert.Equal([new BossHpRead(tenths / 10.0, TimeSpan.FromSeconds(3))], rig.Reads);
    }

    [Theory]
    [MemberData(nameof(BossHpBarDetectorTests.FramesWithoutABossBar), MemberType = typeof(BossHpBarDetectorTests))]
    public void Publishes_nothing_where_there_is_no_boss_bar(string file, double scale)
    {
        var frame = GoldenFrames.Load(file);
        var rig = new Rig(frame.Width, frame.Height, (int)scale);

        rig.Show(frame);

        Assert.Empty(rig.Reads);
        Assert.Equal(0, rig.Hp.Looks);
    }

    [Fact]
    public void Does_not_look_while_the_boss_bar_is_not_seen()
    {
        // The number alone, without a bar: readable, but not looked at.
        var frame = BossHpReaderTests.Draw("97.6%");
        var rig = new Rig(1280, 720, 1);

        rig.Show(frame);

        Assert.Equal(0, rig.Hp.Looks);
        Assert.Empty(rig.Reads);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(7)]
    [InlineData(10)]
    [InlineData(15)]
    [InlineData(30)]
    [InlineData(60)]
    public void An_unchanged_number_comes_at_least_once_a_second_from_at_most_four_looks(int fps)
    {
        var rig = new Rig(1280, 720, 1);

        for (var i = 0; i <= 10 * fps; i++)
        {
            rig.Show(GoldenFrames.Load(Hp997, TimeSpan.FromSeconds((double)i / fps)));
        }

        Assert.InRange(rig.Hp.Looks, 20, 41);
        Assert.Equal(TimeSpan.Zero, rig.Reads[0].Timestamp);
        Assert.All(rig.Reads, r => Assert.Equal(99.7, r.Percent));
        Assert.All(rig.Reads.Zip(rig.Reads.Skip(1)), p => Assert.InRange((p.Second.Timestamp - p.First.Timestamp).TotalSeconds, 0.6, 1.0));
        Assert.True(rig.Reads[^1].Timestamp >= TimeSpan.FromSeconds(9));
    }

    [Fact]
    public void A_changed_number_is_published_at_the_next_look()
    {
        var rig = new Rig(1280, 720, 1);

        rig.Show(GoldenFrames.Load(Hp942, TimeSpan.Zero));
        rig.Show(GoldenFrames.Load(Hp941, TimeSpan.FromSeconds(0.1))); // too early to look
        rig.Show(GoldenFrames.Load(Hp941, TimeSpan.FromSeconds(0.25)));
        rig.Show(GoldenFrames.Load(Hp941, TimeSpan.FromSeconds(0.5))); // unchanged

        Assert.Equal([new BossHpRead(94.2, TimeSpan.Zero), new BossHpRead(94.1, TimeSpan.FromSeconds(0.25))], rig.Reads);
    }

    [Fact]
    public void An_unreadable_number_is_told_about_once_a_second_and_the_next_readable_one_is_published()
    {
        var rig = new Rig(1280, 720, 1);
        var covered = GoldenFrames.Load(Hp942).Pixels.ToArray();
        covered.AsSpan(45 * 1280 * 4 + (640 - 390) * 4, 40).Fill(30); // a dark bit over a digit; the bar still shows

        rig.Show(GoldenFrames.Load(Hp942, TimeSpan.Zero));
        for (var t = 0.3; t < 3; t += 0.3)
        {
            rig.Show(new CapturedFrame(1280, 720, 1280 * 4, covered, TimeSpan.FromSeconds(t)));
        }
        Assert.NotNull(rig.Boss.LastSighting);
        Assert.Single(rig.Reads);
        // From 0.6 s on, once the bar counts as a fight.
        var covers = rig.Events.Events.OfType<BossHpUnreadable>().Select(e => e.Timestamp.TotalSeconds).ToList();
        Assert.InRange(covers.Count, 3, 5);
        Assert.InRange(covers[0], 0.5, 1);

        rig.Show(GoldenFrames.Load(Hp942, TimeSpan.FromSeconds(3.3)));
        Assert.Equal(2, rig.Reads.Count);
    }

    [Fact]
    public void A_bar_that_comes_back_is_read_at_once()
    {
        var rig = new Rig(1280, 720, 1);

        rig.Show(GoldenFrames.Load(Hp942, TimeSpan.Zero));
        rig.Show(GoldenFrames.Load(NoBoss, TimeSpan.FromSeconds(1)));
        rig.Show(GoldenFrames.Load(Hp942, TimeSpan.FromSeconds(1.05)));

        Assert.Equal([TimeSpan.Zero, TimeSpan.FromSeconds(1.05)], rig.Reads.Select(r => r.Timestamp));
    }

    [Theory]
    [MemberData(nameof(BossHpReaderTests.Shown), MemberType = typeof(BossHpReaderTests))]
    public void Reads_only_its_region(string file, int scale, int tenths)
    {
        var frame = GoldenFrames.Load(file);
        Assert.Equal(tenths / 10.0, Assert.Single(CroppedToRegion(frame, scale).Reads).Percent);
    }

    // As above at 100%: 100.0% starts left of the box.
    [Theory]
    [InlineData("100.0%", 1)]
    [InlineData("100.0%", 2)]
    [InlineData("100%", 1)]
    public void Reads_only_its_region_at_100(string text, int scale)
    {
        Assert.Equal(100.0, Assert.Single(CroppedToRegion(BossHpReaderTests.Draw(text, scale), scale).Reads).Percent);
    }

    [Theory]
    [InlineData(1280, 720, 1)]
    [InlineData(2560, 1440, 2)]
    public void The_region_is_the_box_and_room_for_100(int width, int height, int scale)
    {
        var rig = new Rig(width, height, scale);

        Assert.Equal([new ClientRect(width / 2 - 401 * scale, 39 * scale, 36 * scale, 13 * scale)], rig.Hp.RegionsOfInterest);
        Assert.Same(rig.Hp.RegionsOfInterest, rig.Hp.RegionsOfInterest);
    }

    [Fact]
    public void A_game_area_too_small_for_the_box_asks_for_nothing()
    {
        Assert.Empty(new Rig(700, 500, 1).Hp.RegionsOfInterest!);
    }

    [Fact]
    public void Looking_allocates_nothing()
    {
        var rig = new Rig(1280, 720, 1);
        var frames = Enumerable.Range(0, 100).Select(i => GoldenFrames.Load(Hp997, TimeSpan.FromSeconds(i * 0.25))).ToArray();
        rig.Boss.Process(frames[0], new RecordingPublisher());
        var nowhere = new Nowhere();
        rig.Hp.Process(frames[0], nowhere);

        var before = GC.GetAllocatedBytesForCurrentThread();
        foreach (var frame in frames)
        {
            rig.Hp.Process(frame, nowhere);
        }
        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;

        // Only the events: one every third look, about 32 bytes each.
        Assert.InRange(bytes, 0, 100 / 3 * 48 + 48);
    }

    // The boss detector sees a real bar; this detector sees only its own region, and noise elsewhere.
    private static Rig CroppedToRegion(CapturedFrame frame, int scale)
    {
        var rig = new Rig(frame.Width, frame.Height, scale);
        rig.Boss.Process(GoldenFrames.Load(scale == 2 ? "09_1440p_boss-bar_buff-timers.png" : frame.Width == 1920 ? "30_1080p-ideal_boss-bar-red-99pct.png" : Hp997), rig.Events);
        var pixels = new byte[frame.Pixels.Length];
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = (byte)(i * 2654435761u >> 13);
        }
        var region = Assert.Single(rig.Hp.RegionsOfInterest!);
        for (var y = region.Y; y < region.Bottom; y++)
        {
            var o = y * frame.Stride + region.X * 4;
            frame.Pixels.Span.Slice(o, region.Width * 4).CopyTo(pixels.AsSpan(o));
        }
        rig.Hp.Process(new CapturedFrame(frame.Width, frame.Height, frame.Stride, pixels, frame.Timestamp, rig.Hp.RegionsOfInterest), rig.Events);
        return rig;
    }

    /// <summary>The boss bar detector and the HP detector after it, as the app runs them.</summary>
    private sealed class Rig(int width, int height, int scale)
    {
        private BossHpDetector? _hp;

        public BossHpBarDetector Boss { get; } = new(width, height, scale);

        public BossHpDetector Hp => _hp ??= new BossHpDetector(Boss, width, height, scale);

        public RecordingPublisher Events { get; } = new();

        public List<BossHpRead> Reads => Events.Events.OfType<BossHpRead>().ToList();

        public void Show(CapturedFrame frame)
        {
            Boss.Process(frame, Events);
            Hp.Process(frame, Events);
        }
    }

    private sealed class Nowhere : IEventPublisher
    {
        public void Publish(IOverlayEvent evt)
        {
        }
    }
}
