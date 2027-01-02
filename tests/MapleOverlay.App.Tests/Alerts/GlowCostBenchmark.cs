using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using MapleOverlay.App.Alerts;
using MapleOverlay.App.Overlay;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;
using MapleOverlay.Core.Diagnostics;
using MapleOverlay.TestSupport;
using Xunit.Abstractions;

namespace MapleOverlay.App.Tests.Alerts;

/// <summary>
/// What showing glows costs: the CPU of the process, its UI thread and WPF's render thread while each glow is up (the
/// steady part, not its start), and the UI thread time to start one, with the game area at 2560x1440. Every scene is
/// measured in several rounds, one after the other, and printed as the median with the lowest and highest. The number of pictures WPF hands over and of pixels changed don't depend on what else runs. Opt-in (it
/// shows real click-through windows over the primary screen), only meaningful in Release and best with the game closed:
/// <c>MAPLEOVERLAY_BENCH=1 dotnet test tests/MapleOverlay.App.Tests -c Release --filter "FullyQualifiedName~GlowCostBenchmark" --logger "console;verbosity=detailed"</c>.
/// <c>MAPLEOVERLAY_BENCH_ONLY</c> (parts of scenes' names, with <c>;</c> between them) and <c>MAPLEOVERLAY_BENCH_ROUNDS</c> make a run shorter or steadier.
/// </summary>
public class GlowCostBenchmark(ITestOutputHelper output)
{
    private const int MeasureMilliseconds = 1200;
    private const int SettleMilliseconds = 900; // past the opening flash some styles have

    private static bool Enabled => Environment.GetEnvironmentVariable("MAPLEOVERLAY_BENCH") == "1";
    private static string Only => Environment.GetEnvironmentVariable("MAPLEOVERLAY_BENCH_ONLY") ?? "";
    private static int Rounds => int.TryParse(Environment.GetEnvironmentVariable("MAPLEOVERLAY_BENCH_ROUNDS"), out var n) && n > 0 ? n : 3;

    private static readonly PixelRect Screen = new(0, 0, 2560, 1440);
    private static readonly AlertColor Gold = new(255, 200, 0);
    private static readonly TimeSpan Long = TimeSpan.FromMinutes(1);

    /// <summary>Something to show and measure: <paramref name="Show"/> puts it up and returns how to take it down.</summary>
    private sealed record Scene(string Name, Func<Action> Show, string? StartPart = null)
    {
        public int Settle { get; init; } = SettleMilliseconds;
        public int Length { get; init; } = MeasureMilliseconds;
    }

    /// <summary>The glows as the app shows them.</summary>
    [Fact]
    public void Glows() => Run((flash, _) =>
    {
        var scenes = new List<Scene>
        {
            new("nothing", () => () => { }),
            new("idle layered window 2560x1440", () => Still(Screen)),
        };
        foreach (var (style, _) in GlowStyles.All)
        {
            scenes.Add(Cells(flash, style, 1));
        }
        foreach (var style in new[] { GlowStyle.SoftGlow, GlowStyle.Radiate, GlowStyle.Orbit })
        {
            scenes.Add(Cells(flash, style, 4));
        }
        foreach (var pattern in Enum.GetValues<ScreenGlowPattern>())
        {
            scenes.Add(ScreenGlow(flash, pattern, ScreenGlowMotion.Steady));
        }
        foreach (var motion in Enum.GetValues<ScreenGlowMotion>().Except([ScreenGlowMotion.Steady]))
        {
            scenes.Add(ScreenGlow(flash, ScreenGlowPattern.Edges, motion));
        }
        scenes.Add(ScreenGlow(flash, ScreenGlowPattern.Vignette, ScreenGlowMotion.Pulse));
        scenes.Add(ScreenGlow(flash, ScreenGlowPattern.SparkleEdge, ScreenGlowMotion.Pulse));
        return scenes;
    });

    /// <summary>The first moments of a Radiate glow, with its white flash, clearing tint and ring fading in.</summary>
    [Fact]
    public void Openings() => Run((flash, _) =>
    [
        .. new[] { 1, 4 }.Select(count => Cells(flash, GlowStyle.Radiate, count)).Select(s => s with { Name = s.Name + ", opening", Settle = 0, Length = 800 }),
    ]);

