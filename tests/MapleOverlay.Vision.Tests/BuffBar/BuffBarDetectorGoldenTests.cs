using MapleOverlay.Calibration;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.BuffBar;

namespace MapleOverlay.Vision.Tests.BuffBar;

/// <summary>
/// The buff bar detector on the golden screenshots, with the dev calibration profiles turned into a
/// detector the way the App will do it.
/// </summary>
public class BuffBarDetectorGoldenTests
{
    private const string Shot02 = "02_720p_quickslot-white-flash-F_no-boss-bar.png";
    private const string Shot03 = "03_720p_boss-bar_buff-timers.png";
    private const string Shot08 = "08_1440p_no-boss-bar_cooldowns_buff-timers.png";
    private const string Shot09 = "09_1440p_boss-bar_buff-timers.png";
    private const string Shot10 = "10_720p_quickslots-at-rest_favorites-no-fatal.png";
    private const string Shot14 = "14_1440p_quickslots-at-rest_favorites-no-fatal.png";

    // Where Fatal shows in each screenshot (client-area pixels, top-left of the icon box).
    private static readonly PixelRect Fatal720Favorites = new(713, 593, 32, 32);
    private static readonly PixelRect Fatal1440Favorites = new(1490, 1186, 64, 64);

    public static TheoryData<string, string, string, int, int> Present => new()
    {
        { Golden.Profile720, Shot02, KnownRegions.BuffFavorites, 713, 593 },
        { Golden.Profile720, Shot03, KnownRegions.BuffFavorites, 713, 593 },
        { Golden.Profile1440, Shot08, KnownRegions.BuffFavorites, 1490, 1186 },
        // Main buff bar, icon partway through darkening (see Gotchas in decisions.md).
        { Golden.Profile1440, Shot09, KnownRegions.BuffBar, 2002, 80 },
    };

    [Theory]
    [MemberData(nameof(Present))]
    public void Fatal_is_found_where_it_shows(string profile, string screenshot, string regionId, int x, int y)
    {
        var detector = Golden.Detector(Golden.Profile(profile));
        var events = new RecordingPublisher();

        detector.Process(Golden.Frame(Golden.Screenshot(screenshot), 2.5), events);

        var appeared = Assert.IsType<BuffAppeared>(Assert.Single(events.Events));
        Assert.Equal(new BuffAppeared("fatal", TimeSpan.FromSeconds(2.5)), appeared);
        var match = Assert.Single(detector.LastMatches);
        Assert.Equal((regionId, x, y, true), (match.RegionId, match.X, match.Y, match.Present));
    }

    [Theory]
    [InlineData(Golden.Profile720, "01_720p_quickslot-white-flash-R_no-boss-bar.png")]
    [InlineData(Golden.Profile720, "04_720p_quickslot-5s-blink-dark-R.png")]
    [InlineData(Golden.Profile720, "05_720p_quickslot-5s-blink-bright-R.png")]
    [InlineData(Golden.Profile720, "06_720p_quickslot-5s-blink-dark-R.png")]
    [InlineData(Golden.Profile720, "07_720p_quickslot-5s-blink-bright-R.png")]
    [InlineData(Golden.Profile720, Shot10)]
    [InlineData(Golden.Profile720, "11_720p_quickslot-white-flash-fading-R-F_favorites-no-fatal.png")]
    [InlineData(Golden.Profile1440, "12_1440p_quickslot-5s-blink-bright-E_favorites-no-fatal.png")]
    [InlineData(Golden.Profile1440, "13_1440p_quickslot-5s-blink-dark-E_favorites-no-fatal.png")]
    [InlineData(Golden.Profile1440, Shot14)]
    [InlineData(Golden.Profile1440, "15_1440p_quickslot-white-flash-R-F_favorites-no-fatal.png")]
    public void Fatal_is_not_found_where_it_is_absent(string profile, string screenshot)
    {
        var detector = Golden.Detector(Golden.Profile(profile));
        var events = new RecordingPublisher();

        detector.Process(Golden.Frame(Golden.Screenshot(screenshot)), events);

        Assert.Empty(events.Events);
        var match = Assert.Single(detector.LastMatches);
        Assert.False(match.Present);
        // Keep a clear margin below the stay threshold, not just below the appear threshold.
        Assert.True(match.Score < 0.55f, $"Best score {match.Score:F3} at ({match.X}, {match.Y}) in {match.RegionId}.");
    }

    [Fact]
    public void Without_a_calibrated_favorites_region_only_the_buff_bar_is_searched()
    {
        var events720 = new RecordingPublisher();
        var events1440 = new RecordingPublisher();

        Golden.Detector(Golden.Profile(Golden.Profile720), withFavorites: false)
            .Process(Golden.Frame(Golden.Screenshot(Shot03)), events720);
        Golden.Detector(Golden.Profile(Golden.Profile1440), withFavorites: false)
            .Process(Golden.Frame(Golden.Screenshot(Shot09)), events1440);

        Assert.Empty(events720.Events); // Fatal is only in favorites here.
        Assert.IsType<BuffAppeared>(Assert.Single(events1440.Events));
    }

