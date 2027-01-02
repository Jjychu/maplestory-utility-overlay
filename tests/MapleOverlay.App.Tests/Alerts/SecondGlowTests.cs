using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using MapleOverlay.App.Alerts;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.App.Tests.Alerts;

public class SecondGlowTests
{
    private static readonly TimeSpan Two = TimeSpan.FromSeconds(2);

    private static ScreenGlowOptions Second(ScreenGlowPattern pattern, int milliseconds = 3000) =>
        new() { Enabled = true, Pattern = pattern, Milliseconds = milliseconds };

    [Fact]
    public void A_frame_and_an_effect_combine()
    {
        var look = ScreenGlowLimits.Combine(new ScreenGlowLook(ScreenGlowPattern.Edges, Hold: true), 2000, Two, Second(ScreenGlowPattern.Rain));

        Assert.True(look.Second!.Look.Hold);
        Assert.Equal(TimeSpan.FromSeconds(3), look.Second.Length);
    }

    [Fact]
    public void A_plain_glow_goes_with_two_layers_but_not_with_another_plain_one()
    {
        var second = Second(ScreenGlowPattern.Rain);
        second.EnsureThird().Pattern = ScreenGlowPattern.WholeScreen;
        second.Third!.Enabled = true;

        var look = ScreenGlowLimits.Combine(new ScreenGlowLook(ScreenGlowPattern.CinemaBars), 2000, Two, second);

        Assert.Equal(ScreenGlowPattern.Rain, look.Second!.Look.Pattern);
        Assert.Equal(ScreenGlowPattern.WholeScreen, look.Second.Look.Second!.Look.Pattern);
        Assert.Null(ScreenGlowLimits.Combine(new ScreenGlowLook(ScreenGlowPattern.Edges), 2000, Two, Second(ScreenGlowPattern.Vignette)).Second);
        var loaded = JsonSerializer.Deserialize<ScreenGlowOptions>(JsonSerializer.Serialize(second))!;
        Assert.Equal(second.Signature(), loaded.Signature());
        Assert.Equal(second.Signature(), second.Clone().Signature());
    }

    [Fact]
    public void A_switched_off_second_layer_is_left_out()
    {
        var second = Second(ScreenGlowPattern.Rain);
        second.Enabled = false;

        Assert.Null(ScreenGlowLimits.Combine(new ScreenGlowLook(), 2000, Two, second).Second);
    }

    [Fact]
    public void The_second_layer_is_saved_and_copied()
    {
        var options = Second(ScreenGlowPattern.Fireflies);

        var loaded = JsonSerializer.Deserialize<ScreenGlowOptions>(JsonSerializer.Serialize(options))!;

        Assert.Equal(options.Signature(), loaded.Signature());
        Assert.Equal(options.Signature(), options.Clone().Signature());
    }

    [Theory]
    [InlineData(ScreenGlowPattern.Rain)]
    [InlineData(ScreenGlowPattern.Fireflies)]
    [InlineData(ScreenGlowPattern.CinemaBars)]
    public void A_pattern_built_at_another_speed_still_moves(ScreenGlowPattern pattern)
    {
        StaThread.Run(() =>
        {
            var root = ScreenBorder.Build(AlertColor.DefaultGlow, pattern, speed: 2);
            root.Measure(new System.Windows.Size(640, 360));
            root.Arrange(new Rect(0, 0, 640, 360));
            root.UpdateLayout();

            Assert.True(AlertAnimations.AnyAnimated(root));
        });
    }

    [Fact]
    public void Each_tab_adds_and_drops_its_own_layer()
    {
        StaThread.Run(() =>
        {
            var glow = new Glow { Pattern = ScreenGlowPattern.Rain };
            var view = new ScreenGlowOptionsView(glow, new Recent());
            view.Pick(1);
            view.Use(true);
            view.Pick(ScreenGlowOptionsView.GlowTab);
            view.Use(true);

            Assert.True(glow.Layer.Enabled && glow.Layer.Third!.Enabled);
            Assert.False(ScreenGlowLimits.IsBasic(glow.Layer.Pattern));
            Assert.True(ScreenGlowLimits.IsBasic(glow.Layer.Third!.Pattern));

            view.Use(false);

            Assert.False(glow.Layer.Third!.Enabled);
            Assert.True(glow.Layer.Enabled);
        });
    }

