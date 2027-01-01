using MapleOverlay.Core.Detection;
using MapleOverlay.Core.Events;
using MapleOverlay.Vision.Quickslot;

namespace MapleOverlay.Vision.Tests.Quickslot;

/// <summary>
/// The burst and mini burst buttons give no white flash: they are dimmed with a yellow number on cooldown, bright with
/// the number and a dark strip in the last seconds, and plain bright when ready; a white diagonal line over a button
/// means its sequence can't be used. The fixtures in <c>tests/fixtures/burst-slots</c> are single cells cropped from
/// two recordings of the game (r1: 1280x720, 32 px cells; r2: 2560x1440, 64 px cells), nothing else of the screen.
/// Frame numbers in the names and in the expectations are the recording's frame numbers (3 frames a second).
/// </summary>
public class CooldownReadyTests
{
    private static readonly string Dir = FindDir();

    private static string FindDir()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "MapleOverlay.sln")))
            {
                return Path.Combine(dir.FullName, "tests", "fixtures", "burst-slots");
            }
        }
        throw new InvalidOperationException("Can't find the repo root above the test output folder.");
    }

    private static CapturedFrame Cell(string name, int frame)
    {
        var (w, h, bgra) = GoldenFrames.DecodePng(File.ReadAllBytes(Path.Combine(Dir, $"{name}-{frame:0000}.png")));
        return new CapturedFrame(w, h, w * CapturedFrame.BytesPerPixel, bgra, TimeSpan.FromSeconds(frame / 3.0));
    }

    private static int[] Frames(string name) => Directory.GetFiles(Dir, $"{name}-*.png")
        .Select(f => int.Parse(Path.GetFileNameWithoutExtension(f)[^4..])).Order().ToArray();

    /// <summary>
    /// What the detector published for one cell over all its fixture frames, as "ready@frame" / "used@frame", and with
    /// <paramref name="seen"/> also "seen@frame" for <see cref="SkillSeenReady"/> (left out otherwise).
    /// </summary>
    private static List<string> Run(string name, Func<int, bool>? take = null, bool seen = false)
    {
        var first = Cell(name, Frames(name)[0]);
        var box = new QuickslotBox(0, 0, first.Width, first.Height);
        var detector = new CooldownReadyDetector(new QuickslotWatchSource(
            new QuickslotWatchConfig([new WatchedQuickslotCell(name, box)])));
        var events = new RecordingPublisher();
        var published = new List<string>();
        foreach (var frame in Frames(name).Where(f => take?.Invoke(f) ?? true))
        {
            var before = events.Events.Count;
            detector.Process(Cell(name, frame), events);
            published.AddRange(events.Events.Skip(before).Select(e => e switch
            {
                SkillReady => $"ready@{frame}",
                SkillUsed => $"used@{frame}",
                SkillSeenReady => seen ? $"seen@{frame}" : null,
                CooldownRead => null,
                _ => "?",
            }).Where(x => x is not null)!);
        }
        return published;
    }

    [Theory]
    [InlineData("r1-burst", 24, false, false, false)] // ready
    [InlineData("r1-burst", 25, true, false, false)] // dimmed with a number
    [InlineData("r1-burst", 340, true, true, false)] // bright again, number and strip
    [InlineData("r1-burst", 342, false, true, false)] // strip only
    [InlineData("r1-burst", 344, false, false, false)] // ready
    [InlineData("r2-burst", 381, false, true, false)]
    [InlineData("r2-burst", 384, false, false, false)]
    [InlineData("r2-mini", 60, true, false, false)]
    [InlineData("r2-slot4", 54, false, false, true)] // the white line
    [InlineData("r2-slot4", 91, false, false, true)]
    public void Reads_a_cell(string name, int frame, bool number, bool strip, bool line)
    {
        var reading = CooldownSlotReader.Read(Cell(name, frame), new QuickslotBox(0, 0, Cell(name, frame).Width, Cell(name, frame).Height));

        Assert.Equal((number, strip, line), (reading.HasNumber, reading.StripDark, reading.HasLine));
    }

    [Fact]
    public void Yellow_scenery_behind_the_buttons_round_corners_is_not_a_number()
    {
        // As read in a real fight: a yellow boss effect showed in the corners and down one side of a ready button.
        var (w, h, bgra) = GoldenFrames.DecodePng(File.ReadAllBytes(Path.Combine(Dir, "r2-burst-0384.png")));
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                if (x == w - 1 || ((x < 4 || x >= w - 5) && (y < 3 || y >= h - 3)))
                {
                    (bgra[((y * w) + x) * 4], bgra[(((y * w) + x) * 4) + 1], bgra[(((y * w) + x) * 4) + 2]) = (40, 210, 250);
                }
            }
        }
        var reading = CooldownSlotReader.Read(new CapturedFrame(w, h, w * CapturedFrame.BytesPerPixel, bgra, default), new QuickslotBox(0, 0, w, h));

        Assert.False(reading.OnCooldown);
    }

    [Fact]
    public void The_buttons_white_text_is_not_the_line()
    {
        foreach (var name in new[] { "r1-burst", "r1-mini", "r2-burst", "r2-mini" })
        {
            foreach (var frame in Frames(name))
            {
                var cell = Cell(name, frame);
                Assert.False(
                    CooldownSlotReader.Read(cell, new QuickslotBox(0, 0, cell.Width, cell.Height)).HasLine, $"{name} {frame}");
            }
        }
    }

    [Fact]
    public void Burst_is_ready_once_when_the_strip_has_gone_and_used_when_the_number_returns()
    {
        var events = Run("r1-burst");

        Assert.Equal(["used@26", "ready@345"], events);
    }

    [Fact]
    public void Burst_at_another_size_alerts_once_at_the_end_of_the_cooldown()
    {
        var events = Run("r2-burst");

        Assert.Single(events, e => e.StartsWith("ready"));
        Assert.Contains("ready@390", events); // the second clear frame in the sparse fixtures
    }

    [Fact]
    public void Mini_alerts_when_it_comes_back()
    {
        var events = Run("r2-mini");

        Assert.Contains("ready@390", events); // the second clear frame in the sparse fixtures
    }

    [Fact]
    public void A_fade_of_the_whole_bar_is_not_a_ready_cell()
    {
        // Frames 139 and 142 are dimmed all over, with the number too dark to show: not bright, so not ready.
        var events = Run("r2-burst", f => f is >= 100 and <= 143);

        Assert.DoesNotContain(events, e => e.StartsWith("ready"));
    }

    [Fact]
    public void A_cell_with_the_white_line_never_alerts_and_alerts_after_its_next_cooldown()
    {
        var events = Run("r2-slot4");

        Assert.DoesNotContain(events, e => e.StartsWith("ready@") && int.Parse(e[6..]) < 145);
        Assert.Contains(events, e => e.StartsWith("ready@38") || e.StartsWith("ready@42"));
    }

    [Fact]
    public void A_cell_that_is_ready_when_watching_starts_is_silent()
    {
        var events = Run("r1-burst", f => f is 20 or 22 or 24);

        Assert.Empty(events);
    }

    [Fact]
    public void A_cell_that_is_ready_when_watching_starts_is_reported_as_up_once_without_an_alert()
    {
        var events = Run("r1-burst", f => f is 20 or 22 or 24 or 25 or 26, seen: true);

        Assert.Single(events, e => e.StartsWith("seen@"));
        Assert.DoesNotContain(events, e => e.StartsWith("ready@"));
    }

    [Fact]
    public void Frames_of_another_size_are_ignored()
    {
        var cell = Cell("r1-burst", 24);
        var detector = new CooldownReadyDetector(new QuickslotWatchSource(
            new QuickslotWatchConfig([new WatchedQuickslotCell("b", new QuickslotBox(0, 0, 32, 32))], expectedFrameWidth: 64, expectedFrameHeight: 64)));
        var events = new RecordingPublisher();

        detector.Process(cell, events);

        Assert.Empty(events.Events);
    }

    /// <summary>The cooldown time read from a cell over all its fixture frames, as "m:ss@frame".</summary>
    private static List<string> Reads(string name)
    {
        var first = Cell(name, Frames(name)[0]);
        var detector = new CooldownReadyDetector(new QuickslotWatchSource(
            new QuickslotWatchConfig([new WatchedQuickslotCell(name, new QuickslotBox(0, 0, first.Width, first.Height))])));
        var events = new RecordingPublisher();
        var seen = new List<string>();
        foreach (var frame in Frames(name))
        {
            var before = events.Events.Count;
            detector.Process(Cell(name, frame), events);
            seen.AddRange(events.Events.Skip(before).OfType<CooldownRead>().Select(e => $"{e.Remaining:m\\:ss}@{frame}"));
        }
        return seen;
    }

    [Fact]
    public void The_cooldown_number_is_read_at_both_sizes()
    {
        Assert.Equal(["1:48@26", "0:55@182", "0:02@336", "0:01@339"], Reads("r1-burst"));
        Assert.Equal(["0:52@28"], Reads("r1-mini"));
        Assert.Equal(["0:01@380"], Reads("r2-burst"));
    }

    [Fact]
    public void A_cell_with_no_number_reads_nothing()
    {
        var detector = new CooldownReadyDetector(new QuickslotWatchSource(
            new QuickslotWatchConfig([new WatchedQuickslotCell("b", new QuickslotBox(0, 0, 32, 32))])));
        var events = new RecordingPublisher();

        for (var i = 0; i < 4; i++)
        {
            detector.Process(Cell("r1-burst", 24), events);
        }

        Assert.DoesNotContain(events.Events, e => e is CooldownRead);
    }

    /// <summary>A cell fixture moved towards white by <paramref name="white"/> (0 to 1), all but the yellow of its number.</summary>
    private static CapturedFrame Lit(int fixture, double white, double seconds)
    {
        var cell = Cell("r1-burst", fixture);
        var bgra = cell.Pixels.ToArray();
        for (var i = 0; i < bgra.Length; i += 4)
        {
            if (bgra[i + 2] > 180 && bgra[i + 1] > 150 && bgra[i] < 90)
            {
                continue;
            }
            for (var c = i; c < i + 3; c++)
            {
                bgra[c] = (byte)(bgra[c] + ((255 - bgra[c]) * white));
            }
        }
        var lit = new CapturedFrame(cell.Width, cell.Height, cell.Stride, bgra, TimeSpan.FromSeconds(seconds));
        Assert.False(CooldownSlotReader.Read(lit, new QuickslotBox(0, 0, 32, 32)).HasLine); // or it would only count as unusable
        return lit;
    }

    /// <summary>The seconds at which the burst cell alerted as ready; each step is a fixture, how white it is and for how long, at 30 frames a second.</summary>
    private static List<double> ReadyAt(params (int Fixture, double White, double Seconds)[] steps)
    {
        var detector = new CooldownReadyDetector(new QuickslotWatchSource(
            new QuickslotWatchConfig([new WatchedQuickslotCell("b", new QuickslotBox(0, 0, 32, 32))])));
        var events = new RecordingPublisher();
        var n = 0;
        foreach (var (fixture, white, seconds) in steps)
        {
            for (var i = 0; i < (int)Math.Round(seconds * 30); i++)
            {
                detector.Process(Lit(fixture, white, n++ / 30.0), events);
            }
        }
        return [.. events.Events.OfType<SkillReady>().Select(e => e.Timestamp.TotalSeconds)];
    }

    [Fact]
    public void A_bright_moment_while_ready_or_cooling_does_not_delay_the_next_ready()
    {
        var whileReady = ReadyAt((24, 0, 2), (24, 0.75, 0.2), (24, 0, 2), (25, 0, 3), (344, 0, 1));
        var whileCooling = ReadyAt((24, 0, 2), (25, 0, 2), (25, 0.75, 0.2), (25, 0, 2), (344, 0, 1));

        Assert.InRange(Assert.Single(whileReady), 7.2, 7.3);
        Assert.InRange(Assert.Single(whileCooling), 6.2, 6.3);
    }

    [Fact]
    public void A_cell_seen_too_bright_for_long_alerts_a_little_late_once_and_on_time_from_then_on()
    {
        var ready = ReadyAt((24, 0.75, 3), (25, 0, 3), (344, 0, 4), (25, 0, 3), (344, 0, 1));

        Assert.Equal(2, ready.Count);
        Assert.InRange(ready[0], 8, 8.2);
        Assert.InRange(ready[1], 13, 13.1);
    }

    [Fact]
    public void A_bar_that_stays_dimmed_is_not_ready_however_long()
    {
        // Frame 142 of the other recording is dimmed all over with the number too dark to show.
        var detector = new CooldownReadyDetector(new QuickslotWatchSource(
            new QuickslotWatchConfig([new WatchedQuickslotCell("b", new QuickslotBox(0, 0, 64, 64))])));
        var events = new RecordingPublisher();
        for (var i = 0; i < 300; i++)
        {
            var cell = Cell("r2-burst", i < 60 ? 384 : i < 120 ? 100 : 142);
            detector.Process(new CapturedFrame(cell.Width, cell.Height, cell.Stride, cell.Pixels.ToArray(), TimeSpan.FromSeconds(i / 30.0)), events);
        }

        Assert.DoesNotContain(events.Events, e => e is SkillReady);
    }
}
