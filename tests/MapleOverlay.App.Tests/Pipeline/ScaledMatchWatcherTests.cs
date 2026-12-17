using MapleOverlay.App.Pipeline;
using MapleOverlay.Calibration.Wizard;
using MapleOverlay.Core.Calibration;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.BuffBar;

namespace MapleOverlay.App.Tests.Pipeline;

/// <summary>Reports a scaled icon that is recognised only barely, once, after it has been in view a while.</summary>
public class ScaledMatchWatcherTests
{
    private const int Width = 320;
    private const int Height = 200;
    private const int Icon = 32;

    // How much of another pattern is mixed into the icon to make a thin match (score about 0.8).
    private const double Thin = 0.40;
    private static readonly string[] Regions = [KnownRegions.BuffBar];

    private readonly byte[] _icon = Noise(Icon, Icon, 1);
    private readonly List<string> _weak = [];
    private readonly NullPublisher _events = new();

    private (BuffBarDetector Detector, ScaledMatchWatcher Watcher) Create(params string[] scaled)
    {
        var detector = new BuffBarDetector(
            Width, Height, new BuffSearchRegion(100, 0, 220, 80), null,
            [BuffIconTemplate.FromBgra("fatal", Regions, Icon, Icon, _icon), BuffIconTemplate.FromBgra("other", Regions, Icon, Icon, Noise(Icon, Icon, 5))]);
        return (detector, new ScaledMatchWatcher(detector, scaled, _weak.Add));
    }

    private CapturedFrame Frame(double seconds, double noise)
    {
        var pixels = Noise(Width, Height, 99);
        var icon = Mix(_icon, Noise(Icon, Icon, 7), noise);
        for (var row = 0; row < Icon; row++)
        {
            icon.AsSpan(row * Icon * 4, Icon * 4).CopyTo(pixels.AsSpan(((37 + row) * Width + 173) * 4));
        }
        return new CapturedFrame(Width, Height, Width * 4, pixels, TimeSpan.FromSeconds(seconds));
    }

    private void Run(BuffBarDetector detector, ScaledMatchWatcher watcher, double from, double to, double noise)
    {
        for (var t = from; t <= to + 1e-9; t += 0.5)
        {
            var frame = Frame(t, noise);
            detector.Process(frame, _events);
            watcher.Process(frame, _events);
        }
    }

    [Fact]
    public void A_barely_matching_scaled_icon_is_reported_after_two_seconds_in_view()
    {
        var (detector, watcher) = Create("fatal");

        Run(detector, watcher, 0, 1.5, noise: Thin);
        var score = Assert.Single(detector.LastMatches, m => m.BuffId == "fatal").Score;
        Assert.InRange(score, 0.75f, TemplateScaling.WeakScore - 0.001f); // the setup really is a thin match
        Assert.Empty(_weak);

        Run(detector, watcher, 2, 2.5, noise: Thin);
        Assert.Equal(["fatal"], _weak);

        Run(detector, watcher, 3, 8, noise: Thin);
        Assert.Single(_weak); // once
    }

    [Fact]
    public void A_good_match_is_never_reported()
    {
        var (detector, watcher) = Create("fatal");

        Run(detector, watcher, 0, 10, noise: 0);

        Assert.Empty(_weak);
    }

    [Fact]
    public void An_icon_that_was_not_scaled_is_never_reported()
    {
        var (detector, watcher) = Create("other");

        Run(detector, watcher, 0, 10, noise: Thin);

        Assert.Empty(_weak);
    }

    [Fact]
    public void The_best_score_of_the_stay_counts_so_a_darkening_icon_is_not_blamed()
    {
        var (detector, watcher) = Create("fatal");

        Run(detector, watcher, 0, 0.5, noise: 0); // fresh and exact
        Run(detector, watcher, 1, 5, noise: Thin); // then darkened to a thin match

        Assert.Empty(_weak);
    }

    [Fact]
    public void Leaving_view_starts_the_wait_over()
    {
        var (detector, watcher) = Create("fatal");

        Run(detector, watcher, 0, 1.5, noise: Thin);
        for (var t = 1.6; t < 3.0; t += 0.1)
        {
            // Gone: the detector takes a few missed frames to let go of it, and that time still counts as in view.
            var frame = new CapturedFrame(Width, Height, Width * 4, Noise(Width, Height, 99), TimeSpan.FromSeconds(t));
            detector.Process(frame, _events);
            watcher.Process(frame, _events);
        }
        Run(detector, watcher, 4, 5, noise: Thin);

        Assert.Empty(_weak);
    }

    [Fact]
    public void Reads_no_pixels()
    {
        var (_, watcher) = Create("fatal");

        Assert.Empty(watcher.RegionsOfInterest!);
    }

    private static byte[] Mix(byte[] a, byte[] b, double share)
    {
        var result = new byte[a.Length];
        for (var i = 0; i < a.Length; i++)
        {
            result[i] = i % 4 == 3 ? (byte)255 : (byte)Math.Clamp(a[i] * (1 - share) + b[i] * share, 0, 255);
        }
        return result;
    }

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

    private sealed class NullPublisher : IEventPublisher
    {
        public void Publish(IOverlayEvent evt)
        {
        }
    }
}