    /// <summary>
    /// The screen glows that Windows moves against the same ones drawn by WPF: while the blossoms open, once they are open, and
    /// opening again and again.
    /// </summary>
    [Fact]
    public void Composition() => Run((flash, _) =>
    [
        new("nothing", () => () => { }) { Length = 2700 },
        .. new[] { false, true }.SelectMany(composed => (Scene[])
        [
            Blooms(flash, composed, "opening", repeat: false) with { Settle = 0, Length = 2700 },
            Blooms(flash, composed, "open", repeat: false) with { Settle = 3000 },
            Blooms(flash, composed, "repeating", repeat: true) with { Length = 3400 },
            Sand(flash, composed, "with its start") with { Settle = 0, Length = 2000 },
            Sand(flash, composed, "up") with { Length = 2500 },
            Composable(flash, composed, ScreenGlowPattern.Sandstorm, "Both (Corner blooms and Sandstorm)", "up", repeat: true, ScreenGlowPattern.CornerBlooms) with { Length = 3400 },
            .. new[]
            {
                ScreenGlowPattern.Rain, ScreenGlowPattern.Embers, ScreenGlowPattern.Aurora, ScreenGlowPattern.SparkleEdge, ScreenGlowPattern.Scanline,
                ScreenGlowPattern.PetalFall, ScreenGlowPattern.Fireflies, ScreenGlowPattern.Fireworks, ScreenGlowPattern.CinemaBars,
            }.Select(p => Composable(flash, composed, p, p.ToString(), "up", repeat: true) with { Length = 2500 }),
        ]),
    ]);

    /// <summary>The moving screen glows that WPF still draws: once up, and as they draw in for those that then hold still.</summary>
    [Fact]
    public void Drawn() => Run((flash, _) =>
    [
        new("nothing", () => () => { }) { Length = 2000 },
        .. Enum.GetValues<ScreenGlowPattern>()
            .Where(p => !ScreenBorder.IsStill(p) && ScreenBorder.Composed(Gold, p, false, 1, (int)ScreenCorners.All) is null)
            .SelectMany(p => (Scene[])(Sketches.SettleSeconds(p) is { } settle
                ?
                [
                    Composable(flash, false, p, p.ToString(), "opening", repeat: false) with { Settle = 0, Length = (int)(settle * 1000) },
                    Composable(flash, false, p, p.ToString(), "holding still", repeat: false) with { Settle = 2000 },
                ]
                : [Composable(flash, false, p, p.ToString(), "up", repeat: false) with { Length = 2000 }])),
    ]);

    /// <summary>The sketched looks that Windows moves against the same ones by WPF, for about a whole round of those that burst.</summary>
    [Fact]
    public void Sketched() => Run((flash, _) =>
    [
        new("nothing", () => () => { }) { Length = 2000 },
        .. Enum.GetValues<ScreenGlowPattern>()
            .Where(p => Sketches.Moved(Gold, p, (int)ScreenCorners.All) is not null)
            .SelectMany(p => new[] { false, true }.Select(composed =>
                Composable(flash, composed, p, p.ToString(), "up", repeat: false) with { Settle = 300, Length = 3200 })),
    ]);

    /// <summary>A few glows that Windows moves, as smooth as they go and choppy.</summary>
    [Fact]
    public void Choppy() => Run((flash, _) =>
    [
        new("nothing", () => () => { }) { Length = 2000 },
        .. new[] { ScreenGlowPattern.Rain, ScreenGlowPattern.Bloom, ScreenGlowPattern.PetalGust, ScreenGlowPattern.Sandstorm }
            .SelectMany(p => new[] { false, true }.Select(choppy =>
                Composable(flash, true, p, p.ToString(), choppy ? "choppy" : "smooth", repeat: false, choppy: choppy) with { Settle = 300, Length = 2500 })),
    ]);

    private static Scene Sand(FlashService flash, bool composed, string part) => Composable(flash, composed, ScreenGlowPattern.Sandstorm, "Sandstorm", part, repeat: false);

    private static Scene Blooms(FlashService flash, bool composed, string part, bool repeat) => Composable(flash, composed, ScreenGlowPattern.CornerBlooms, "Corner blooms", part, repeat);

    private static Scene Composable(FlashService flash, bool composed, ScreenGlowPattern pattern, string name, string part, bool repeat, ScreenGlowPattern? under = null, bool choppy = false) => new($"{name} by {(composed ? "Windows" : "WPF")}, {part}", () =>
    {
        FlashService.UseComposition = composed;
        flash.FlashBorder(Gold, 0.8, Long, new ScreenGlowLook(pattern, FadeMilliseconds: 0, Repeat: repeat, Choppy: choppy,
            Second: under is { } other ? new ScreenGlowSecond(Gold, 0.8, Long, new ScreenGlowLook(other, FadeMilliseconds: 0, Repeat: repeat)) : null));
        return () =>
        {
            flash.CancelBorder();
            FlashService.UseComposition = true;
        };
    }, "screen-glow.start");