    [Fact]
    public void Applying_a_preset_fills_the_panel_and_names_it()
    {
        StaThread.Run(() =>
        {
            var presets = new ScreenEffectPresets(new MapleOverlay.TestSupport.InMemorySettingsSection(), []);
            var saved = new Glow { Pattern = ScreenGlowPattern.Aurora, Milliseconds = 4500 };
            saved.Layer.Enabled = true;
            presets.Save("Mine", saved);
            var glow = new Glow();
            var view = new ScreenGlowOptionsView(glow, new Recent(), presets);

            view.ApplyPreset(presets.Own[0]);

            Assert.Equal((ScreenGlowPattern.Aurora, 4500, true), (glow.Pattern, glow.Milliseconds, glow.Layer.Enabled));
            Assert.True(presets.Own[0].Matches(glow));
        });
    }

    [Fact]
    public void The_players_presets_are_listed_newest_first_above_the_ready_made_ones_and_only_they_can_be_managed()
    {
        StaThread.Run(() =>
        {
            var presets = new ScreenEffectPresets(new MapleOverlay.TestSupport.InMemorySettingsSection(), [new ScreenEffectPreset { Name = "Shipped" }]);
            presets.Save("Older", new Glow());
            presets.Save("Newer", new Glow());

            var view = new ScreenGlowOptionsView(new Glow(), new Recent(), presets);
            var manager = new PresetManagerDialog(presets, _ => { });

            Assert.Equal(["Newer", "Older", "Shipped"], view.PresetNames);
            Assert.Equal(["Newer", "Older"], manager.Rows.Children.Cast<DockPanel>().Select(row => row.Children.OfType<TextBlock>().Single().Text));
            manager.Close();
        });
    }

    [Fact]
    public void Only_the_motions_with_cycles_can_be_counted_and_what_follows_is_picked_once_they_are()
    {
        StaThread.Run(() =>
        {
            var glow = new Glow { Motion = ScreenGlowMotion.Heartbeat };
            var view = new ScreenGlowOptionsView(glow, new Recent());

            Assert.Equal((true, false, false), (view.OffersRepeats, view.OffersAfter, view.OffersRampTime));
            view.PickCycles(2);
            Assert.Equal(2, glow.Cycles);
            Assert.Equal((true, true, false), (view.OffersRepeats, view.OffersAfter, view.OffersRampTime));
            view.PickAfter(ScreenGlowAfter.RampDown);
            Assert.Equal(ScreenGlowAfter.RampDown, glow.After);
            Assert.True(view.OffersRampTime);

            if (Environment.GetEnvironmentVariable("MAPLEOVERLAY_RENDER_DIR") is { Length: > 0 } folder)
            {
                var host = new Grid { Children = { view } };
                host.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/MapleOverlay;component/Theme/Theme.xaml", UriKind.Relative) });
                host.SetResourceReference(Panel.BackgroundProperty, "Theme.Bg");
                host.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Theme.Text");
                host.Measure(new Size(502, 600));
                host.Arrange(new Rect(0, 0, 502, host.DesiredSize.Height));
                host.UpdateLayout();
                var picture = new System.Windows.Media.Imaging.RenderTargetBitmap(753, (int)(host.ActualHeight * 1.5), 144, 144, System.Windows.Media.PixelFormats.Pbgra32);
                picture.Render(host);
                var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder { Frames = { System.Windows.Media.Imaging.BitmapFrame.Create(picture) } };
                using var file = System.IO.File.Create(System.IO.Path.Combine(folder, "opacity-once.png"));
                encoder.Save(file);
            }

            glow.Motion = ScreenGlowMotion.Wander;
            view.Pick(ScreenGlowOptionsView.GlowTab);
            Assert.Equal((false, false), (view.OffersRepeats, view.OffersRampTime));
        });
    }

