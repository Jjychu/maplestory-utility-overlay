using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MapleOverlay.App.Alerts;
using MapleOverlay.App.Overlay;
using MapleOverlay.Core.Alerts;
using Xunit.Abstractions;

namespace MapleOverlay.App.Tests.Alerts;

/// <summary>The glows that Windows moves. The windows are placed far off screen, except for the opt-in pictures.</summary>
public class CompositionGlowWindowTests(ITestOutputHelper output)
{
    private static readonly PixelRect OffScreen = new(-30000, -30000, 640, 360);
    private static readonly AlertColor Color = new(0xFF, 0xF3, 0xB0);
    private static readonly ScreenGlowLook Look = new(ScreenGlowPattern.CornerBlooms, FadeMilliseconds: 500);

    private static CompositionGlowWindow Open(PixelRect bounds, ScreenGlowPattern pattern = ScreenGlowPattern.CornerBlooms, bool repeat = false, ScreenGlowArea area = ScreenGlowArea.Own) =>
        new(bounds, ScreenBorder.Composed(Color, pattern, repeat, 1, (int)ScreenCorners.All, area: area)!);

    /// <summary>The sketched looks that go on for as long as the glow is up.</summary>
    private static readonly ScreenGlowPattern[] Sketched =
    [
        ScreenGlowPattern.Bloom,
        ScreenGlowPattern.ConstellationDrift,
        ScreenGlowPattern.PetalGust,
        ScreenGlowPattern.Mist,
        ScreenGlowPattern.BladeFlurry,
        ScreenGlowPattern.ChaosClaws,
        ScreenGlowPattern.ChaosBurst,
        ScreenGlowPattern.DiamondDust,
        ScreenGlowPattern.RavenFlock,
        ScreenGlowPattern.TalismanBurst,
        ScreenGlowPattern.TalismanBurn,
        ScreenGlowPattern.CollapsingStar,
        ScreenGlowPattern.SpellCircle,
        ScreenGlowPattern.LastSecond,
    ];

    /// <summary>The looks that Windows moves.</summary>
    private static readonly ScreenGlowPattern[] Moved =
    [
        ScreenGlowPattern.Rain,
        ScreenGlowPattern.Embers,
        ScreenGlowPattern.Aurora,
        ScreenGlowPattern.SparkleEdge,
        ScreenGlowPattern.Scanline,
        ScreenGlowPattern.PetalFall,
        ScreenGlowPattern.Fireflies,
        ScreenGlowPattern.Fireworks,
        ScreenGlowPattern.CinemaBars,
        ScreenGlowPattern.CornerBlooms,
        ScreenGlowPattern.Sandstorm,
        .. Sketched,
    ];

    /// <summary>The looks as they are, and the particles also in the other place.</summary>
    public static TheoryData<ScreenGlowPattern, ScreenGlowArea> Places()
    {
        var places = new TheoryData<ScreenGlowPattern, ScreenGlowArea>();
        foreach (var pattern in Moved)
        {
            places.Add(pattern, ScreenGlowArea.Own);
            if (ScreenGlowLimits.HasArea(pattern))
            {
                places.Add(pattern, ScreenGlowLimits.OwnArea(pattern) == ScreenGlowArea.Edges ? ScreenGlowArea.WholeScreen : ScreenGlowArea.Edges);
            }
        }
        return places;
    }

    public static TheoryData<ScreenGlowPattern, bool> Looks()
    {
        var looks = new TheoryData<ScreenGlowPattern, bool>();
        foreach (var pattern in Moved)
        {
            looks.Add(pattern, false);
            looks.Add(pattern, true);
        }
        return looks;
    }

    [Theory]
    [MemberData(nameof(Looks))]
    public void The_window_is_click_through_on_top_and_never_activated(ScreenGlowPattern pattern, bool repeat) => StaThread.Run(() =>
    {
        var window = Open(OffScreen, pattern, repeat);
        var style = NativeMethods.GetExtendedStyle(window.Handle);
        foreach (var bit in new[]
        {
            NativeMethods.WS_EX_LAYERED, NativeMethods.WS_EX_TRANSPARENT, NativeMethods.WS_EX_NOACTIVATE,
            NativeMethods.WS_EX_TOOLWINDOW, NativeMethods.WS_EX_TOPMOST,
        })
        {
            Assert.NotEqual(0, style & bit);
        }
        Assert.Equal(0, style & NativeMethods.WS_EX_APPWINDOW);
        Assert.NotEqual(window.Handle, NativeMethods.GetForegroundWindow());
        Assert.True(window.IsVisible);
        window.Close();
        Assert.False(window.HoldsLook);
    });

