using MapleOverlay.Core;
using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.BattleAnalysis;
using MapleOverlay.Vision.Tests.Quickslot;

namespace MapleOverlay.Vision.Tests.BattleAnalysis;

/// <summary>When the detector looks, what it asks capture for and when it publishes.</summary>
public class BattleAnalysisDetectorTests
{
    private const int Width = 400, Height = 200;

    // Runs frames as the app does: only the asked-for rectangles hold the picture, the rest is noise.
    private sealed class Run
    {
        private static readonly byte[] Noise = new PanelDrawing(Width, Height, 1, Backdrop.Varied, seed: 9).Pixels;

        private readonly RecordingPublisher _events = new();

        public Run()
        {
            Detector.RegionsChanged += (_, _) => Changes.Add((Now, Detector.RegionsOfInterest));
        }

        public BattleAnalysisDetector Detector { get; } = new(Width, Height, 1);

        public double Now { get; private set; }

        public List<(double At, IReadOnlyList<ClientRect>? Regions)> Changes { get; } = [];

        public IEnumerable<BattleAnalysisRead> Reads => _events.Events.Cast<BattleAnalysisRead>();

        public Run Frames(PanelDrawing drawing, double seconds, double perSecond = 20)
        {
            for (var i = 0; i < Math.Round(seconds * perSecond); i++)
            {
                Frame(drawing);
                Now += 1 / perSecond;
            }
            return this;
        }

        public void Frame(PanelDrawing drawing)
        {
            var regions = ReadRegions.Union([Detector.RegionsOfInterest], Width, Height);
            if (regions is null)
            {
                Detector.Process(drawing.Frame(Now), _events);
                return;
            }
            var pixels = (byte[])Noise.Clone();
            foreach (var r in regions)
            {
                for (var y = r.Y; y < r.Bottom; y++)
                {
                    drawing.Pixels.AsSpan((y * Width + r.X) * 4, r.Width * 4).CopyTo(pixels.AsSpan((y * Width + r.X) * 4));
                }
            }
            Detector.Process(new CapturedFrame(Width, Height, Width * 4, pixels, TimeSpan.FromSeconds(Now), regions), _events);
        }
    }

    private static PanelDrawing Blank() => new(Width, Height, 1);

    private static PanelDrawing Panel(string total = "1,234k", string duration = "00:00:39", int x = 100, int y = 80) =>
        Blank().Panel(x, y, total, duration);

    [Fact]
    public void Asks_for_the_whole_frame_first_and_then_only_the_panel()
    {
        var run = new Run();
        Assert.Null(run.Detector.RegionsOfInterest);

        run.Frames(Panel(), 10);

        var change = Assert.Single(run.Changes);
        Assert.Equal(0, change.At);
        Assert.Equal([new ClientRect(100, 62, 167, 31)], change.Regions!);
    }

    [Fact]
    public void Searches_one_frame_every_five_seconds_while_there_is_no_panel()
    {
        var run = new Run().Frames(Blank(), 12);

        Assert.Empty(run.Reads);
        Assert.Equal([false, true, false, true, false], run.Changes.Select(c => c.Regions is null));
        Assert.All(run.Changes.Where(c => c.Regions is not null), c => Assert.Empty(c.Regions!));
        Assert.Equal([0, 5, 5.05, 10.05, 10.1], run.Changes.Select(c => Math.Round(c.At, 2)), (a, b) => Math.Abs(a - b) < 0.06);
    }

    [Fact]
    public void A_panel_opened_later_is_found_at_the_next_search()
    {
        var run = new Run().Frames(Blank(), 2).Frames(Panel(), 4);

        Assert.InRange(run.Reads.First().Timestamp.TotalSeconds, 5, 5.2);
    }

    [Fact]
    public void A_label_gone_for_three_seconds_is_searched_for_again()
    {
        var run = new Run().Frames(Panel(), 1).Frames(Panel(x: 20, y: 150, total: "5,678k"), 5);

        Assert.Equal(3, run.Changes.Count);
        Assert.Null(run.Changes[1].Regions);
        Assert.InRange(run.Changes[1].At, 4, 4.4);
        Assert.Equal(20, run.Changes[2].Regions![0].X);
        Assert.Equal([1_234_000, 5_678_000], run.Reads.Select(r => r.TotalDamage).Distinct());
        Assert.DoesNotContain(run.Reads, r => r.Timestamp.TotalSeconds is > 1.01 and < 4);
    }

    [Fact]
    public void A_panel_that_comes_back_to_its_place_is_read_at_once()
    {
        var run = new Run().Frames(Panel(duration: "00:00:00", total: "0"), 1).Frames(Blank(), 20.3).Frames(Panel("0", "00:00:01"), 1);

        Assert.InRange(run.Reads.First(r => r.Timestamp.TotalSeconds > 2).Timestamp.TotalSeconds, 21.3, 21.6);
        // Between searches only its place is read.
        Assert.All(run.Changes.Where(c => c.Regions is not null), c => Assert.Equal([new ClientRect(100, 62, 167, 31)], c.Regions!));
    }