    [Fact]
    public void The_particles_place_is_picked_for_the_patterns_that_have_one()
    {
        StaThread.Run(() =>
        {
            var glow = new Glow { Pattern = ScreenGlowPattern.Rain };
            var view = new ScreenGlowOptionsView(glow, new Recent());

            Assert.Equal((true, ScreenGlowArea.WholeScreen), (view.OffersArea, view.AreaShown));
            view.PickArea(ScreenGlowArea.Edges);
            Assert.Equal((ScreenGlowArea.Edges, ScreenGlowArea.Edges), (glow.Area, view.AreaShown));
            Picture(view, "particles-edges.png");
            view.PickArea(ScreenGlowArea.WholeScreen);
            Assert.Equal((ScreenGlowArea.Own, ScreenGlowArea.WholeScreen), (glow.Area, view.AreaShown));
            Picture(view, "particles-whole.png");

            glow.Pattern = ScreenGlowPattern.Fireflies;
            view.Pick(0);
            Assert.Equal(ScreenGlowArea.Edges, view.AreaShown); // where they have always been
            glow.Pattern = ScreenGlowPattern.Aurora;
            view.Pick(0);
            Assert.False(view.OffersArea);
        });
    }

    [Fact]
    public void Smooth_or_choppy_is_picked_for_each_layer_that_windows_moves()
    {
        StaThread.Run(() =>
        {
            var glow = new Glow { Pattern = ScreenGlowPattern.Rain };
            glow.Layer.Enabled = true;
            glow.Layer.Pattern = ScreenGlowPattern.Aurora;
            var view = new ScreenGlowOptionsView(glow, new Recent());
            view.Pick(0);

            Assert.Equal((true, false), (view.OffersChoppy, view.ChoppyShown));
            Picture(view, "movement-smooth.png");
            view.PickChoppy(true);
            Assert.Equal((true, true, false), (glow.Choppy, view.ChoppyShown, glow.Layer.Choppy));
            Picture(view, "movement-choppy.png");
            view.PickChoppy(true);
            Assert.True(glow.Choppy); // the one already lit
            view.Pick(1);
            Assert.Equal((true, false), (view.OffersChoppy, view.ChoppyShown));

            glow.Pattern = ScreenGlowPattern.SpeedLines; // WPF draws it
            view.Pick(0);
            Assert.False(view.OffersChoppy);
        });
    }

    private static void Picture(ScreenGlowOptionsView view, string name)
    {
        if (Environment.GetEnvironmentVariable("MAPLEOVERLAY_RENDER_DIR") is not { Length: > 0 } folder)
        {
            return;
        }
        var host = new Grid { Children = { view } };
        host.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/MapleOverlay;component/Theme/Theme.xaml", UriKind.Relative) });
        host.SetResourceReference(Panel.BackgroundProperty, "Theme.Bg");
        host.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Theme.Text");
        host.Measure(new Size(640, 900));
        host.Arrange(new Rect(0, 0, 640, host.DesiredSize.Height));
        host.UpdateLayout();
        var picture = new System.Windows.Media.Imaging.RenderTargetBitmap(1280, (int)(host.ActualHeight * 2), 192, 192, System.Windows.Media.PixelFormats.Pbgra32);
        picture.Render(host);
        host.Children.Clear();
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder { Frames = { System.Windows.Media.Imaging.BitmapFrame.Create(picture) } };
        using var file = System.IO.File.Create(System.IO.Path.Combine(folder, name));
        encoder.Save(file);
    }

    [Fact]
    public void Dropping_the_first_layer_moves_another_into_its_place()
    {
        StaThread.Run(() =>
        {
            var glow = new Glow { Pattern = ScreenGlowPattern.CinemaBars };
            glow.Layer.Enabled = true;
            glow.Layer.Pattern = ScreenGlowPattern.Aurora;
            glow.Layer.Milliseconds = 4500;
            var view = new ScreenGlowOptionsView(glow, new Recent());
            view.Pick(0);
            view.Use(false);

            Assert.False(glow.Layer.Enabled);
            Assert.Equal((ScreenGlowPattern.Aurora, 4500), (glow.Pattern, glow.Milliseconds));
        });
    }

