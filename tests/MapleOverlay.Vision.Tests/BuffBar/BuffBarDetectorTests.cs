using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.BuffBar;

namespace MapleOverlay.Vision.Tests.BuffBar;

/// <summary>The buff bar detector on small synthetic frames: a noise-pattern icon on a noise background.</summary>
public class BuffBarDetectorTests
{
    private const int ClientWidth = 320;
    private const int ClientHeight = 200;
    private const int IconSize = 32;
    private static readonly BuffSearchRegion Bar = new(100, 0, 220, 80);
    private static readonly BuffSearchRegion Favorites = new(10, 120, 120, 60);
    private static readonly string[] BothRegions = [KnownRegions.BuffBar, KnownRegions.BuffFavorites];

    private readonly byte[] _icon = Noise(IconSize, IconSize, seed: 1);

    [Fact]
    public void An_absent_buff_is_searched_for_on_every_nth_frame_and_found_within_that_many_frames()
    {
        var detector = Detector(options: new BuffBarDetectorOptions { AbsentSearchEveryFrames = 3 });
        var events = new RecordingPublisher();

        for (var frame = 1; frame <= 3 && events.Events.Count == 0; frame++)
        {
            detector.Process(FrameWithIcon(173, 37, frame), events);
            Assert.Single(detector.LastMatches); // also on the frames it isn't searched
        }

        var appeared = Assert.IsType<BuffAppeared>(Assert.Single(events.Events));
        Assert.Equal("buff", appeared.BuffId);
    }

    [Fact]
    public void A_buff_that_is_showing_is_followed_and_missed_on_every_frame_whatever_the_search_interval()
    {
        var detector = Detector(options: new BuffBarDetectorOptions { AbsentSearchEveryFrames = 5 });
        var events = new RecordingPublisher();
        for (var frame = 0; frame < 5; frame++)
        {
            detector.Process(FrameWithIcon(173, 37, frame), events);
        }
        Assert.IsType<BuffAppeared>(Assert.Single(events.Events));

        detector.Process(FrameWithoutIcon(10), events);
        detector.Process(FrameWithoutIcon(11), events);
        Assert.Single(events.Events); // not yet: it takes FramesToDisappear missed frames, as always
        detector.Process(FrameWithoutIcon(12), events);

        Assert.IsType<BuffDisappeared>(events.Events[^1]);
        Assert.Equal(2, events.Events.Count);
    }

    [Fact]
    public void An_icon_showing_for_90_s_is_told_once_with_a_picture_of_what_matched()
    {
        var detector = Detector(options: new BuffBarDetectorOptions { Pictured = id => id == "buff" });
        var events = new RecordingPublisher();
        foreach (var second in new[] { 0, 1, 2, 3, 4, 89 })
        {
            detector.Process(FrameWithIcon(173, 37, second), events);
        }
        Assert.DoesNotContain(events.Events.OfType<BuffIconPictured>(), p => p.Moment == BuffPictureMoment.HeldLong);

        detector.Process(FrameWithIcon(173, 37, 91), events);
        detector.Process(FrameWithIcon(173, 37, 200), events);

        var told = Assert.Single(events.Events.OfType<BuffIconPictured>(), p => p.Moment == BuffPictureMoment.HeldLong);
        Assert.Equal("buff", told.BuffId);
        Assert.InRange(told.Picture.Width, IconSize, 2 * IconSize);
        Assert.Equal(told.Picture.Width * told.Picture.Height * 4, told.Picture.Bgra.Length);
    }

    [Fact]
    public void An_icon_can_be_searched_for_more_often_than_the_others()
    {
        var detector = Detector(
            templates: [Template("urgent", BothRegions), Template("other", BothRegions)],
            options: new BuffBarDetectorOptions
            {
                AbsentSearchEveryFrames = 6,
                AbsentSearchEveryFramesById = new Dictionary<string, int> { ["urgent"] = 2 },
            });
        var events = new RecordingPublisher();
        var appearedOn = new Dictionary<string, int>();

        for (var frame = 1; frame <= 6; frame++)
        {
            detector.Process(FrameWithIcon(173, 37, frame), events);
            foreach (var appeared in events.Events.OfType<BuffAppeared>())
            {
                appearedOn.TryAdd(appeared.BuffId, frame);
            }
        }

        Assert.InRange(appearedOn["urgent"], 1, 2);
        Assert.InRange(appearedOn["other"], 3, 6);
    }