    [Fact]
    public void One_that_comes_back_elsewhere_is_searched_for_more_often_for_a_minute()
    {
        var run = new Run().Frames(Panel(), 1).Frames(Blank(), 90, 10);
        var searches = run.Changes.Where(c => c.Regions is null).Select(c => c.At).ToList();
        var gaps = searches.Zip(searches.Skip(1), (a, b) => (At: a, Gap: b - a)).ToList();
        Assert.All(gaps.Where(g => g.At < 58), g => Assert.InRange(g.Gap, 1.9, 2.4));
        Assert.All(gaps.Where(g => g.At > 62), g => Assert.InRange(g.Gap, 4.9, 5.4));

        run = new Run().Frames(Panel(), 1).Frames(Blank(), 30).Frames(Panel(x: 20, y: 150), 3);
        Assert.InRange(run.Reads.First(r => r.Timestamp.TotalSeconds > 2).Timestamp.TotalSeconds, 31, 33.2);
    }

    [Fact]
    public void A_label_gone_for_less_is_read_on_without_a_search()
    {
        var run = new Run().Frames(Panel(), 1).Frames(Blank(), 2.5).Frames(Panel(), 1).Frames(Blank(), 2.5).Frames(Panel(), 1);

        Assert.Single(run.Changes);
        Assert.InRange(run.Reads.Last().Timestamp.TotalSeconds, 7, 8);
    }

    [Fact]
    public void An_unreadable_number_is_a_gap_but_not_a_lost_panel()
    {
        var covered = Panel();
        covered.Cover(100, 80, 150, 0, 10, 13);
        var run = new Run().Frames(Panel(), 1).Frames(covered, 6).Frames(Panel(), 1);

        Assert.Single(run.Changes);
        Assert.DoesNotContain(run.Reads, r => r.Timestamp.TotalSeconds is > 1.01 and < 6.9);
        Assert.Contains(run.Reads, r => r.Timestamp.TotalSeconds >= 6.9);
    }

    [Theory]
    [InlineData(60)]
    [InlineData(15)]
    [InlineData(10)]
    [InlineData(4)]
    public void An_unchanged_panel_is_published_at_least_once_a_second_but_not_every_look(double perSecond)
    {
        var run = new Run().Frames(Panel(), 10, perSecond);

        var times = run.Reads.Select(r => r.Timestamp.TotalSeconds).ToList();
        Assert.InRange(times.Count, 10, 15);
        Assert.All(times.Zip(times.Skip(1), (a, b) => b - a), gap => Assert.InRange(gap, 0.6, 1.0));
    }

    [Fact]
    public void A_change_is_published_at_the_next_look()
    {
        var run = new Run().Frames(Panel(), 0.3).Frames(Panel("1,235k"), 0.3).Frames(Panel("1,235k", "00:00:40"), 0.3).Frames(Panel("12k", "00:00:00"), 0.3);

        Assert.Equal(
            [(1_234_000, 39), (1_235_000, 39), (1_235_000, 40), (12_000, 0)],
            run.Reads.Select(r => (r.TotalDamage, (int)r.Duration.TotalSeconds)));
    }

    [Fact]
    public void Looks_four_times_a_second_whatever_the_capture_rate()
    {
        // Another total on every frame, so every look publishes.
        var totals = Enumerable.Range(100, 120).Select(i => Panel($"{i}k")).ToArray();
        var run = new Run();
        for (var i = 0; i < totals.Length; i++)
        {
            run.Frames(totals[i], 1 / 60.0, 60);
        }

        Assert.InRange(run.Reads.Count(), 7, 9);
    }

    [Fact]
    public void Ignores_a_frame_of_another_size_or_read_for_other_rectangles()
    {
        var detector = new BattleAnalysisDetector(Width, Height, 1);
        var events = new RecordingPublisher();

        detector.Process(new PanelDrawing(Width + 1, Height, 1).Panel(100, 80, "1,234k", "00:00:39").Frame(), events);
        detector.Process(Panel().Frame(0, [new ClientRect(0, 0, 50, 50)]), events);
        Assert.Empty(events.Events);
        Assert.Null(detector.RegionsOfInterest);

        detector.Process(Panel().Frame(), events);
        detector.Process(Panel("9k").Frame(1, [new ClientRect(0, 0, 50, 50)]), events);
        Assert.Single(events.Events);
    }

    [Fact]
    public void Looking_allocates_nothing()
    {
        var detector = new BattleAnalysisDetector(Width, Height, 1);
        var events = new RecordingPublisher();
        detector.Process(Panel().Frame(), events);
        // The looks measured are too soon after the last publish to publish again, so any allocation is the reader's own.
        detector.Process(Panel().Frame(100), events);
        var (first, second) = (Panel().Frame(100.25), Panel().Frame(100.5));

        var before = GC.GetAllocatedBytesForCurrentThread();
        detector.Process(first, events);
        detector.Process(second, events);

        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 100);
    }
}