    /// <summary>Every banner style: its first 0.8 s with the entrance, and while it just stays.</summary>
    [Fact]
    public void Banners() => Run((_, _) =>
    [
        new("nothing", () => () => { }),
        .. Enum.GetValues<BannerStyle>().SelectMany(style => new[]
        {
            Banner(style) with { Name = $"banner {style}, opening", Settle = 0, Length = 800 },
            Banner(style),
        }),
    ]);

    private static Scene Banner(BannerStyle style) => new($"banner {style}, up", () =>
    {
        var settings = new InMemorySettingsSection(AlertSettings.SectionKey);
        settings.Set(new AlertSettings { BannerStyle = style, BannerSeconds = 5 });
        var banner = new BannerService(settings, () => Screen, Dispatcher.CurrentDispatcher, new BannerPosition(settings, new WidgetLayout(new InMemorySettingsSection("overlay-layout"))));
        banner.Show("Available", FakeTemplateImages.Solid(32, 32, 10, 120, 230), "bench");
        return () =>
        {
            banner.DismissAll();
            banner.Dispose();
        };
    }, "banner.show");

    /// <summary>What the cost follows: the window's area and the frame rate, changed separately, drawn by the graphics card and by the CPU.</summary>
    [Fact]
    public void Area_and_frame_rate() => Run((_, _) =>
    {
        var scenes = new List<Scene>();
        foreach (var mode in new[] { RenderMode.Default, RenderMode.SoftwareOnly })
        {
            foreach (var (w, h) in new[] { (2560, 1440), (2560, 720), (1280, 720), (640, 360), (112, 112) })
            {
                scenes.Add(new($"area {w}x{h} at 20 fps, {mode}", () => Pulsing(new PixelRect(0, 0, w, h), 20, mode)));
            }
            foreach (var fps in new[] { 10, 40, 60 })
            {
                scenes.Add(new($"rate {fps} fps at 2560x1440, {mode}", () => Pulsing(Screen, fps, mode)));
            }
        }
        return scenes;
    });

    /// <summary>Whether the CPU profile's own frame counter (<see cref="CompositionTarget.Rendering"/>) adds to what it measures.</summary>
    [Fact]
    public void The_profilers_frame_counter() => Run((flash, _) =>
    {
        EventHandler count = (_, _) => { };
        Scene Counted(Scene scene) => new(scene.Name + ", with the profiler's frame counter", () =>
        {
            CompositionTarget.Rendering += count;
            var stop = scene.Show();
            return () =>
            {
                stop();
                CompositionTarget.Rendering -= count;
            };
        });
        Scene[] scenes =
        [
            new("counter: nothing", () => () => { }), Cells(flash, GlowStyle.Radiate, 1), ScreenGlow(flash, ScreenGlowPattern.Edges, ScreenGlowMotion.Pulse),
            ScreenGlow(flash, ScreenGlowPattern.Rain, ScreenGlowMotion.Steady),
        ];
        return [.. scenes, .. scenes.Select(Counted)];
    });

    /// <summary>Whether the cost follows the window or only the part of it that changes: one part costs its own size, two apart cost the whole window.</summary>
    [Fact]
    public void Changed_part() => Run((_, _) =>
    [
        Changing("all of it", new Rect(0, 0, 2560, 1440)),
        Changing("112x112 in a corner", new Rect(0, 0, 112, 112)),
        Changing("112x112 in two corners", new Rect(0, 0, 112, 112), new Rect(2448, 1328, 112, 112)),
        Changing("a band along the top", new Rect(0, 0, 2560, 100)),
        Changing("a band along the top and one along the bottom", new Rect(0, 0, 2560, 100), new Rect(0, 1340, 2560, 100)),
        Changing("half of it", new Rect(0, 0, 2560, 720)),
    ]);

    private static Scene Changing(string name, params Rect[] parts) => new($"changing at 20 fps in a 2560x1440 window: {name}", () =>
    {
        var canvas = new Canvas();
        var window = new AlertWindow { Content = canvas };
        window.PlaceInPixels(Screen);
        window.Show();
        window.PlaceInPixels(Screen);
        canvas.LayoutTransform = new ScaleTransform(1 / window.PixelScale, 1 / window.PixelScale); // the parts are in pixels
        foreach (var part in parts)
        {
            var fill = new Rectangle { Width = part.Width, Height = part.Height, Fill = Brushes.Gold };
            Canvas.SetLeft(fill, part.X);
            Canvas.SetTop(fill, part.Y);
            canvas.Children.Add(fill);
            var breathe = new DoubleAnimation(0.1, 0.3, TimeSpan.FromMilliseconds(800)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever };
            Timeline.SetDesiredFrameRate(breathe, 20);
            fill.BeginAnimation(UIElement.OpacityProperty, breathe);
        }
        return window.Close;
    });

