using MapleOverlay.Core;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.BattleAnalysis;
using MapleOverlay.Vision.BossBar;
using MapleOverlay.Vision.Tests.Quickslot;

namespace MapleOverlay.Vision.Tests;

/// <summary>Undoing the game's own enlargement, and what is read from the result.</summary>
public class EnlargedUiTests
{
    public static TheoryData<string, double, long, int> Captures => new()
    {
        { "46_1080p-default_boss-bar_battle-analysis.png", 79.0, 22_698_521_577_000, 29 },
        { "47_1920x1200-default_boss-bar_battle-analysis.png", 93.2, 689_246_474_151_000, 53 },
        { "48_1440p-default_boss-bar_battle-analysis.png", 92.2, 785_536_421_561_000, 61 },
        { "49_1080p-default-filtered_boss-bar_battle-analysis.png", 69.7, 776_423_317_530_000, 61 },
        { "50_1920x1200-default-filtered_boss-bar_battle-analysis.png", 60.4, 1_010_588_674_785_000, 109 },
        { "51_1440p-default-filtered_boss-bar_battle-analysis.png", 62.3, 963_223_400_236_000, 105 },
    };

    [Theory]
    [InlineData(1920, 1080, 1366, false)]
    [InlineData(1920, 1200, 1228, false)]
    [InlineData(2560, 1440, 1366, false)]
    [InlineData(3840, 2160, 1366, false)]
    [InlineData(1920, 1080, 1366, true)]
    [InlineData(1920, 1200, 1228, true)]
    [InlineData(2560, 1440, 1366, true)]
    [InlineData(3840, 2160, 1366, true)]
    public void Gives_back_the_drawn_pixels(int width, int height, int drawnWidth, bool filtered)
    {
        var scale = height / 768.0;
        var ui = new EnlargedUi(width, height, scale);
        Assert.Equal((drawnWidth, 768), (ui.Width, ui.Height));
        var drawn = new byte[ui.Width * ui.Height * 4];
        new Random(1).NextBytes(drawn);

        // In the middle, and by the top edge.
        foreach (var part in new[] { new ClientRect(600, 300, 90, 40), new ClientRect(500, 0, 60, 30) })
        {
            var restored = ui.Restore(Enlarge(drawn, ui.Width, ui.Height, width, height, scale, ui.Needed(part), filtered), part).Pixels.Span;

            Assert.Equal(filtered, ui.IsFiltered);

            for (var y = part.Y; y < part.Y + part.Height; y++)
            {
                for (var x = part.X; x < part.X + part.Width; x++)
                {
                    var i = ((y * ui.Width) + x) * 4;
                    for (var channel = 0; channel < 3; channel++)
                    {
                        Assert.InRange(restored[i + channel] - drawn[i + channel], -6, 6); // each step was rounded
                    }
                }
            }
        }
    }

    [Fact]
    public void Follows_the_filter_being_turned_on_and_off_and_keeps_to_it_on_an_even_picture()
    {
        var ui = new EnlargedUi(1920, 1080, 1.40625);
        var part = new ClientRect(600, 300, 90, 40);
        var drawn = new byte[ui.Width * ui.Height * 4];
        var even = new byte[drawn.Length];
        new Random(1).NextBytes(drawn);
        even.AsSpan().Fill(90);

        foreach (var (picture, filtered, expected) in new[] { (drawn, true, true), (even, true, true), (drawn, false, false), (even, false, false), (drawn, true, true) })
        {
            ui.Restore(Enlarge(picture, ui.Width, ui.Height, 1920, 1080, 1.40625, ui.Needed(part), filtered), part);

            Assert.Equal(expected, ui.IsFiltered);
        }
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(1.40625, true)]
    [InlineData(2, false)]
    public void Is_only_needed_where_the_game_blends(double scale, bool expected) => Assert.Equal(expected, EnlargedUi.IsNeeded(scale));

    [Theory]
    [MemberData(nameof(Captures))]
    public void The_boss_bar_its_number_and_the_panel_are_read_on_real_captures(string file, double percent, long total, int seconds) =>
        ReadsAll(GoldenFrames.Load(file), percent, total, seconds);

    [Theory]
    [MemberData(nameof(Captures))]
    public void And_in_a_video(string file, double percent, long total, int seconds)
    {
        foreach (var bt601 in new[] { false, true })
        {
            ReadsAll(VideoFrames.Of(GoldenFrames.Load(file), noise: 3, bt601), percent, total, seconds);
        }
    }

