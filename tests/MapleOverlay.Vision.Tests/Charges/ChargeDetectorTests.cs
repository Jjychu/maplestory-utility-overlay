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
        var detector = new ChargeSlotDetector(Width, Height, [("charge-1", new QuickslotBox(40, 20, 32, 32), null)]);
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

    // The slot after its number was read; then it is changed and looked at for a second.
    private static List<int> CountsAfter(Action<CapturedFrame> change, string file = "quickslot-1-140959")
    {
        var detector = new ChargeSlotDetector(Width, Height, [("charge-1", new QuickslotBox(40, 20, 32, 32), null)]);
        var events = new Recorder();
        detector.Process(Frame("quickslot-1-140959", 40, 20), events);
        for (var at = 0.1; at < 1; at += 0.1)
        {
            var frame = Frame(file, 40, 20, at);
            change(frame);
            detector.Process(frame, events);
        }
        return [.. events.Counts.Select(c => c.Count)];
    }

    private static void Paint(CapturedFrame frame, int x, int y, int width, int height, Func<byte, byte> color)
    {
        var pixels = System.Runtime.InteropServices.MemoryMarshal.AsMemory(frame.Pixels).Span;
        for (var row = 20 + y; row < 20 + y + height; row++)
        {
            foreach (ref var value in pixels.Slice(((row * Width) + 40 + x) * 4, width * 4))
            {
                value = color(value);
            }
        }
    }

    private static void TakeNumberAway(CapturedFrame frame) => Paint(frame, 19, 19, 11, 10, _ => 150);

    [Fact]
    public void An_icon_without_a_number_is_at_zero_also_dimmed_with_a_cooldown_over_it_or_covered()
    {
        Assert.Equal([1, 0], CountsAfter(TakeNumberAway));
        Assert.Equal([1, 0], CountsAfter(frame =>
        {
            TakeNumberAway(frame);
            Paint(frame, 0, 8, 32, 24, v => (byte)(v * 0.45)); // the sweep
            Paint(frame, 10, 10, 12, 9, _ => 200); // about where its number is
        }));
        Assert.Equal([1, 0], CountsAfter(frame => Paint(frame, 0, 0, 32, 32, _ => 40)));
    }

    [Fact]
    public void One_look_without_a_number_changes_nothing()
    {
        var looks = 0;
        Assert.Equal([1], CountsAfter(frame =>
        {
            if (looks++ % 3 == 0)
            {
                TakeNumberAway(frame);
            }
        }));
    }

    [Fact]
    public void A_count_far_from_the_last_one_needs_a_second_look()
    {
        var counter = new ChargeConfirmer("charge-1");
        var events = new Recorder();
        foreach (var read in new[] { 3, 13, 3, 4, 10, 10 })
        {
            counter.Look(read, sure: true, TimeSpan.Zero, events);
        }

        Assert.Equal([3, 4, 10], events.Counts.Select(c => c.Count));
    }

    [Fact]
    public void Misreads_while_the_bar_fades_around_a_cutscene_are_not_believed()
    {
        var counter = new ChargeConfirmer("charge-1", onBar: true);
        var events = new Recorder();
        var at = 0.0;
        void Looks(int? read, int times)
        {
            for (var i = 0; i < times; i++, at += 0.066)
            {
                counter.Look(read, sure: true, TimeSpan.FromSeconds(at), events);
            }
        }
        Looks(3, 5);
        Looks(13, 3); // fading out
        Looks(3, 1);
        counter.Hold();
        counter.Forget();
        Looks(10, 4); // fading in
        Looks(0, 3);
        Assert.Equal([3], events.Counts.Select(c => c.Count));
        Looks(3, 2);
        Assert.Equal([3, 3], events.Counts.Select(c => c.Count)); // told again after the gap
        Looks(2, 1);
        Looks(12, 6); // it really changed
        Assert.Equal([3, 3, 2, 12], events.Counts.Select(c => c.Count));

        counter.Hold();
        counter.Forget();
        Looks(5, 9);
        Assert.Equal(5, events.Counts[^1].Count);
    }

    [Fact]
    public void The_flash_after_a_use_is_not_taken_for_zero()
    {
        var detector = new ChargeSlotDetector(Width, Height, [("charge-1", new QuickslotBox(40, 20, 32, 32), null)]);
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
        var detector = new ChargeSlotDetector(Width, Height, [("charge-1", box, null)]);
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
    public void The_count_stays_while_the_frame_of_a_charge_with_casts_left_covers_it()
    {
        var detector = new ChargeSlotDetector(Width, Height, [("charge-1", new QuickslotBox(40, 20, 32, 32), null)]);
        var events = new Recorder();
        var look = 0;
        void Looks(string file, int times)
        {
            for (var i = 0; i < times; i++, look++)
            {
                detector.Process(Frame(file, 40, 20, look / 10.0), events);
            }
        }

        Looks("quickslot-3-casts", 5);
        foreach (var file in new[] { "none-casts-after-1", "none-casts-after-1-drained", "none-casts-after-2", "none-casts-after-2-drained" })
        {
            Looks(file, 20);
        }
        Assert.Equal([3], events.Counts.Select(c => c.Count));

        Looks("quickslot-2-casts", 5);
        Assert.Equal([3, 2], events.Counts.Select(c => c.Count));
    }

    // Uses

    private const string Skill = "damage-graph-1";

    /// <summary>What a slot of a skill with up to three charges shows, in steps of a tenth of a second.</summary>
    private static List<double> UsesOf(params (double From, double To, string Shows)[] times)
    {
        var uses = new List<double>();
        var counter = new ChargeUseCounter(Skill, 3);
        var events = new Recorder();
        foreach (var (from, to, shows) in times)
        {
            for (var at = from; at < to - 0.05; at += 0.1)
            {
                var now = TimeSpan.FromSeconds(Math.Round(at, 1));
                if (shows == "gone")
                {
                    counter.Unseen(now);
                }
                else if (shows != "white")
                {
                    counter.Look(int.TryParse(shows, out var count) ? count : null, shows == "cooldown", now, events);
                }
            }
        }
        return [.. events.Uses.Select(u => Math.Round(u.Timestamp.TotalSeconds, 2))];
    }

    [Fact]
    public void Each_charge_fewer_is_a_use_at_the_time_its_count_was_first_seen() =>
        Assert.Equal([1.3, 3, 5], UsesOf((0, 1, "3"), (1, 1.3, "white"), (1.3, 3, "2"), (3, 5, "1"), (5, 6, "cooldown"), (6, 8, "1"), (8, 9, "2")));

    [Fact]
    public void Uses_right_after_each_other_are_each_counted_and_not_at_the_same_moment()
    {
        Assert.Equal([1, 1.2, 1.4], UsesOf((0, 1, "3"), (1, 1.2, "2"), (1.2, 1.4, "1"), (1.4, 3, "0"))); // faster than any count settles
        Assert.Equal([0.9, 1.6], UsesOf((0, 1, "3"), (1, 1.6, "white"), (1.6, 3, "1"))); // the 2 was behind the flash
    }

    [Fact]
    public void What_is_read_while_the_bar_fades_is_not_a_use() =>
        // As read in a real fight, where it counted as 23 uses.
        Assert.Empty(UsesOf((0, 5, "3"), (5, 5.1, "13"), (5.1, 5.2, "3"), (5.2, 5.4, "none"), (5.4, 10, "gone"), (10, 10.5, "10"), (10.5, 11, "none"), (11, 13, "3")));

    [Fact]
    public void A_short_cover_is_not_zero_but_an_icon_that_stays_without_a_number_is()
    {
        Assert.Empty(UsesOf((0, 1, "1"), (1, 2.5, "none"), (2.5, 4, "1")));
        Assert.Equal([1], UsesOf((0, 1, "1"), (1, 4, "none")));
    }

    [Fact]
    public void No_number_from_more_than_one_charge_on_is_not_a_use_unless_a_cooldown_shows()
    {
        Assert.Empty(UsesOf((0, 1, "3"), (1, 5, "none"), (5, 7, "3")));
        Assert.Equal(3, UsesOf((0, 1, "3"), (1, 5, "cooldown")).Count);
    }

    [Fact]
    public void All_charges_used_while_the_bar_was_hidden_are_each_a_use()
    {
        // As two real fights end: three ascents, which the player confirmed, at the moment the bar went.
        Assert.Equal([0.9, 0.9, 0.9], UsesOf((0, 1, "3"), (1, 3, "gone"), (3, 6, "cooldown")));
        Assert.Equal([0.9, 0.9], UsesOf((0, 1, "3"), (1, 3, "gone"), (3, 6, "1")));
    }

    [Fact]
    public void All_three_charges_of_a_skill_with_a_box_for_its_count_are_told_though_the_box_has_a_letter_at_zero()
    {
        var detector = new ChargeSlotDetector(Width, Height, [(Skill, new QuickslotBox(40, 20, 32, 32), 3)]);
        var events = new Recorder();
        var at = 0.0;
        foreach (var (file, looks) in new[] { ("quickslot-3-boxed", 10), ("quickslot-2-boxed", 3), ("quickslot-1-boxed", 10), ("none-quickslot-boxed", 25) })
        {
            for (var i = 0; i < looks; i++, at += 0.1)
            {
                detector.Process(Frame(file, 40, 20, at), events);
            }
        }

        Assert.Equal([1, 1.3, 2.3], events.Uses.Select(u => Math.Round(u.Timestamp.TotalSeconds, 1)));
    }

    [Fact]
    public void A_use_while_the_bar_was_hidden_counts_unless_it_was_hidden_for_long()
    {
        Assert.Equal([0.9], UsesOf((0, 1, "3"), (1, 6, "gone"), (6, 8, "2")));
        Assert.Empty(UsesOf((0, 1, "3"), (1, 30, "gone"), (30, 32, "2")));
    }

    [Fact]
    public void The_slot_of_a_skill_whose_uses_are_told_publishes_no_counts()
    {
        var detector = new ChargeSlotDetector(Width, Height, [(Skill, new QuickslotBox(40, 20, 32, 32), 5)]);
        var events = new Recorder();
        var at = 0.0;
        foreach (var file in new[] { "quickslot-5-140927", "none-flash", "quickslot-4-140931", "quickslot-3-140952", "quickslot-2-140955" })
        {
            for (var i = 0; i < (file == "none-flash" ? 3 : 8); i++, at += 0.1)
            {
                detector.Process(Frame(file, 40, 20, at), events);
            }
        }

        Assert.Empty(events.Counts);
        Assert.Equal([1.1, 1.9, 2.7], events.Uses.Select(u => Math.Round(u.Timestamp.TotalSeconds, 1)));
    }

    // Casts: a charge with several, told by the frame over the slot

    /// <summary>The uses told of a slot that shows these pictures, a look every tenth of a second; "" is a hidden bar.</summary>
    private static List<double> CastsOf(int size, params (string File, int Looks)[] shown)
    {
        var detector = new ChargeSlotDetector(Width, Height, [(Skill, new QuickslotBox(40, 10, size, size), 3)]);
        var events = new Recorder();
        var look = 0;
        foreach (var (file, looks) in shown)
        {
            for (var i = 0; i < looks; i++, look++)
            {
                var at = look / 10.0;
                detector.Process(file.Length == 0 ? new CapturedFrame(1, 1, 4, new byte[4], TimeSpan.FromSeconds(at)) : Scaled(file, size, at), events);
            }
        }
        Assert.Empty(events.Counts);
        return [.. events.Uses.Select(u => Math.Round(u.Timestamp.TotalSeconds, 1))];
    }

    private static CapturedFrame Scaled(string file, int size, double seconds)
    {
        var icon = Icon(file);
        var pixels = new byte[Width * Height * 4];
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                icon.AsSpan(((y * 32 / size * 32) + (x * 32 / size)) * 4, 4).CopyTo(pixels.AsSpan((((10 + y) * Width) + 40 + x) * 4));
            }
        }
        return new CapturedFrame(Width, Height, Width * 4, pixels, TimeSpan.FromSeconds(seconds));
    }

    [Theory]
    [InlineData(32)]
    [InlineData(43)]
    [InlineData(48)]
    [InlineData(64)]
    public void Each_cast_of_a_charge_is_a_use_at_the_time_of_the_cast(int size) =>
        Assert.Equal([1, 2.5, 4, 6, 6.3, 6.6], CastsOf(size,
            ("quickslot-3-casts", 10), ("none-casts-after-1", 10), ("none-casts-after-1-drained", 5), ("none-casts-after-2", 10), ("none-casts-after-2-drained", 5),
            ("quickslot-2-casts", 20), ("none-casts-after-1", 3), ("none-casts-after-2", 3), ("quickslot-1-casts", 20)));

    [Fact]
    public void A_cast_is_told_too_if_it_leaves_the_picture_as_it_was() =>
        Assert.Equal([1, 2.5, 3.5], CastsOf(32, ("quickslot-3-casts", 10), ("none-casts-after-1", 10), ("none-casts-after-1-drained", 5), ("none-casts-after-1", 10), ("quickslot-2-casts", 10)));

    [Fact]
    public void Charges_right_after_each_other_are_told_once_for_each_cast() =>
        Assert.Equal([1, 1.3, 1.6, 1.8, 2.1, 2.4], CastsOf(32,
            ("quickslot-3-casts", 10), ("none-casts-after-1", 3), ("none-casts-after-2", 3), ("quickslot-2-casts", 2), ("none-casts-after-1", 3), ("none-casts-after-2", 3), ("quickslot-1-casts", 20)));

    [Fact]
    public void A_window_over_the_slot_or_a_short_time_without_the_bar_is_no_cast()
    {
        Assert.Equal([1, 3.2], CastsOf(32, ("quickslot-3-casts", 10), ("none-casts-after-1", 5), ("none-buff-141029", 12), ("none-casts-after-1", 5), ("quickslot-2-casts", 10)));
        Assert.Equal([1, 3], CastsOf(32, ("quickslot-3-casts", 10), ("none-casts-after-1", 5), ("", 10), ("none-casts-after-1-drained", 5), ("quickslot-2-casts", 10)));
    }

    [Fact]
    // The frame is then never seen whole, so the cast that takes it away isn't told apart from something that only looked like one.
    public void A_first_cast_while_the_bar_was_hidden_is_told_once_by_the_number() =>
        Assert.Equal([0.9], CastsOf(32, ("quickslot-3-casts", 10), ("", 10), ("none-casts-after-1-drained", 5), ("quickslot-2-casts", 10)).Order());

    [Fact]
    public void A_frame_that_ran_out_is_no_cast()
    {
        var icon = new byte[] { 1, 2, 3 };
        CastSeen EndOf(double left, double unseen)
        {
            var casts = new CastCounter();
            casts.Look(new CastFrame(1, icon), TimeSpan.FromSeconds(1));
            Assert.Equal(new CastSeen(TimeSpan.FromSeconds(1), true), casts.Look(new CastFrame(1, icon), TimeSpan.FromSeconds(1.1)));
            Assert.Null(casts.Look(new CastFrame(left, icon), TimeSpan.FromSeconds(8)).Cast);
            Assert.Null(casts.LookWithout(TimeSpan.FromSeconds(8 + unseen)).Cast);
            return casts.LookWithout(TimeSpan.FromSeconds(8.1 + unseen));
        }

        Assert.Equal(new CastSeen(TimeSpan.FromSeconds(8.1), false), EndOf(0.5, 0.1));
        Assert.Null(EndOf(0.1, 0.1).Cast);
        Assert.Null(EndOf(0.5, 5).Cast); // it may have run out while it wasn't seen
    }

    [Fact]
    public void Something_like_a_frame_that_was_never_whole_is_no_cast_when_it_goes()
    {
        var casts = new CastCounter();
        casts.Look(new CastFrame(0.4, [1, 2, 3]), TimeSpan.FromSeconds(1));
        casts.LookWithout(TimeSpan.FromSeconds(1.1));
        Assert.Null(casts.LookWithout(TimeSpan.FromSeconds(1.2)).Cast);
    }

    [Fact]
    public void An_icon_without_the_frame_is_not_taken_for_one_with_it()
    {
        foreach (var file in new[] { "quickslot-3-casts", "quickslot-2-casts", "quickslot-1-casts", "quickslot-5-140927", "quickslot-4-dimmed", "none-flash", "none-cooldown-flash", "quickslot-3-boxed", "buff-12-141123" })
        {
            Assert.InRange(CastFrame.Read(Frame(file, 40, 20), new QuickslotBox(40, 20, 32, 32)).Left, 0, CastFrame.Least / 2);
        }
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

    [Fact]
    public void A_buff_with_a_count_is_at_zero_at_once_though_the_icons_beside_it_went_too()
    {
        var template = BuffIconTemplate.FromBgra("charge-1", ["buff-bar"], 32, 32, Icon("buff-7-141101"), hasCount: true);
        var detector = new BuffBarDetector(300, 100, new BuffSearchRegion(0, 0, 300, 100), null, [template]);
        var events = new Recorder();
        var full = new byte[300 * 100 * 4];
        for (var i = 0; i < 5; i++)
        {
            var icon = Icon(i == 0 ? "buff-12-141123" : "buff-7-141101");
            for (var row = 0; row < 32; row++)
            {
                icon.AsSpan(row * 32 * 4, 32 * 4).CopyTo(full.AsSpan((((30 + row) * 300) + 20 + (i * 40)) * 4));
            }
        }
        for (var i = 0; i < 40; i++)
        {
            detector.Process(new CapturedFrame(300, 100, 300 * 4, i < 20 ? full : new byte[full.Length], TimeSpan.FromSeconds(i * 0.1)), events);
        }

        Assert.Equal(0, events.Counts[^1].Count);
        Assert.InRange(events.Counts[^1].Timestamp.TotalSeconds, 2, 2.21); // the third look without it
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

        public List<ChargeUsed> Uses { get; } = [];

        public void Publish(IOverlayEvent evt)
        {
            if (evt is ChargeUsed use)
            {
                Uses.Add(use);
            }
            if (evt is ChargeCountRead count)
            {
                Counts.Add(count);
            }
        }
    }
}