    /// <summary>Five icon glows at once, of the styles used most, by WPF and by Windows: as they open and once they are up.</summary>
    [Fact]
    public void Icons() => Run((flash, _) =>
    [
        new("nothing", () => () => { }) { Length = 2500 },
        .. new[] { false, true }.SelectMany(composed => (Scene[])
        [
            IconRow(flash, composed, "opening", Popular) with { Settle = 0, Length = 1000 },
            IconRow(flash, composed, "up", Popular) with { Length = 2500 },
        ]),
    ]);

    /// <summary>The same five while a screen glow that Windows moves is up, as at the start of a fight.</summary>
    [Fact]
    public void Icons_with_a_screen_glow() => Run((flash, _) =>
    [
        .. new bool?[] { null, false, true }.Select(composed => new Scene($"Sandstorm {composed switch { null => "alone", false => "and 5 icon glows by WPF", _ => "and 5 icon glows by Windows" }}", () =>
        {
            flash.FlashBorder(Gold, 0.7, Long, new ScreenGlowLook(ScreenGlowPattern.Sandstorm));
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background); // it opens now, before the switch
            var stop = composed is { } by ? IconRow(flash, by, "", Popular).Show() : () => { };
            return () =>
            {
                stop();
                flash.CancelBorder();
            };
        }) { Length = 2500 }),
    ]);

    /// <summary>Every icon glow that Windows moves, five of the same at once, by WPF and by Windows.</summary>
    [Fact]
    public void Icon_styles() => Run((flash, _) =>
    [
        .. Enum.GetValues<GlowStyle>()
            .Where(s => GlowVisuals.Composed(s, Gold, GlowLayout.For(Screen, new ClientRect(0, 0, 56, 56), s)!.Value, new ClientRect(0, 0, 56, 56)) is not null)
            .SelectMany(s => new[] { false, true }.Select(composed => IconRow(flash, composed, $"{s}", [s, s, s, s, s]) with { Settle = 300, Length = 1500 })),
    ]);

    private static readonly GlowStyle[] Popular = [GlowStyle.ClashingSteel, GlowStyle.Sparkle, GlowStyle.ConfettiBurst, GlowStyle.ShineSweep, GlowStyle.Orbit];

    private static Scene IconRow(FlashService flash, bool composed, string name, GlowStyle[] styles) => new($"5 icon glows by {(composed ? "Windows" : "WPF")}, {name}", () =>
    {
        FlashService.UseComposition = composed;
        for (var i = 0; i < styles.Length; i++)
        {
            flash.Flash(new ClientRect(1500 + i * 70, 1300, 56, 56), Gold, styles[i], $"skill-{i}", Long);
        }
        return () =>
        {
            FlashService.UseComposition = true;
            for (var i = 0; i < styles.Length; i++)
            {
                flash.Cancel($"skill-{i}");
            }
        };
    }, "glow.start");

    private static Scene Cells(FlashService flash, GlowStyle style, int count) => new($"{count} cell glow{(count > 1 ? "s" : "")}, {style}", () =>
    {
        for (var i = 0; i < count; i++)
        {
            flash.Flash(new ClientRect(1500 + i * 70, 1300, 56, 56), Gold, style, $"skill-{i}", Long);
        }
        return () =>
        {
            for (var i = 0; i < count; i++)
            {
                flash.Cancel($"skill-{i}");
            }
        };
    }, "glow.start");

    private static Scene ScreenGlow(FlashService flash, ScreenGlowPattern pattern, ScreenGlowMotion motion) => new($"screen glow, {pattern}, {motion}", () =>
    {
        flash.FlashBorder(Gold, 0.7, Long, new ScreenGlowLook(pattern, motion, FadeMilliseconds: 500, RampMilliseconds: motion == ScreenGlowMotion.Ramp ? 10000 : null));
        return flash.CancelBorder;
    }, "screen-glow.start");

    private static Action Still(PixelRect bounds)
    {
        var window = Window(bounds, RenderMode.Default, out _);
        return window.Close;
    }

    /// <summary>A plain see-through colour over the whole window, breathing at <paramref name="fps"/>.</summary>
    private static Action Pulsing(PixelRect bounds, int fps, RenderMode mode)
    {
        var window = Window(bounds, mode, out var fill);
        var breathe = new DoubleAnimation(0.1, 0.3, TimeSpan.FromMilliseconds(800)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever };
        Timeline.SetDesiredFrameRate(breathe, fps);
        fill.BeginAnimation(UIElement.OpacityProperty, breathe);
        return window.Close;
    }

    private static AlertWindow Window(PixelRect bounds, RenderMode mode, out Rectangle fill)
    {
        fill = new Rectangle { Fill = Brushes.Gold, Opacity = 0.1 };
        var window = new AlertWindow { Content = fill };
        window.PlaceInPixels(bounds);
        HwndSource.FromHwnd(window.EnsureHandle())!.CompositionTarget.RenderMode = mode;
        window.Show();
        window.PlaceInPixels(bounds);
        return window;
    }

    private void Run(Func<FlashService, GlowCpuMeter, IReadOnlyList<Scene>> build)
    {
        if (!Enabled)
        {
            return;
        }
        StaThread.Run(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            var settings = new InMemorySettingsSection(AlertSettings.SectionKey);
            var flash = new FlashService(settings, () => Screen, dispatcher);
            using var meter = new GlowCpuMeter(dispatcher);
            using var gpu = new GpuMeter();
            PerfProbe.Reset();
            PerfProbe.Enabled = true;
            try
            {
                var game = Process.GetProcessesByName("MapleStory").Length > 0;
                output.WriteLine($"rendering tier {RenderCapability.Tier >> 16} (2 is a full graphics card), {Rounds} rounds{(game ? ". The game is running: the CPU numbers are noisier" : "")}");
                var scenes = build(flash, meter).Where(s => Only.Split(';').Any(part => s.Name.Contains(part, StringComparison.OrdinalIgnoreCase))).ToList();
                var results = scenes.ToDictionary(s => s.Name, _ => new List<GlowCpu>());
                var starts = scenes.ToDictionary(s => s.Name, _ => new List<double>());
                var cards = scenes.ToDictionary(s => s.Name, _ => new List<(double Own, double Compositor, double CompositorCpu)>());
                Still(Screen)(); // the first window of all is much slower
                meter.Pump(1000);
                for (var round = 0; round < Rounds; round++)
                {
                    foreach (var scene in scenes)
                    {
                        PerfProbe.Drain();
                        var stop = scene.Show();
                        if (scene.Settle > 0)
                        {
                            meter.Pump(scene.Settle);
                        }
                        gpu.Start();
                        results[scene.Name].Add(meter.Measure(scene.Length));
                        cards[scene.Name].Add(gpu.Stop());
                        stop();
                        meter.Pump(150);
                        if (PerfProbe.Drain().FirstOrDefault(p => p.Part == scene.StartPart) is { Count: > 0 } start)
                        {
                            starts[scene.Name].Add(start.TotalMs);
                        }
                    }
                }
                output.WriteLine("| Scene | Process % | UI thread % | Render thread % | dwm % | WPF passes/s | Pictures/s | Million pixels/s | Strength changes/s | Start ms | Graphics card %, own | Graphics card %, dwm |");
                output.WriteLine("|---|---|---|---|---|---|---|---|---|---|---|---|");
                foreach (var scene in scenes)
                {
                    var r = results[scene.Name];
                    output.WriteLine($"| {scene.Name} | {Spread(r.Select(x => x.Process))} | {Spread(r.Select(x => x.Ui))} | {Spread(r.Select(x => x.Render))} "
                        + $"| {Spread(cards[scene.Name].Select(c => c.CompositorCpu))} | {Spread(r.Select(x => x.Passes))} | {Spread(r.Select(x => x.Pictures))} | {Spread(r.Select(x => x.Pixels))} | {Spread(r.Select(x => x.Strengths))} | {Spread(starts[scene.Name])} | {Spread(cards[scene.Name].Select(c => c.Own))} | {Spread(cards[scene.Name].Select(c => c.Compositor))} |");
                }
            }
            finally
            {
                PerfProbe.Enabled = false;
                PerfProbe.Reset();
                dispatcher.InvokeShutdown();
            }
        });
    }

    private static string Spread(IEnumerable<double> values)
    {
        var sorted = values.Where(double.IsFinite).Order().ToList();
        return sorted.Count == 0 ? "-" : string.Create(CultureInfo.InvariantCulture, $"{sorted[sorted.Count / 2]:0.0} ({sorted[0]:0.0}-{sorted[^1]:0.0})");
    }
}
