using MapleOverlay.Calibration;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.BuffBar;

namespace MapleOverlay.Vision.Tests.BuffBar;

/// <summary>
/// The buff bar detector at 2560x1440 with a player-sized profile: eight 64 px buff icons (Fatal, three summons, two
/// with a countdown) cropped from screenshots 08 and 09, most of them absent from any one screenshot. Large icons are
/// refined on a half-size image first (<see cref="PreparedTemplate.Half"/>); these pin what is found where.
/// </summary>
public class HighResolutionGoldenTests
{
    private const string Shot08 = "08_1440p_no-boss-bar_cooldowns_buff-timers.png";
    private const string Shot09 = "09_1440p_boss-bar_buff-timers.png";

    /// <summary>Icon id, where it was cropped from (top-left of a 64 px box) and whether it carries a countdown.</summary>
    private static readonly (string Id, string Shot, int X, int Y, bool Countdown)[] Icons =
    [
        ("fatal", Shot08, 1490, 1186, false),
        ("gold-summon", Shot08, 2066, 80, false),
        ("coin", Shot08, 2258, 80, true),
        ("cyan", Shot08, 2322, 80, false),
        ("card", Shot08, 2386, 80, false),
        ("ring", Shot09, 1938, 80, false),
        ("swirl", Shot09, 2130, 80, false),
        ("gold-timer", Shot09, 2258, 80, true),
    ];

    internal static IReadOnlyList<BuffIconTemplate> Templates() =>
    [
        .. Icons.Select(icon =>
        {
            var image = Golden.Screenshot(icon.Shot);
            return BuffIconTemplate.FromBgra(
                icon.Id,
                [KnownRegions.BuffBar, KnownRegions.BuffFavorites],
                64,
                64,
                image.Pixels.Span[((icon.Y * image.Width + icon.X) * 4)..],
                image.Width * 4,
                icon.Countdown);
        }),
    ];

    internal static BuffBarDetector Detector(BuffBarDetectorOptions? options = null)
    {
        var profile = Golden.Profile(Golden.Profile1440);
        profile.TryGetRegion(KnownRegions.BuffBar, out var bar);
        profile.TryGetRegion(KnownRegions.BuffFavorites, out var favorites);
        return new BuffBarDetector(
            2560,
            1440,
            new BuffSearchRegion(bar.X, bar.Y, bar.Width, bar.Height),
            new BuffSearchRegion(favorites.X, favorites.Y, favorites.Width, favorites.Height),
            Templates(),
            options);
    }

    /// <summary>Screenshot, then each icon found as id@x,y; every other icon must stay absent.</summary>
    public static TheoryData<string, string[]> Found => new()
    {
        { Shot08, ["fatal@1490,1186", "gold-summon@2066,80", "coin@2258,80", "cyan@2322,80", "card@2386,80", "gold-timer@2386,6"] },
        { Shot09, ["fatal@2002,80", "ring@1938,80", "swirl@2130,80", "gold-timer@2258,80"] },
        { "12_1440p_quickslot-5s-blink-bright-E_favorites-no-fatal.png", ["gold-summon@2130,80", "coin@2066,80", "cyan@2322,80", "card@2386,80", "gold-timer@2322,6"] },
        { "13_1440p_quickslot-5s-blink-dark-E_favorites-no-fatal.png", ["gold-summon@2130,80", "coin@2066,80", "cyan@2322,80", "card@2386,80", "gold-timer@2322,6"] },
        { "14_1440p_quickslots-at-rest_favorites-no-fatal.png", ["gold-summon@2066,80", "coin@2322,80", "cyan@2258,80", "card@2386,80", "gold-timer@2322,6"] },
        { "15_1440p_quickslot-white-flash-R-F_favorites-no-fatal.png", ["gold-summon@2130,80", "cyan@2322,80", "card@2386,80", "gold-timer@2386,6"] },

        // Default UI: 60 px icons, so none of the 64 px ones is there.
        { "26_1440p-default_layout_quickslots-right_15col.png", [] },
        { "27_1440p-default-filtered_layout_quickslots-right_15col.png", [] },
        { "28_1440p-default_layout_quickslots-left_8col.png", [] },
    };

    [Theory]
    [MemberData(nameof(Found))]
    public void Finds_the_same_icons_at_the_same_places(string screenshot, string[] expected)
    {
        var detector = Detector();
        var events = new RecordingPublisher();

        detector.Process(Golden.Frame(Golden.Screenshot(screenshot)), events);

        var found = detector.LastMatches.Where(m => m.Present).Select(m => $"{m.BuffId}@{m.X},{m.Y}").Order();
        Assert.Equal(expected.Order(), found);
        Assert.All(detector.LastMatches.Where(m => m.Present), m => Assert.True(m.Score >= 0.85f, $"{m.BuffId} scored {m.Score:F3}."));
        Assert.All(detector.LastMatches.Where(m => !m.Present), m => Assert.True(m.Score < 0.75f, $"{m.BuffId} scored {m.Score:F3}."));
        Assert.Equal(expected.Length, events.Events.OfType<BuffAppeared>().Count());
    }

    [Fact]
    public void A_buff_that_moves_is_found_at_its_new_place()
    {
        // The summon sits at 2066 in screenshot 14 and at 2130 in 12: the hint misses and the search finds it again.
        var detector = Detector();
        var events = new RecordingPublisher();

        detector.Process(Golden.Frame(Golden.Screenshot("14_1440p_quickslots-at-rest_favorites-no-fatal.png"), 0), events);
        detector.Process(Golden.Frame(Golden.Screenshot("12_1440p_quickslot-5s-blink-bright-E_favorites-no-fatal.png"), 0.1), events);

        var summon = detector.LastMatches.Single(m => m.BuffId == "gold-summon");
        Assert.True(summon.Present);
        Assert.Equal((2130, 80), (summon.X, summon.Y));
        Assert.DoesNotContain(events.Events, e => e is BuffDisappeared);
    }

    [Fact]
    public void Only_large_templates_are_refined_at_half_size()
    {
        var large = new PreparedTemplate(Templates()[0]);
        var small = new PreparedTemplate(BuffIconTemplate.FromBgra("small", [KnownRegions.BuffBar], 32, 32, new byte[32 * 32 * 4]));

        Assert.NotNull(large.Half);
        Assert.Equal((32, 32), (large.Half!.Width, large.Half.Height));
        Assert.Null(small.Half);
    }
}