    [Fact]
    public void A_single_missed_frame_does_not_flicker()
    {
        var detector = Golden.Detector(Golden.Profile(Golden.Profile720));
        var events = new RecordingPublisher();

        detector.Process(Golden.Frame(Golden.Screenshot(Shot03), 1.0), events);
        detector.Process(Golden.Frame(Golden.Screenshot(Shot10), 1.1), events);
        detector.Process(Golden.Frame(Golden.Screenshot(Shot03), 1.2), events);

        Assert.Equal([new BuffAppeared("fatal", TimeSpan.FromSeconds(1.0))], events.Events);
    }

    [Fact]
    public void Disappears_after_three_missed_frames_stamped_with_the_first_and_reappears()
    {
        var detector = Golden.Detector(Golden.Profile(Golden.Profile720));
        var events = new RecordingPublisher();
        var sequence = new[] { Shot03, Shot10, Shot10, Shot10, Shot10, Shot02 };

        for (var i = 0; i < sequence.Length; i++)
        {
            detector.Process(Golden.Frame(Golden.Screenshot(sequence[i]), i), events);
        }

        Assert.Equal(
            [
                new BuffAppeared("fatal", TimeSpan.FromSeconds(0)),
                new BuffDisappeared("fatal", TimeSpan.FromSeconds(1)),
                new BuffAppeared("fatal", TimeSpan.FromSeconds(5)),
            ],
            events.Events);
    }

    [Fact]
    public void Moving_between_favorites_and_the_buff_bar_and_darkening_keeps_it_present()
    {
        // Fresh icon in favorites (08), then the part-darkened icon in the main buff bar (09).
        var detector = Golden.Detector(Golden.Profile(Golden.Profile1440));
        var events = new RecordingPublisher();

        detector.Process(Golden.Frame(Golden.Screenshot(Shot08), 0), events);
        detector.Process(Golden.Frame(Golden.Screenshot(Shot09), 1), events);
        detector.Process(Golden.Frame(Golden.Screenshot(Shot09), 2), events);

        Assert.Equal([new BuffAppeared("fatal", TimeSpan.Zero)], events.Events);
        Assert.Equal(KnownRegions.BuffBar, detector.LastMatches[0].RegionId);
    }

    public static TheoryData<string, string, string, int> Covers => new()
    {
        // A quarter of the icon covered by a dark, grey or light box (e.g. a tooltip or another window).
        { Golden.Profile720, Shot02, "bottom", 0 },
        { Golden.Profile720, Shot02, "corner", 40 },
        { Golden.Profile720, Shot02, "right", 40 },
        { Golden.Profile1440, Shot08, "bottom", 0 },
        { Golden.Profile1440, Shot08, "corner", 200 },
        { Golden.Profile1440, Shot08, "right", 200 },
    };

    [Theory]
    [MemberData(nameof(Covers))]
    public void A_partly_covered_icon_is_found(string profile, string screenshot, string part, int gray)
    {
        var detector = Golden.Detector(Golden.Profile(profile));
        var events = new RecordingPublisher();
        var covered = Golden.Cover(Golden.Screenshot(screenshot), Quarter(FatalBox(profile), part), (byte)gray);

        detector.Process(Golden.Frame(covered), events);

        Assert.IsType<BuffAppeared>(Assert.Single(events.Events));
    }

    [Theory]
    [InlineData(Golden.Profile720, Shot02)]
    [InlineData(Golden.Profile1440, Shot08)]
    public void A_showing_icon_stays_present_when_a_quarter_is_covered_by_a_black_box(string profile, string screenshot)
    {
        // The hardest cover: a black box on the right quarter scores ~0.72-0.75, below the appear threshold.
        var detector = Golden.Detector(Golden.Profile(profile));
        var events = new RecordingPublisher();
        var covered = Golden.Cover(Golden.Screenshot(screenshot), Quarter(FatalBox(profile), "right"), 0);

        detector.Process(Golden.Frame(Golden.Screenshot(screenshot), 0), events);
        for (var i = 1; i <= 5; i++)
        {
            detector.Process(Golden.Frame(covered, i), events);
        }

        Assert.Equal([new BuffAppeared("fatal", TimeSpan.Zero)], events.Events);
        Assert.True(detector.LastMatches[0].Present);
    }

    [Theory]
    [InlineData(Golden.Profile720, Shot02)]
    [InlineData(Golden.Profile1440, Shot08)]
    public void A_mostly_covered_icon_is_not_found(string profile, string screenshot)
    {
        var detector = Golden.Detector(Golden.Profile(profile));
        var events = new RecordingPublisher();
        var box = FatalBox(profile);
        var covered = Golden.Cover(Golden.Screenshot(screenshot), box with { X = box.X + box.Width / 4, Width = box.Width - box.Width / 4 }, 40);

        detector.Process(Golden.Frame(covered), events);

        Assert.Empty(events.Events);
    }

    private static PixelRect FatalBox(string profile) => profile == Golden.Profile720 ? Fatal720Favorites : Fatal1440Favorites;

    private static PixelRect Quarter(PixelRect box, string part)
    {
        var q = box.Width / 4;
        var half = box.Width / 2;
        return part switch
        {
            "right" => new PixelRect(box.Right - q, box.Y, q, box.Height),
            "bottom" => new PixelRect(box.X, box.Bottom - q, box.Width, q),
            "corner" => new PixelRect(box.X + half, box.Y + half, half, half),
            _ => throw new ArgumentOutOfRangeException(nameof(part)),
        };
    }
}