    [Fact]
    public void The_search_interval_must_be_positive()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => Detector(options: new BuffBarDetectorOptions { AbsentSearchEveryFrames = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => Detector(options: new BuffBarDetectorOptions { AbsentSearchEveryFramesById = new Dictionary<string, int> { ["buff"] = 0 } }));
    }

    [Fact]
    public void Declares_the_buff_bar_and_an_optional_favorites_region()
    {
        var requirements = Detector().CalibrationRequirements;

        Assert.Equal(
            [new RegionRequirement(KnownRegions.BuffBar, "Buff Bar"), new RegionRequirement(KnownRegions.BuffFavorites, "Buff Favorites", true)],
            requirements.Regions);
        Assert.Empty(requirements.Icons);
        Assert.Equal("buff-bar", Detector().Id);
    }

    [Theory]
    [InlineData(100, 0)]
    [InlineData(173, 37)]
    [InlineData(288, 48)] // Touching the bottom-right corner of the bar.
    [InlineData(31, 141)] // In favorites.
    public void Finds_the_icon_anywhere_in_a_region(int x, int y)
    {
        var detector = Detector();
        var events = new RecordingPublisher();

        detector.Process(FrameWithIcon(x, y, 3.0), events);

        Assert.Equal([new BuffAppeared("buff", TimeSpan.FromSeconds(3))], events.Events);
        var match = Assert.Single(detector.LastMatches);
        Assert.Equal((x, y), (match.X, match.Y));
        Assert.True(match.Score > 0.99f);
    }

    [Fact]
    public void Ignores_the_icon_outside_the_searched_regions()
    {
        var detector = Detector();
        var events = new RecordingPublisher();

        detector.Process(FrameWithIcon(10, 10), events);

        Assert.Empty(events.Events);
    }

    [Fact]
    public void Searches_only_the_regions_the_template_lists()
    {
        var detector = Detector(templates: [Template("buff", [KnownRegions.BuffBar])]);
        var events = new RecordingPublisher();

        detector.Process(FrameWithIcon(31, 141), events);

        Assert.Empty(events.Events);
    }

    [Fact]
    public void Templates_for_other_regions_are_not_searched()
    {
        var detector = Detector(templates: [Template("buff", BothRegions), Template("skill", [KnownRegions.Quickslots])]);

        Assert.Equal(["buff"], detector.BuffIds);
    }

    [Fact]
    public void Follows_the_icon_when_it_moves_without_new_events()
    {
        var detector = Detector();
        var events = new RecordingPublisher();

        detector.Process(FrameWithIcon(120, 10, 0), events);
        detector.Process(FrameWithIcon(120, 10, 1), events);
        detector.Process(FrameWithIcon(200, 40, 2), events); // Other buffs shifted the bar.
        detector.Process(FrameWithIcon(40, 130, 3), events); // Pinned to favorites.

        Assert.Equal([new BuffAppeared("buff", TimeSpan.Zero)], events.Events);
        Assert.Equal((40, 130, KnownRegions.BuffFavorites), (detector.LastMatches[0].X, detector.LastMatches[0].Y, detector.LastMatches[0].RegionId));
    }

    [Fact]
    public void Debounces_disappearing_by_frame_count()
    {
        var detector = Detector(options: new BuffBarDetectorOptions { FramesToDisappear = 2 });
        var events = new RecordingPublisher();

        detector.Process(FrameWithIcon(150, 20, 0), events);
        detector.Process(FrameWithoutIcon(1), events);
        detector.Process(FrameWithIcon(150, 20, 2), events);
        detector.Process(FrameWithoutIcon(3), events);
        detector.Process(FrameWithoutIcon(4), events);
        detector.Process(FrameWithoutIcon(5), events);

        Assert.Equal(
            [new BuffAppeared("buff", TimeSpan.Zero), new BuffDisappeared("buff", TimeSpan.FromSeconds(3))],
            events.Events);
        Assert.False(detector.LastMatches[0].Present);
    }