    [Fact]
    public void A_streak_of_sand_goes_once_across_and_ends_where_it_began()
    {
        for (var start = 0.0; start < 1700; start += 0.37)
        {
            var steps = Sketches.StreakSteps(start, 1630).ToList();
            Assert.Equal((0.0, 1.0), (steps[0].At, steps[^1].At));
            Assert.All(steps.Zip(steps.Skip(1)), s => Assert.True(s.First.At < s.Second.At, $"start {start}"));
            // At the same speed all the way, but for the jump back, which is out of sight.
            Assert.All(steps.Zip(steps.Skip(1)).Where(s => !s.Second.Again),
                s => Assert.Equal((s.Second.At - s.First.At) * 1630, s.Second.Px - s.First.Px, 0.7));
            Assert.All(steps.Where(s => s.Again), s => Assert.Equal(0, s.Px));
            Assert.True(steps.Count(s => s.Again) <= 1);
        }
    }

    [Theory]
    [InlineData(720)]
    [InlineData(800)]
    public void A_streak_of_sand_never_crosses_the_screen_to_come_round(double h)
    {
        Assert.Equal(495, Sketches.Clumps.Sum(c => c.Members.Length));
        foreach (var clump in Sketches.Clumps)
        {
            var path = clump.Path(h).ToList();
            Assert.All(path, p => Assert.InRange(p.Py, 0, h));
            Assert.All(path.Zip(path.Skip(1)), s =>
            {
                Assert.True((float)s.First.At < (float)s.Second.At, $"clump {clump.Number}: key frames at the same moment");
                Assert.True(s.Second.Again || Math.Abs(s.Second.Py - s.First.Py) < 40, $"clump {clump.Number} jumps in sight");
                Assert.True(!s.Second.Again || s.Second.At - s.First.At < 0.001, $"clump {clump.Number} stands still");
            });
        }
    }

    [Fact]
    public void It_follows_the_game_window_and_is_made_again_only_for_a_new_size() => StaThread.Run(() =>
    {
        var made = 0;
        var build = ScreenBorder.Composed(Color, ScreenGlowPattern.CornerBlooms, false, 1, (int)ScreenCorners.All)!;
        var window = new CompositionGlowWindow(OffScreen, (stage, bounds) =>
        {
            made++;
            return build(stage, bounds);
        });
        var moved = OffScreen with { X = -29000 };
        window.PlaceInPixels(moved);
        Assert.Equal((moved, 1), (NativeMethods.GetWindowBounds(window.Handle), made));

        var resized = moved with { Width = 800, Height = 450 };
        window.PlaceInPixels(resized);
        Assert.Equal((resized, 2), (NativeMethods.GetWindowBounds(window.Handle), made));
        window.Close();
    });

    [Fact]
    public void Closing_it_says_so_once_and_it_can_still_be_told_to_move_or_fade() => StaThread.Run(() =>
    {
        var window = Open(OffScreen);
        var closed = 0;
        window.Closed += (_, _) => closed++;
        window.Fade(new DoubleAnimation(0, 1, TimeSpan.FromSeconds(5)));
        Assert.True(window.HoldsLook);

        window.Close();
        window.Close();
        window.PlaceInPixels(OffScreen);
        window.Fade(new DoubleAnimation(1, 0, TimeSpan.Zero));

        Assert.Equal((1, false, false), (closed, window.IsVisible, window.HoldsLook));
    });