    [Fact]
    public void The_timeline_blocks_grow_darker_through_a_fade_in_and_fade_out_again()
    {
        StaThread.Run(() =>
        {
            var layer = new ScreenGlowOptions { Intensity = 1, Milliseconds = 8000, FadeInMilliseconds = 2000, FadeMilliseconds = 1000 };

            var blocks = ScreenGlowTimeline.Blocks(layer, 0, 0.25);

            Assert.Equal(32, blocks.Length);
            Assert.True(blocks[0] < blocks[4] && blocks[4] < blocks[12]);
            Assert.Equal(1, blocks[12]);
            Assert.True(blocks[^1] < blocks[^4]);
        });
    }

    [Theory]
    [InlineData(15, 4)]
    [InlineData((int)(ScreenCorners.TopLeft | ScreenCorners.BottomRight), 2)]
    [InlineData(0, 4)]
    public void Corner_blooms_open_only_in_the_chosen_corners(int chosen, int corners)
    {
        StaThread.Run(() =>
        {
            var options = new ScreenGlowOptions { Pattern = ScreenGlowPattern.CornerBlooms, Corners = chosen };
            var root = ScreenBorder.Build(AlertColor.DefaultGlow, options.Pattern, corners: options.Corners);
            root.Measure(new System.Windows.Size(640, 360));
            root.Arrange(new Rect(0, 0, 640, 360));
            root.UpdateLayout();

            Assert.Equal(corners * ScreenBorder.BloomsPerCorner, Count<System.Windows.Shapes.Path>(root));
        });
    }

    private static int Count<T>(DependencyObject root) =>
        (root is T ? 1 : 0) + Enumerable.Range(0, System.Windows.Media.VisualTreeHelper.GetChildrenCount(root))
            .Sum(i => Count<T>(System.Windows.Media.VisualTreeHelper.GetChild(root, i)));

    // A first layer with a second one to add, as a skill has.
    private sealed class Glow : IScreenGlowChoice
    {
        public ScreenGlowOptions Layer { get; } = new();

        private readonly ScreenGlowOptions _first = new();

        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged { add { } remove { } }

        public ScreenGlowOptions? Second => Layer;

        public string GlowColor { get => _first.GlowColor; set => _first.GlowColor = value; }

        public ScreenGlowPattern Pattern { get => _first.Pattern; set => _first.Pattern = value; }

        public ScreenGlowMotion Motion { get => _first.Motion; set => _first.Motion = value; }

        public double Intensity { get => _first.Intensity; set => _first.Intensity = value; }

        public int Milliseconds { get => _first.Milliseconds; set => _first.Milliseconds = value; }

        public int FadeMilliseconds { get => _first.FadeMilliseconds; set => _first.FadeMilliseconds = value; }

        public int FadeInMilliseconds { get => _first.FadeInMilliseconds; set => _first.FadeInMilliseconds = value; }

        public int PatternSpeed { get => _first.PatternSpeed; set => _first.PatternSpeed = value; }

        public int MotionSpeed { get => _first.MotionSpeed; set => _first.MotionSpeed = value; }
        public int Cycles { get => _first.Cycles; set => _first.Cycles = value; }
        public ScreenGlowAfter After { get => _first.After; set => _first.After = value; }

        public int RampMilliseconds { get => _first.RampMilliseconds; set => _first.RampMilliseconds = value; }

        public int BarPercent { get => _first.BarPercent; set => _first.BarPercent = value; }

        public bool Repeat { get => _first.Repeat; set => _first.Repeat = value; }

        public int Corners { get => _first.Corners; set => _first.Corners = value; }

        public ScreenGlowArea Area { get => _first.Area; set => _first.Area = value; }

        public bool Choppy { get => _first.Choppy; set => _first.Choppy = value; }
    }

    private sealed class Recent : IRecentColors
    {
        public List<string> RecentColors { get; set; } = [];

        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged { add { } remove { } }

        public void RememberColor(string color)
        {
        }
    }
}