    [Fact]
    public void Can_require_several_frames_to_appear_and_stamps_the_first()
    {
        var detector = Detector(options: new BuffBarDetectorOptions { FramesToAppear = 2 });
        var events = new RecordingPublisher();

        detector.Process(FrameWithIcon(150, 20, 0), events);
        detector.Process(FrameWithoutIcon(1), events);
        detector.Process(FrameWithIcon(150, 20, 2), events);
        Assert.Empty(events.Events);
        detector.Process(FrameWithIcon(150, 20, 3), events);

        Assert.Equal([new BuffAppeared("buff", TimeSpan.FromSeconds(2))], events.Events);
    }

    [Fact]
    public void Each_buff_is_tracked_separately()
    {
        var other = Noise(IconSize, IconSize, seed: 2);
        var detector = Detector(templates: [Template("buff", BothRegions), Template("other", BothRegions, other)]);
        var events = new RecordingPublisher();

        var frame = Background();
        Paint(frame, _icon, 110, 10);
        Paint(frame, other, 200, 30);
        detector.Process(Frame(frame, 0), events);

        Assert.Equal(
            [new BuffAppeared("buff", TimeSpan.Zero), new BuffAppeared("other", TimeSpan.Zero)],
            events.Events);
    }

    [Fact]
    public void Brightness_changes_do_not_matter()
    {
        var detector = Detector();
        var events = new RecordingPublisher();
        var frame = FrameWithIconPixels(150, 20);
        for (var i = 0; i < frame.Length; i++)
        {
            if (i % 4 != 3)
            {
                frame[i] = (byte)(frame[i] / 2 + 20);
            }
        }

        detector.Process(Frame(frame, 0), events);

        Assert.Single(events.Events);
    }

    [Fact]
    public void Frames_of_another_size_are_skipped()
    {
        var detector = Detector();
        var events = new RecordingPublisher();

        detector.Process(FrameWithIcon(150, 20, 0), events);
        detector.Process(new CapturedFrame(640, 400, 640 * 4, new byte[640 * 400 * 4], TimeSpan.FromSeconds(1)), events);
        detector.Process(new CapturedFrame(640, 400, 640 * 4, new byte[640 * 400 * 4], TimeSpan.FromSeconds(2)), events);
        detector.Process(new CapturedFrame(640, 400, 640 * 4, new byte[640 * 400 * 4], TimeSpan.FromSeconds(3)), events);

        Assert.Equal([new BuffAppeared("buff", TimeSpan.Zero)], events.Events);
    }

    [Fact]
    public void A_flat_frame_matches_nothing()
    {
        var detector = Detector();
        var events = new RecordingPublisher();

        detector.Process(new CapturedFrame(ClientWidth, ClientHeight, ClientWidth * 4, new byte[ClientWidth * ClientHeight * 4], TimeSpan.Zero), events);

        Assert.Empty(events.Events);
        Assert.Equal(0f, detector.LastMatches[0].Score);
    }

    [Fact]
    public void Reads_frames_with_padded_rows()
    {
        var detector = Detector();
        var events = new RecordingPublisher();
        var tight = FrameWithIconPixels(150, 20);
        var stride = ClientWidth * 4 + 64;
        var padded = new byte[stride * ClientHeight];
        for (var y = 0; y < ClientHeight; y++)
        {
            tight.AsSpan(y * ClientWidth * 4, ClientWidth * 4).CopyTo(padded.AsSpan(y * stride));
        }

        detector.Process(new CapturedFrame(ClientWidth, ClientHeight, stride, padded, TimeSpan.Zero), events);

        Assert.Single(events.Events);
        Assert.Equal((150, 20), (detector.LastMatches[0].X, detector.LastMatches[0].Y));
    }

