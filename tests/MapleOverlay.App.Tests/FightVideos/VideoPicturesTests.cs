using MapleOverlay.App.FightVideos;
using MapleOverlay.Calibration;
using MapleOverlay.Capture.Video;

namespace MapleOverlay.App.Tests.FightVideos;

/// <summary>A video shown picture by picture: the right one at every moment, those near it at once, and playing.</summary>
public class VideoPicturesTests
{
    private static readonly PixelRect Spot = new(600, 300, 32, 32);

    private static TemplateImage Plain(byte level) => new(32, 32, [.. Enumerable.Repeat(level, 32 * 32 * 4)]);

    // Another grey from each of these seconds on.
    private static DrawnVideo Video(double jumpsShort = 0) =>
        new DrawnVideo(8) { JumpsShort = jumpsShort }.Put(0, Spot.X, Spot.Y, Plain(40)).Put(2, Spot.X, Spot.Y, Plain(100)).Put(6, Spot.X, Spot.Y, Plain(200));

    private static VideoPictures Open(IVideoSource video) => new(() => video, VideoSection.Whole, UiLayout.DefaultUi);

    private static async Task<int> LevelAt(VideoPictures pictures, double seconds)
    {
        var frame = await pictures.FrameAsync(TimeSpan.FromSeconds(seconds)).WaitAsync(TimeSpan.FromSeconds(30));
        Assert.InRange(seconds - frame!.Time.TotalSeconds, -0.0001, 0.02);
        return frame.Image.Crop(new PixelRect(Spot.X + 10, Spot.Y + 10, 1, 1)).Pixels.Span[1];
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1.5)]
    public async Task The_picture_of_every_moment_is_the_right_one(double jumpsShort)
    {
        using var pictures = Open(Video(jumpsShort));
        foreach (var (at, level) in new[] { (1.99, 40), (2.01, 100), (1.9, 40), (0, 40), (6.5, 200), (5.9, 100), (3, 100), (7.95, 200), (1, 40) })
        {
            Assert.InRange(await LevelAt(pictures, at), level - 2, level + 2);
        }
    }

    [Fact]
    public async Task Those_around_it_are_ready_and_known_by_their_place()
    {
        using var pictures = Open(Video());
        _ = await LevelAt(pictures, 4);
        var at = TimeSpan.FromSeconds(4);
        for (var tries = 0; tries < 1000 && (pictures.Beside(at - TimeSpan.FromSeconds(1.2), -1) is null || pictures.Beside(at + TimeSpan.FromSeconds(1.2), 1) is null); tries++)
        {
            await Task.Delay(10);
        }

        Assert.Equal(1.2, (at - pictures.Beside(at - TimeSpan.FromSeconds(1.2), 1)!.Value).TotalSeconds, 1);
        Assert.True(pictures.Beside(at, -1) < at);
        Assert.True(pictures.Beside(at, 1) > at);
        Assert.Null(pictures.Beside(TimeSpan.FromSeconds(7), 1));
    }

    [Fact]
    public async Task It_plays_at_its_own_pace_and_stops_where_it_was()
    {
        using var pictures = Open(Video());
        var shown = new List<TimeSpan>();
        pictures.Played += (at, _, _) =>
        {
            lock (shown)
            {
                shown.Add(at);
            }
        };
        pictures.Play(TimeSpan.FromSeconds(1));
        await Task.Delay(700);
        var stopped = await pictures.StopAsync().WaitAsync(TimeSpan.FromSeconds(30));

        Assert.InRange(stopped!.Value.TotalSeconds, 1, 1.9); // not ahead of the clock
        Assert.NotEmpty(shown);
        Assert.Equal(shown.Order(), shown);
        Assert.True(stopped >= shown[^1]);
        Assert.Equal(stopped, (await pictures.FrameAsync(stopped.Value))!.Time);
    }

    [Fact]
    public async Task Playing_to_the_end_is_told_and_the_file_is_let_go_of()
    {
        var video = Video();
        var pictures = Open(video);
        var ended = new TaskCompletionSource();
        pictures.Ended += ended.SetResult;
        pictures.Play(TimeSpan.FromSeconds(7.6));
        await ended.Task.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Null(await pictures.StopAsync());

        pictures.Dispose();
        for (var tries = 0; tries < 500 && !video.IsClosed; tries++)
        {
            await Task.Delay(10);
        }
        Assert.True(video.IsClosed);
    }

    [Fact]
    public async Task A_file_that_cannot_be_opened_says_why()
    {
        using var pictures = new VideoPictures(() => throw new VideoException("No decoder."), VideoSection.Whole, UiLayout.DefaultUi);

        Assert.Equal("No decoder.", (await Assert.ThrowsAsync<VideoException>(() => pictures.FrameAsync(TimeSpan.Zero))).Message);
        Assert.Equal("No decoder.", (await Assert.ThrowsAsync<VideoException>(() => pictures.FrameAsync(TimeSpan.Zero))).Message);
    }
}