    [Fact]
    public void Its_strength_follows_the_animation_with_no_other_window_open() => StaThread.Run(() =>
    {
        var window = Open(OffScreen);
        Assert.Equal(0, window.Opacity); // not seen before it is faded in
        var up = new DoubleAnimation(0, 0.7, TimeSpan.FromMilliseconds(200));
        var done = new DispatcherFrame();
        var completed = false;
        up.Completed += (_, _) =>
        {
            completed = true;
            done.Continue = false;
        };
        var giveUp = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromSeconds(10) };
        giveUp.Tick += (_, _) => done.Continue = false;
        giveUp.Start();
        window.Fade(up);

        Dispatcher.PushFrame(done);

        Assert.True(completed);
        Assert.Equal(0.7, window.Opacity, 0.001);
        window.Close();
    });

    [Fact]
    public void A_glow_that_windows_cannot_show_is_tried_twice_and_left_to_WPF() => StaThread.Run(() =>
    {
        var tries = 0;
        var window = FlashService.Composed(OffScreen, Color, Look, (_, _) =>
        {
            tries++;
            throw new COMException("no graphics device");
        });
        Assert.Null(window);
        Assert.Equal(2, tries);

        // And once it works again, it is used again.
        var next = FlashService.Composed(OffScreen, Color, Look);
        Assert.NotNull(next);
        next.Close();
    });

    [Fact]
    public void Warming_up_makes_the_graphics_device_before_the_first_glow() => StaThread.Run(() =>
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        FlashService.WarmUp();
        var warming = clock.ElapsedMilliseconds;
        var stage = CompositionStage.Current;
        clock.Restart();
        var window = FlashService.Composed(OffScreen, Color, Look);
        output.WriteLine($"Warming up took {warming} ms, the first glow after it {clock.ElapsedMilliseconds} ms");
        Assert.NotNull(window);
        Assert.Same(stage, CompositionStage.Current);
        window.Close();
    });

    [Fact]
    public void Windows_moves_these_looks_and_WPF_draws_the_others()
    {
        var composed = Enum.GetValues<ScreenGlowPattern>().Where(p => ScreenBorder.Composed(Color, p, false, 1, (int)ScreenCorners.All) is not null);
        Assert.Equal(Moved.Order(), composed.Order());
        Assert.Equal(Moved.Order(), Enum.GetValues<ScreenGlowPattern>().Where(ScreenGlowLimits.CanBeChoppy).Order()); // the others have no steps to take
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.00015)]
    [InlineData(0.25)]
    [InlineData(0.3)]
    [InlineData(0.99985)]
    [InlineData(0.9999999)]
    public void A_round_that_starts_part_way_in_goes_once_through_and_ends_where_it_began(double offset)
    {
        foreach (var phases in new[] { [0, 1], new[] { 0, 0.08, 1 }, [.. Enumerable.Range(0, 37).Select(i => i / 36.0)] })
        {
            var steps = CompositionParts.Steps(offset, phases).ToList();
            Assert.Equal((0.0, 1.0), (steps[0].At, steps[^1].At));
            Assert.All(steps.Zip(steps.Skip(1)), s => Assert.True((float)s.First.At < (float)s.Second.At));
            Assert.All(steps.Zip(steps.Skip(1)).Where(s => !s.Second.Jump), s => Assert.Equal(s.Second.At - s.First.At, s.Second.Phase - s.First.Phase, 0.001));
            Assert.InRange(steps.Count(s => s.Jump), 0, 1);
            Assert.All(phases.Where(p => p is > 0.001 and < 0.999), p => Assert.Contains(steps, s => Math.Abs(s.Phase - p) < 0.001));
        }
    }

    [Theory]
    [InlineData(5, 2, 1, 0.2)]
    [InlineData(5, 2, 0.5, 0.1)]
    [InlineData(3.5, 4, 2, 8.0 / 7)] // more than a whole round: only what is over counts
    [InlineData(5, 2, 0, 0.2)] // an unset speed is normal speed
    public void An_aurora_blob_starts_as_far_into_its_sway_as_WPFs(double seconds, double ahead, double speed, double start) =>
        Assert.Equal(start, ScreenBorder.AuroraStart(seconds, ahead, speed), 1e-9);

    [Fact]
    public void Blossoms_keep_to_the_picked_corners()
    {
        Assert.Equal(4 * ScreenBorder.BloomsPerCorner, ScreenBorder.Blooms(1280, 720, (int)ScreenCorners.All).Count());
        var topLeft = ScreenBorder.Blooms(1280, 720, 1).ToList();
        Assert.Equal(ScreenBorder.BloomsPerCorner, topLeft.Count);
        Assert.All(topLeft, b => Assert.True(b.At.X < 640 && b.At.Y < 360));
    }

    /// <summary>
    /// Opt-in (MAPLEOVERLAY_RENDER_DIR): shows the glow over a dark window in the corner of the primary screen, drawn by WPF and
    /// then by Windows, saves what the screen shows after 1 and 3.5 s, and says how far apart the later ones are.
    /// </summary>
    [Theory]
    [MemberData(nameof(Places))]
    public void Pictures(ScreenGlowPattern pattern, ScreenGlowArea area)
    {
        if (Environment.GetEnvironmentVariable("MAPLEOVERLAY_RENDER_DIR") is not { Length: > 0 } folder)
        {
            return;
        }
        StaThread.Run(() =>
        {
            var place = new PixelRect(0, 0, 1280, 720);
            var behind = new AlertWindow { Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(20, 30, 50)) };
            behind.PlaceInPixels(place);
            behind.Show();
            behind.PlaceInPixels(place);
            var open = new List<byte[]>();
            foreach (var composed in new[] { false, true })
            {
                IGlowWindow window;
                if (composed)
                {
                    window = Open(place, pattern, area: area);
                }
                else
                {
                    var live = new LiveGlowWindow { Content = ScreenBorder.Build(Color, pattern, area: area) };
                    live.PlaceInPixels(place);
                    live.Show();
                    live.PlaceInPixels(place);
                    window = live;
                }
                window.Fade(new DoubleAnimation(0.8, 0.8, TimeSpan.FromMilliseconds(1)));
                Wait(1000);
                Save("1s");
                Wait(1600);
                Save("2.6s"); // just after the looks that build up have burst
                Wait(900);
                open.Add(Save("3s"));
                window.Close();
                Wait(200);

                byte[] Save(string moment)
                {
                    var shot = Shot(place);
                    var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(shot) } };
                    using var file = File.Create(Path.Combine(folder, $"{pattern}{(area == ScreenGlowArea.Own ? "" : $"-{area}")}-{(composed ? "composition" : "wpf")}-{moment}.png"));
                    png.Save(file);
                    var pixels = new byte[place.Width * place.Height * 4];
                    shot.CopyPixels(pixels, place.Width * 4, 0);
                    return pixels;
                }
            }
            behind.Close();
            var apart = open[0].Zip(open[1], (a, b) => Math.Abs(a - b)).ToList();
            foreach (var (name, pixels) in new[] { ("WPF", open[0]), ("Windows", open[1]) })
            {
                var green = pixels.Where((_, i) => i % 4 == 1).Select(v => (double)v).ToList();
                var mean = green.Average();
                output.WriteLine($"{pattern} by {name}: mean green {mean:0.00}, spread {Math.Sqrt(green.Average(v => (v - mean) * (v - mean))):0.00}");
            }
            output.WriteLine($"{pattern}, of 255: mean difference {apart.Average():0.000}, most {apart.Max()}, values more than 8 apart {apart.Count(d => d > 8) * 100.0 / apart.Count:0.000}%");
        });
    }

    [Theory]
    [MemberData(nameof(Looks))]
    public void Every_part_of_a_choppy_glow_can_be_held_still(ScreenGlowPattern pattern, bool repeat) => StaThread.Run(() =>
    {
        foreach (var speed in new[] { 0.25, 1, 3 })
        {
            // Throws if Windows has no way to hold one of the animations.
            var window = new CompositionGlowWindow(OffScreen, ScreenBorder.Composed(Color, pattern, repeat, speed, (int)ScreenCorners.All)!, choppy: true);
            Assert.True(window.HoldsLook);
            window.Close();
        }
    });

    /// <summary>Closing what holds the parts still once ended the whole process, a moment after one of the next glows opened.</summary>
    [Fact]
    public void Choppy_glows_can_come_and_go() => StaThread.Run(() =>
    {
        for (var i = 0; i < 40; i++)
        {
            var window = new CompositionGlowWindow(OffScreen, ScreenBorder.Composed(Color, Moved[i % Moved.Length], true, 1, (int)ScreenCorners.All)!, choppy: true);
            Wait(80);
            window.Close();
        }
    });

    [Fact]
    public void A_choppy_look_opens_a_choppy_window() => StaThread.Run(() =>
    {
        foreach (var choppy in new[] { false, true })
        {
            var window = FlashService.Composed(OffScreen, Color, Look with { Choppy = choppy });
            Assert.Equal(choppy, window?.IsChoppy);
            window!.Close();
        }
    });

    [Fact]
    public void Parts_with_rounds_of_different_lengths_step_at_the_same_moments()
    {
        PlayTime[] parts = [new(0.33, 0, true), new(1.7, 0, true), new(7.123, 0, true), new(83.3, 0, true), new(2.31, 0, false), new(1.07, 0.415, false)];
        foreach (var part in parts)
        {
            double Progress(int step) => part.Forever ? step * part.ShareOfStep % 1 : Math.Clamp((step - part.WaitSteps) * part.ShareOfStep, 0, 1);
            for (var step = 0; step <= 60 * PlayTime.StepsPerSecond; step += 7)
            {
                // Exactly where the smooth glow is at that moment, also after a minute.
                var moment = step / 20.0;
                var smooth = part.Forever ? moment / part.Seconds % 1 : Math.Clamp((moment - part.Wait) / part.Seconds, 0, 1);
                Assert.True(Math.Abs(smooth - Progress(step)) is < 1e-9 or > 1 - 1e-9, $"{part} at step {step}");
            }
        }
    }

    /// <summary>
    /// Opt-in (MAPLEOVERLAY_LIVE_STEPS=1): shows each choppy glow over a dark window in the corner of the primary screen for about a second and
    /// watches the screen: the picture may only change 20 times a second, all parts together.
    /// </summary>
    [Fact]
    public void Choppy_glows_step_together_on_the_screen()
    {
        if (Environment.GetEnvironmentVariable("MAPLEOVERLAY_LIVE_STEPS") != "1")
        {
            return;
        }
        StaThread.Run(() =>
        {
            var place = new PixelRect(0, 0, 640, 360);
            var behind = new AlertWindow { Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(20, 30, 50)) };
            behind.PlaceInPixels(place);
            behind.Show();
            behind.PlaceInPixels(place);
            var wrong = new List<string>();
            foreach (var (pattern, choppy, speed) in Moved.Select((p, i) => (p, true, new[] { 1, 0.7, 1.3 }[i % 3])).Append((ScreenGlowPattern.Rain, false, 1)))
            {
                var window = new CompositionGlowWindow(place, ScreenBorder.Composed(Color, pattern, true, speed, (int)ScreenCorners.All)!, choppy);
                window.Fade(new DoubleAnimation(0.8, 0.8, TimeSpan.FromMilliseconds(1)));
                Wait(pattern == ScreenGlowPattern.CinemaBars ? 50 : 300); // the bars only move at first
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var changes = new List<double>();
                var (last, shots) = (Array.Empty<byte>(), 0);
                while (clock.ElapsedMilliseconds < 1000)
                {
                    var pixels = new byte[place.Width * place.Height * 4];
                    Shot(place).CopyPixels(pixels, place.Width * 4, 0);
                    shots++;
                    if (last.Length > 0 && !pixels.AsSpan().SequenceEqual(last))
                    {
                        changes.Add(clock.Elapsed.TotalMilliseconds);
                    }
                    last = pixels;
                }
                window.Close();
                var gaps = changes.Zip(changes.Skip(1), (a, b) => b - a).ToList();
                var line = $"{pattern}{(choppy ? "" : ", smooth")} at {speed}: {shots} looks, {changes.Count} changes, {(gaps.Count > 0 ? gaps.Min() : 0):0} to {(gaps.Count > 0 ? gaps.Max() : 0):0} ms apart";
                output.WriteLine(line);
                // Counted, not timed: a look at the screen can come late. A part with steps of its own would make more changes.
                if (choppy ? changes.Count is < 5 or > 21 : changes.Count < 40)
                {
                    wrong.Add(line);
                }
            }
            behind.Close();
            Assert.Empty(wrong);
        });
    }

    internal static void Wait(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    internal static BitmapSource Shot(PixelRect place)
    {
        using var bitmap = new System.Drawing.Bitmap(place.Width, place.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        using (var graphics = System.Drawing.Graphics.FromImage(bitmap))
        {
            graphics.CopyFromScreen(place.X, place.Y, 0, 0, bitmap.Size);
        }
        var data = bitmap.LockBits(new System.Drawing.Rectangle(default, bitmap.Size), System.Drawing.Imaging.ImageLockMode.ReadOnly, bitmap.PixelFormat);
        try
        {
            return BitmapSource.Create(place.Width, place.Height, 96, 96, PixelFormats.Bgr32, null, data.Scan0, data.Stride * place.Height, data.Stride);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }
}