    [Fact]
    public void Template_from_padded_rows_equals_the_tight_one()
    {
        var stride = IconSize * 4 + 8;
        var padded = new byte[stride * IconSize];
        for (var y = 0; y < IconSize; y++)
        {
            _icon.AsSpan(y * IconSize * 4, IconSize * 4).CopyTo(padded.AsSpan(y * stride));
        }
        var detector = Detector(templates: [BuffIconTemplate.FromBgra("buff", BothRegions, IconSize, IconSize, padded, stride)]);
        var events = new RecordingPublisher();

        detector.Process(FrameWithIcon(150, 20), events);

        Assert.True(detector.LastMatches[0].Score > 0.99f);
    }

    [Fact]
    public void Rejects_bad_arguments()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new BuffBarDetector(ClientWidth, ClientHeight, new BuffSearchRegion(300, 0, 40, 40), null, []));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new BuffBarDetector(ClientWidth, ClientHeight, Bar, new BuffSearchRegion(0, 0, 0, 10), []));
        Assert.Throws<ArgumentException>(() => Detector(templates: [Template("buff", BothRegions), Template("buff", BothRegions)]));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Detector(options: new BuffBarDetectorOptions { AppearThreshold = 0.6f, StayThreshold = 0.7f }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Detector(options: new BuffBarDetectorOptions { FramesToDisappear = 0 }));
        Assert.Throws<ArgumentException>(() => BuffIconTemplate.FromBgra("x", BothRegions, 4, 4, new byte[63]));
        Assert.Throws<ArgumentException>(() => BuffIconTemplate.FromBgra(" ", BothRegions, 4, 4, new byte[64]));
    }

    [Fact]
    public void A_template_bigger_than_a_region_is_not_searched_there()
    {
        var detector = new BuffBarDetector(
            ClientWidth, ClientHeight, Bar, new BuffSearchRegion(0, 120, 20, 20), [Template("buff", BothRegions)]);
        var events = new RecordingPublisher();

        detector.Process(FrameWithIcon(150, 20), events);

        Assert.Single(events.Events);
    }

    private BuffBarDetector Detector(IEnumerable<BuffIconTemplate>? templates = null, BuffBarDetectorOptions? options = null) =>
        new(ClientWidth, ClientHeight, Bar, Favorites, templates ?? [Template("buff", BothRegions)], options);

    private BuffIconTemplate Template(string id, IEnumerable<string> regions, byte[]? pixels = null) =>
        BuffIconTemplate.FromBgra(id, regions, IconSize, IconSize, pixels ?? _icon);

    private CapturedFrame FrameWithIcon(int x, int y, double seconds = 0) => Frame(FrameWithIconPixels(x, y), seconds);

    private byte[] FrameWithIconPixels(int x, int y)
    {
        var frame = Background();
        Paint(frame, _icon, x, y);
        return frame;
    }

    private static CapturedFrame FrameWithoutIcon(double seconds) => Frame(Background(), seconds);

    private static CapturedFrame Frame(byte[] pixels, double seconds) =>
        new(ClientWidth, ClientHeight, ClientWidth * 4, pixels, TimeSpan.FromSeconds(seconds));

    private static byte[] Background() => Noise(ClientWidth, ClientHeight, seed: 99);

    private static void Paint(byte[] frame, byte[] icon, int x, int y)
    {
        for (var row = 0; row < IconSize; row++)
        {
            icon.AsSpan(row * IconSize * 4, IconSize * 4).CopyTo(frame.AsSpan(((y + row) * ClientWidth + x) * 4));
        }
    }

    // Blocky noise (4x4 cells) so the coarse search pass sees structure, like real icon art.
    private static byte[] Noise(int width, int height, int seed)
    {
        var random = new Random(seed);
        var cells = new byte[(width / 4 + 1) * (height / 4 + 1) * 3];
        random.NextBytes(cells);
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var c = ((y / 4) * (width / 4 + 1) + x / 4) * 3;
                var i = (y * width + x) * 4;
                pixels[i] = cells[c];
                pixels[i + 1] = cells[c + 1];
                pixels[i + 2] = cells[c + 2];
                pixels[i + 3] = 255;
            }
        }
        return pixels;
    }
}
