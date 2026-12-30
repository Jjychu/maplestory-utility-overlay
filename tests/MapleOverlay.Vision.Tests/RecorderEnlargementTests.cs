using MapleOverlay.Core;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.TestSupport;
using MapleOverlay.Vision.BattleAnalysis;
using MapleOverlay.Vision.BossBar;
using MapleOverlay.Vision.Tests.Quickslot;

namespace MapleOverlay.Vision.Tests;

/// <summary>A game played at 1366x768 that the recorder enlarged to the video's size.</summary>
public class RecorderEnlargementTests
{
    private const string Capture = "48_1440p-default_boss-bar_battle-analysis.png";
    private const int Width = 2560, Height = 1440;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_games_own_enlargement_is_left_to_the_detectors(bool filtered)
    {
        var drawn = Drawn();
        var frame = EnlargedUiTests.Enlarge(
            drawn, RecorderEnlargement.GameWidth, RecorderEnlargement.GameHeight, Width, Height, Height / 768.0, new ClientRect(0, 0, Width, Height), filtered);

        Assert.Null(Find(VideoFrames.Of(frame, noise: 3)));
    }

    [Fact]
    public void Finds_how_the_recorder_placed_the_picture()
    {
        var found = Find(Recorded(noise: 3));

        Assert.NotNull(found);
        Assert.Equal(RecorderPicture.Across, found.Columns.Scale, 0.0003);
        Assert.Equal(RecorderPicture.Left, found.Columns.Start, 0.15);
        Assert.Equal(RecorderPicture.Down, found.Rows.Scale, 0.0004);
        Assert.Equal(RecorderPicture.Top, found.Rows.Start, 0.15);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void The_boss_bar_its_number_and_the_panel_are_read(double noise)
    {
        var video = Recorded(noise);
        var recorder = Find(video)!;
        var events = new RecordingPublisher();
        var boss = new BossHpBarDetector(RecorderEnlargement.GameWidth, RecorderEnlargement.GameHeight, 1);
        var hp = new BossHpDetector(boss, RecorderEnlargement.GameWidth, RecorderEnlargement.GameHeight, 1);
        var panel = new BattleAnalysisDetector(RecorderEnlargement.GameWidth, RecorderEnlargement.GameHeight, 1);

        foreach (var at in new[] { 1.0, 2.0 })
        {
            var frame = recorder.Restore(new CapturedFrame(Width, Height, video.Stride, video.Pixels, TimeSpan.FromSeconds(at), luma: video.Luma), null);
            boss.Process(frame, events);
            hp.Process(frame, events);
            panel.Process(frame, events);
        }

        Assert.Equal(BossBarCue.RightEnd, boss.LastSighting?.Cue);
        Assert.Equal([92.2, 92.2], events.Events.OfType<BossHpRead>().Select(e => e.Percent));
        var read = Assert.Single(events.Events.OfType<BattleAnalysisRead>());
        Assert.Equal((785_536_421_561_000, TimeSpan.FromSeconds(61)), (read.TotalDamage, read.Duration));
    }

    [Fact]
    public void As_if_the_game_had_enlarged_it_nothing_is_read()
    {
        var video = Recorded(noise: 0);
        var events = new RecordingPublisher();
        var boss = new BossHpBarDetector(Width, Height, Height / 768.0);
        var hp = new BossHpDetector(boss, Width, Height, Height / 768.0);

        boss.Process(video, events);
        hp.Process(video, events);

        Assert.NotNull(boss.LastSighting);
        Assert.Empty(events.Events.OfType<BossHpRead>());
    }

    [Fact]
    public void Only_the_parts_asked_for_are_given_back()
    {
        var video = Recorded(noise: 0);
        var recorder = Find(video)!;
        IReadOnlyList<ClientRect> parts = [new(300, 30, 40, 20), new(700, 500, 30, 30)];
        var all = recorder.Restore(video, null).Pixels.ToArray();
        var other = Find(video)!;

        var some = other.Restore(video, parts);

        Assert.Same(parts, some.ReadRegions);
        Assert.True(some.IsVideo);
        foreach (var part in parts)
        {
            for (var y = part.Y; y < part.Bottom; y++)
            {
                var at = ((y * some.Width) + part.X) * 4;
                Assert.True(some.Pixels.Span.Slice(at, part.Width * 4).SequenceEqual(all.AsSpan(at, part.Width * 4)));
            }
        }
        Assert.Equal(0, some.Pixels.Span[((400 * some.Width) + 400) * 4 + 3]);
    }

    [Fact]
    public void Plain_pictures_and_other_sizes_tell_nothing()
    {
        Assert.Null(RecorderEnlargement.Find([new byte[Width * Height]], Width, Height));
        Assert.Null(RecorderEnlargement.Find([], Width, Height));
        Assert.False(RecorderEnlargement.IsPossible(1366, 768));
        Assert.False(RecorderEnlargement.IsPossible(1920, 1200));
        Assert.True(RecorderEnlargement.IsPossible(1920, 1080));
    }

    private static RecorderEnlargement? Find(CapturedFrame video) => RecorderEnlargement.Find([video.Luma.ToArray()], Width, Height);

    // The capture's own picture of 1366x768. Most of its scene is blanked out, so something is drawn there: detail tells the scale.
    private static byte[] Drawn()
    {
        var capture = GoldenFrames.Load(Capture);
        var ui = new EnlargedUi(capture.Width, capture.Height, capture.Height / 768.0);
        var drawn = ui.Restore(capture, new ClientRect(0, 0, ui.Width, ui.Height)).Pixels.ToArray();
        var random = new Random(1);
        foreach (var y in Enumerable.Range(150, 230).Concat(Enumerable.Range(560, 200)))
        {
            for (var x = 0; x < ui.Width; x++)
            {
                drawn.AsSpan(((y * ui.Width) + x) * 4, 3).Fill((byte)random.Next(60, 200));
            }
        }
        return drawn;
    }

    private static CapturedFrame Recorded(double noise)
    {
        var pixels = RecorderPicture.Enlarge(Drawn(), RecorderEnlargement.GameWidth, RecorderEnlargement.GameHeight, Width, Height);
        return VideoFrames.Of(new CapturedFrame(Width, Height, Width * 4, pixels, TimeSpan.Zero), noise);
    }
}
