using MapleOverlay.App.Pipeline;
using MapleOverlay.Calibration;
using MapleOverlay.Core;
using MapleOverlay.Core.Calibration;

namespace MapleOverlay.App.Tests.Pipeline;

/// <summary>Buff icons nothing needs are not looked for.</summary>
public class BurstIconCharacterTests
{
    private static readonly MapleOverlay.Calibration.PixelRect Bar = new(0, 0, 200, 40);

    // Different pictures don't matter here: only which icons the detector is built with.
    private static CalibrationProfile Profile(params string[] ids) => new(
        new ProfileKey(new PixelSize(1280, 720), "default"), new PixelSize(32, 32),
        new Dictionary<string, MapleOverlay.Calibration.PixelRect> { [KnownRegions.BuffBar] = Bar },
        [.. ids.Select(id => new IconTemplate(id, id, [KnownRegions.BuffBar], new(0, 0, 32, 32), Picture()))]);

    private static TemplateImage Picture() =>
        new(32, 32, Enumerable.Range(0, 32 * 32 * 4).Select(i => (byte)(i * 7)).ToArray());

    private static readonly string[] Saved =
    [
        "skill-notifier-burst-character-1", "skill-notifier-miniburst-character-1",
        "skill-notifier-burst-character-3", "skill-notifier-miniburst-character-3", "fatal",
    ];

    [Fact]
    public void Another_characters_burst_icons_are_left_out()
    {
        var detector = DetectorFactory.CreateBuffBar(Profile(Saved), character: "character-1")!;

        Assert.Equal(
            ["fatal", "skill-notifier-burst-character-1", "skill-notifier-miniburst-character-1"],
            detector.BuffIds.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Without_a_character_every_icon_is_looked_for()
    {
        var detector = DetectorFactory.CreateBuffBar(Profile(Saved))!;

        Assert.Equal(Saved.Length, detector.BuffIds.Count);
    }

    [Fact]
    public void A_left_over_buff_timer_icon_is_not_looked_for()
    {
        var detector = DetectorFactory.CreateBuffBar(Profile("buff-1", "fatal"))!;

        Assert.Equal(["fatal"], detector.BuffIds);
    }

    [Fact]
    public void Switching_character_rebuilds_the_detectors()
    {
        var character = "character-1";
        var inputs = new DetectorInputs(() => "bar", () => [], () => [], character: () => character);
        Assert.False(inputs.Changed());

        character = "character-3";

        Assert.True(inputs.Changed());
        Assert.False(inputs.Changed());
    }
}
