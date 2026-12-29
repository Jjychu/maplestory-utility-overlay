using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.BuffBar;
using MapleOverlay.Vision.Charges;
using MapleOverlay.Vision.Quickslot;
using MapleOverlay.Vision.Tests.Quickslot;

namespace MapleOverlay.Vision.Tests.Charges;

public class ChargeDetectorTests
{
    private const int Width = 200, Height = 80;

    [Fact]
    public void A_quickslot_count_is_published_once_it_holds_and_again_when_it_changes()
    {
        var detector = new ChargeSlotDetector(Width, Height, [("charge-1", new QuickslotBox(40, 20, 32, 32))]);
        var events = new Recorder();

        foreach (var file in new[] { "quickslot-5-140927", "quickslot-5-140927", "quickslot-5-140927", "quickslot-4-140931", "quickslot-4-140931" })
        {
            detector.Process(Frame(file, 40, 20), events);
        }

        Assert.Equal([5, 4], events.Counts.Select(c => c.Count));
    }

    [Fact]
    public void A_buff_is_found_whatever_its_count_and_the_count_is_read()
    {
        // Boxed while it showed 7, seen while it shows 12.
        var icon = Icon("buff-7-141101");
        var template = BuffIconTemplate.FromBgra("charge-1", ["buff-bar"], 32, 32, icon, hasCount: true);
        var detector = new BuffBarDetector(Width, Height, new BuffSearchRegion(0, 0, Width, Height), null, [template]);
        var events = new Recorder();

        for (var i = 0; i < 4; i++)
        {
            detector.Process(Frame("buff-12-141123", 100, 30), events);
        }

        Assert.Equal(12, Assert.Single(events.Counts).Count);
    }

    [Fact]
    public void A_quickslot_icon_that_shows_no_number_on_two_looks_counts_as_zero()
    {
        var detector = new ChargeSlotDetector(Width, Height, [("charge-1", new QuickslotBox(40, 20, 32, 32))]);
        var events = new Recorder();

        detector.Process(Frame("quickslot-5-140927", 40, 20), events);
        detector.Process(Frame("quickslot-5-140927", 40, 20), events);
        detector.Process(Frame("none-quickslot-140927", 40, 20, seconds: 1), events);
        Assert.Equal([5], events.Counts.Select(c => c.Count)); // one blank look keeps the count

        detector.Process(Frame("none-quickslot-140927", 40, 20, seconds: 1.1), events);

        Assert.Equal([5, 0], events.Counts.Select(c => c.Count));
    }

    [Fact]
    public void The_flash_after_a_use_is_not_taken_for_zero()
    {
        var detector = new ChargeSlotDetector(Width, Height, [("charge-1", new QuickslotBox(40, 20, 32, 32))]);
        var events = new Recorder();

        foreach (var file in new[] { "quickslot-5-140927", "none-flash", "none-flash", "none-flash", "quickslot-4-dimmed" })
        {
            detector.Process(Frame(file, 40, 20), events);
        }

        Assert.Equal([5, 4], events.Counts.Select(c => c.Count));
    }

    [Fact]
    public void After_the_bar_was_hidden_or_detection_paused_the_count_is_published_again_though_it_is_the_same()
    {
        var box = new QuickslotBox(40, 20, 32, 32);
        var detector = new ChargeSlotDetector(Width, Height, [("charge-1", box)]);
        var events = new Recorder();
        void Look(double at) => detector.Process(Frame("quickslot-5-140927", 40, 20, at), events);

        Look(0);
        Look(0.1);
        Look(0.2);
        Assert.Equal([5], events.Counts.Select(c => c.Count));

        Look(30); // no frames meanwhile: the game was minimized
        Look(30.1);
        Assert.Equal([5, 5], events.Counts.Select(c => c.Count));

        detector.Process(new CapturedFrame(Width + 1, Height, (Width + 1) * 4, new byte[(Width + 1) * Height * 4], TimeSpan.FromSeconds(30.2)), events);
        Look(30.3);
        Look(30.4);
        Assert.Equal([5, 5, 5], events.Counts.Select(c => c.Count));
    }

    [Fact]
    public void A_buff_that_is_gone_counts_as_zero()
    {
        var template = BuffIconTemplate.FromBgra("charge-1", ["buff-bar"], 32, 32, Icon("buff-7-141101"), hasCount: true);
        var detector = new BuffBarDetector(Width, Height, new BuffSearchRegion(0, 0, Width, Height), null, [template]);
        var events = new Recorder();
        for (var i = 0; i < 4; i++)
        {
            detector.Process(Frame("buff-12-141123", 100, 30), events);
        }

        var empty = new byte[Width * Height * 4];
        for (var i = 1; i <= 60; i++)
        {
            detector.Process(new CapturedFrame(Width, Height, Width * 4, empty, TimeSpan.FromSeconds(i * 0.2)), events);
        }

        Assert.Equal([12, 0], events.Counts.Select(c => c.Count));
    }

    private static byte[] Icon(string name)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "tests", "fixtures", "charges", name + ".png");
            if (File.Exists(path))
            {
                return GoldenFrames.DecodePng(File.ReadAllBytes(path)).Bgra;
            }
        }
        throw new InvalidOperationException($"No fixture {name}.");
    }

    private static CapturedFrame Frame(string icon, int x, int y, double seconds = 0)
    {
        var pixels = new byte[Width * Height * 4];
        var bgra = Icon(icon);
        for (var row = 0; row < 32; row++)
        {
            bgra.AsSpan(row * 32 * 4, 32 * 4).CopyTo(pixels.AsSpan(((y + row) * Width + x) * 4));
        }
        return new CapturedFrame(Width, Height, Width * 4, pixels, TimeSpan.FromSeconds(seconds));
    }

    private sealed class Recorder : IEventPublisher
    {
        public List<ChargeCountRead> Counts { get; } = [];

        public void Publish(IOverlayEvent evt)
        {
            if (evt is ChargeCountRead count)
            {
                Counts.Add(count);
            }
        }
    }
}