    [Fact]
    public void The_box_of_the_boss_bar_is_where_it_is_on_the_frame()
    {
        var frame = GoldenFrames.Load("48_1440p-default_boss-bar_battle-analysis.png");
        var boss = new BossHpBarDetector(frame.Width, frame.Height, 1.875);

        boss.Process(frame, new RecordingPublisher());

        var box = boss.LastSighting!.Value.Box;
        Assert.Equal(BossBarCue.RightEnd, boss.LastSighting.Value.Cue);
        Assert.InRange(box.X + box.Width, 1990, 2030);
        Assert.True(ReadRegions.Covers(boss.RegionsOfInterest!, box));
    }

    private static void ReadsAll(CapturedFrame frame, double percent, long total, int seconds)
    {
        var scale = frame.Height / 768.0;
        var events = new RecordingPublisher();
        var boss = new BossHpBarDetector(frame.Width, frame.Height, scale);
        var hp = new BossHpDetector(boss, frame.Width, frame.Height, scale);
        var panel = new BattleAnalysisDetector(frame.Width, frame.Height, scale);

        // The second look reads only the panel's own part. In a video a reading counts when it is seen twice.
        foreach (var at in new[] { 1.0, 2.0 })
        {
            var now = new CapturedFrame(frame.Width, frame.Height, frame.Stride, frame.Pixels, TimeSpan.FromSeconds(at), luma: frame.Luma);
            boss.Process(now, events);
            hp.Process(now, events);
            var look = panel.RegionsOfInterest is { } regions ? OnlyIn(now, regions) : now;
            panel.Process(look, events);
        }

        Assert.Equal(BossBarCue.RightEnd, boss.LastSighting?.Cue);
        Assert.All(events.Events.OfType<BossHpRead>(), e => Assert.Equal(percent, e.Percent));
        Assert.All(events.Events.OfType<BattleAnalysisRead>(), e => Assert.Equal((total, TimeSpan.FromSeconds(seconds)), (e.TotalDamage, e.Duration)));
        Assert.Equal(2, events.Events.OfType<BossHpRead>().Count());
        Assert.Equal(frame.IsVideo ? 1 : 2, events.Events.OfType<BattleAnalysisRead>().Count());
    }

    // Grey wherever it wasn't read: nothing outside the regions may be looked at.
    private static CapturedFrame OnlyIn(CapturedFrame frame, IReadOnlyList<ClientRect> regions)
    {
        var pixels = new byte[frame.Pixels.Length];
        pixels.AsSpan().Fill(128);
        var luma = new byte[frame.Luma.Length];
        luma.AsSpan().Fill(128);
        foreach (var region in regions)
        {
            for (var y = region.Y; y < region.Y + region.Height; y++)
            {
                var from = (y * frame.Stride) + (region.X * 4);
                frame.Pixels.Span.Slice(from, region.Width * 4).CopyTo(pixels.AsSpan(from));
                if (frame.IsVideo)
                {
                    frame.Luma.Span.Slice((y * frame.Width) + region.X, region.Width).CopyTo(luma.AsSpan((y * frame.Width) + region.X));
                }
            }
        }
        return new CapturedFrame(frame.Width, frame.Height, frame.Stride, pixels, frame.Timestamp, regions, luma);
    }

    // As the game does it: bilinear, about the centre; with the filter only in a strip one frame pixel wide.
    internal static CapturedFrame Enlarge(byte[] drawn, int drawnWidth, int drawnHeight, int width, int height, double scale, ClientRect part, bool filtered)
    {
        var pixels = new byte[width * height * 4];
        for (var y = part.Y; y < part.Y + part.Height; y++)
        {
            var (top, down) = At(y, height, drawnHeight);
            for (var x = part.X; x < part.X + part.Width; x++)
            {
                var (left, across) = At(x, width, drawnWidth);
                for (var channel = 0; channel < 4; channel++)
                {
                    double Level(int dx, int dy) =>
                        drawn[(((Math.Min(top + dy, drawnHeight - 1) * drawnWidth) + Math.Min(left + dx, drawnWidth - 1)) * 4) + channel];
                    var level = ((Level(0, 0) * (1 - across)) + (Level(1, 0) * across)) * (1 - down)
                        + (((Level(0, 1) * (1 - across)) + (Level(1, 1) * across)) * down);
                    pixels[(((y * width) + x) * 4) + channel] = (byte)Math.Round(level);
                }
            }
        }
        return new CapturedFrame(width, height, width * 4, pixels, TimeSpan.Zero);

        (int First, double Share) At(int pixel, int size, int drawnSize)
        {
            var at = Math.Clamp((pixel + 0.5 - (size / 2.0)) / scale + (drawnSize / 2.0) - 0.5, 0, drawnSize - 1);
            var share = at - (int)at;
            return ((int)at, filtered ? Math.Clamp(((share - 0.5) * scale) + 0.5, 0, 1) : share);
        }
    }
}
