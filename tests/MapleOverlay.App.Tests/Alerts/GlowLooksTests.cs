using System.Windows.Media;
using MapleOverlay.App.Alerts;
using MapleOverlay.App.Overlay;
using MapleOverlay.Core;
using MapleOverlay.Core.Alerts;

namespace MapleOverlay.App.Tests.Alerts;

public class GlowLooksTests
{
    [Fact]
    public void Aurora_bands_shift_the_hue_of_a_coloured_glow_either_way()
    {
        var gold = Color.FromRgb(255, 208, 30);
        var (h0, _, _) = ScreenBorder.ToHsl(gold);
        var (down, _, _) = ScreenBorder.ToHsl(ScreenBorder.AuroraBand(gold, 0));
        var (same, _, _) = ScreenBorder.ToHsl(ScreenBorder.AuroraBand(gold, 1));
        var (up, _, _) = ScreenBorder.ToHsl(ScreenBorder.AuroraBand(gold, 2));

        Assert.InRange(down, h0 - 31.5, h0 - 28.5);
        Assert.InRange(same, h0 - 1.5, h0 + 1.5);
        Assert.InRange(up, h0 + 28.5, h0 + 31.5);
        Assert.Equal(ScreenBorder.AuroraBand(gold, 0), ScreenBorder.AuroraBand(gold, 3));
    }

    [Fact]
    public void Aurora_bands_of_a_nearly_grey_glow_differ_in_brightness_not_hue()
    {
        var grey = Color.FromRgb(200, 200, 200);
        var dark = ScreenBorder.AuroraBand(grey, 0);
        var mid = ScreenBorder.AuroraBand(grey, 1);
        var light = ScreenBorder.AuroraBand(grey, 2);

        Assert.True(dark.R < mid.R && mid.R < light.R);
        Assert.All(new[] { dark, mid, light }, c => Assert.True(c.R == c.G && c.G == c.B));
    }

    [Fact]
    public void Hsl_conversion_round_trips()
    {
        foreach (var c in new[] { Color.FromRgb(255, 208, 30), Color.FromRgb(58, 215, 255), Color.FromRgb(255, 79, 163), Color.FromRgb(10, 10, 10) })
        {
            var (h, s, l) = ScreenBorder.ToHsl(c);
            var back = ScreenBorder.FromHsl(h, s, l);
            Assert.InRange(Math.Abs(back.R - c.R), 0, 1);
            Assert.InRange(Math.Abs(back.G - c.G), 0, 1);
            Assert.InRange(Math.Abs(back.B - c.B), 0, 1);
        }
    }

    [Fact]
    public void Sparkle_stars_sit_in_a_band_along_the_border()
    {
        const double width = 1000, height = 600, depth = 20;
        var around = 2 * (width + height);
        for (var along = 0.0; along < around; along += 37)
        {
            var (x, y) = ScreenBorder.BorderBandPoint(along, depth, width, height);
            var edge = Math.Min(Math.Min(x, width - x), Math.Min(y, height - y));
            Assert.InRange(edge, 0, depth);
            Assert.InRange(x, 0, width);
            Assert.InRange(y, 0, height);
        }
    }

    [Fact]
    public void Lock_on_brackets_snap_in_flash_then_fade()
    {
        Assert.Equal(1, GlowVisuals.LockOnOffset(0));
        Assert.Equal(0, GlowVisuals.LockOnOffset(0.45));
        Assert.True(GlowVisuals.LockOnOffset(0.1) > GlowVisuals.LockOnOffset(0.3));
        Assert.Equal(0, GlowVisuals.LockOnFlash(0.2));
        Assert.True(GlowVisuals.LockOnFlash(0.46) > GlowVisuals.LockOnFlash(0.6));
        Assert.Equal(1, GlowVisuals.LockOnOpacity(0.7));
        Assert.True(GlowVisuals.LockOnOpacity(0.95) < 0.3);
    }

    [Fact]
    public void A_shine_crosses_the_icon_then_rests()
    {
        Assert.Equal(0, GlowVisuals.ShineProgress(0));
        Assert.Equal(1, GlowVisuals.ShineProgress(0.7), 9);
        Assert.Equal(1, GlowVisuals.ShineProgress(0.9));
    }

    [Fact]
    public void A_thin_ripple_fades_as_it_grows()
    {
        Assert.Equal(0.9, GlowVisuals.RippleOpacity(0), 9);
        Assert.Equal(0, GlowVisuals.RippleOpacity(1), 9);
        Assert.True(GlowVisuals.RippleOpacity(0.3) > GlowVisuals.RippleOpacity(0.6));
    }

    [Fact]
    public void The_scan_band_goes_from_just_above_to_just_below_the_screen_and_wraps()
    {
        const double height = 720;
        var band = height * ScreenBorder.ScanBandShare;
        Assert.Equal(-band, ScreenBorder.ScanBandTop(0, height), 6);
        Assert.Equal(height, ScreenBorder.ScanBandTop(1 - 1e-12, height), 3);
        Assert.Equal(1.25 * height, ScreenBorder.ScanBandTop(1 - 1e-12, height) - ScreenBorder.ScanBandTop(0, height), 3);
        Assert.Equal(ScreenBorder.ScanBandTop(0.3, height), ScreenBorder.ScanBandTop(1.3, height), 6);
        Assert.Equal(TimeSpan.FromMilliseconds(2300), ScreenBorder.ScanPass);
    }

    [Fact]
    public void The_radar_wedge_turns_clockwise_and_brightens_to_its_leading_edge()
    {
        Assert.Equal(0, GlowVisuals.RadarAngle(0), 9);
        Assert.Equal(288, GlowVisuals.RadarAngle(1), 6); // 0.8 of a turn in a second
        Assert.Equal(0, GlowVisuals.RadarAngle(1.25), 6);
        var opacities = Enumerable.Range(0, 20).Select(i => GlowVisuals.RadarSliceOpacity(i, 20)).ToList();
        Assert.Equal(opacities.Order(), opacities);
        Assert.Equal(0.8, opacities[^1], 9);
    }

    [Fact]
    public void The_scan_line_moves_a_cell_and_a_third_a_pass_and_wraps()
    {
        Assert.Equal(0, GlowVisuals.ScanLineY(0, 40), 9);
        Assert.Equal(52, GlowVisuals.ScanLineY(1 - 1e-12, 40), 6); // 1.3 cell heights, past the cell's bottom
        Assert.Equal(GlowVisuals.ScanLineY(0.25, 40), GlowVisuals.ScanLineY(1.25, 40), 9);
        Assert.Equal(1.3 / 0.9, GlowVisuals.ScanLinePass.TotalSeconds, 6);
    }

    [Fact]
    public void The_neon_sign_is_mostly_on_drops_out_briefly_and_is_the_same_every_time()
    {
        var levels = Enumerable.Range(0, 7300).Select(i => GlowVisuals.NeonLevel(i / 1000.0)).ToList();
        var dropped = levels.Count(l => l < 1) / (double)levels.Count;

        Assert.InRange(dropped, 0.05, 0.25);
        Assert.All(levels, l => Assert.True(l == 1 || l == GlowVisuals.NeonLow));
        Assert.Equal(levels, Enumerable.Range(0, 7300).Select(i => GlowVisuals.NeonLevel(i / 1000.0)).ToList());
        Assert.Equal(GlowVisuals.NeonLow, GlowVisuals.NeonLevel(0.1)); // the rare long drop-out is 3 % of every 7.3 s
        Assert.Equal(GlowVisuals.NeonLevel(0.1), GlowVisuals.NeonLevel(7.3 + 0.1));
    }

    [Fact]
    public void Steps_keep_a_key_frame_only_where_the_value_changes_and_speed_the_loop()
    {
        var steps = GlowVisuals.Steps(GlowVisuals.NeonLoop, TimeSpan.FromMilliseconds(8), GlowVisuals.NeonLevel, 2);

        Assert.Equal(2, steps.SpeedRatio);
        Assert.InRange(steps.KeyFrames.Count, 10, 2000);
        var values = steps.KeyFrames.Cast<System.Windows.Media.Animation.DoubleKeyFrame>().Select(k => k.Value).ToList();
        Assert.All(values.Zip(values.Skip(1)), p => Assert.NotEqual(p.First, p.Second));
    }

    [Fact]
    public void Confetti_has_16_fixed_particles_that_stay_inside_the_margin()
    {
        Assert.Equal(16, GlowVisuals.ConfettiCount);
        Assert.Equal(GlowVisuals.ConfettiParticle(5), GlowVisuals.ConfettiParticle(5));
        var particles = Enumerable.Range(0, 16).Select(GlowVisuals.ConfettiParticle).ToList();
        Assert.Contains(particles, p => p.White);
        Assert.Contains(particles, p => !p.White);
        Assert.All(particles, p =>
        {
            Assert.InRange(p.Size, 0.05, 0.1);
            Assert.InRange(p.Reach, 0.8, 1);
        });

        const double w = 40, h = 32, margin = 12;
        for (var a = 0.0; a < 2 * Math.PI; a += 0.05)
        {
            var r = GlowVisuals.ConfettiMaxRadius(a, w, h, margin);
            Assert.InRange(Math.Abs(r * Math.Cos(a)), 0, w / 2 + margin * 0.9 + 1e-6);
            Assert.InRange(Math.Abs(r * Math.Sin(a)), 0, h / 2 + margin * 0.9 + 1e-6);
        }
    }

    [Fact]
    public void The_embers_screen_glow_has_big_sparks_and_reaches_higher_at_the_sides()
    {
        Assert.True(ScreenBorder.EmberMinSize >= 3.5); // bigger than the first 1.5 px sparks
        Assert.True(ScreenBorder.EmberSideTop < ScreenBorder.EmberMiddleTop);
    }

    [Fact]
    public void A_sampled_animation_runs_at_the_speed_and_starts_its_delay_sooner()
    {
        var normal = GlowVisuals.Sampled(TimeSpan.FromSeconds(1), 4, _ => 0, TimeSpan.FromMilliseconds(400));
        var fast = GlowVisuals.Sampled(TimeSpan.FromSeconds(1), 4, _ => 0, TimeSpan.FromMilliseconds(400), speed: 2);

        Assert.Equal(1, normal.SpeedRatio);
        Assert.Equal(2, fast.SpeedRatio);
        Assert.Equal(TimeSpan.FromMilliseconds(400), normal.BeginTime);
        Assert.Equal(TimeSpan.FromMilliseconds(200), fast.BeginTime);
    }

    [Theory]
    [InlineData(GlowStyle.Radiate)]
    [InlineData(GlowStyle.RadiateSquarePulse)]
    [InlineData(GlowStyle.Orbit)]
    [InlineData(GlowStyle.OrbitTwin)]
    [InlineData(GlowStyle.LockOn)]
    [InlineData(GlowStyle.ShineSweep)]
    [InlineData(GlowStyle.ThinRipples)]
    [InlineData(GlowStyle.Sparkle)]
    [InlineData(GlowStyle.RadarSweep)]
    [InlineData(GlowStyle.ScanLine)]
    [InlineData(GlowStyle.NeonFlicker)]
    [InlineData(GlowStyle.ConfettiBurst)]
    [InlineData(GlowStyle.FallingPetals)]
    [InlineData(GlowStyle.Butterfly)]
    public void Every_moving_style_builds_at_other_speeds(GlowStyle style)
    {
        var area = new PixelRect(0, 0, 1280, 720);
        var cell = new ClientRect(1000, 600, 40, 40);
        var glow = GlowLayout.For(area, cell, style)!.Value;

        StaThread.Run(() =>
        {
            foreach (var speed in new[] { 0.25, 1, 3 })
            {
                Assert.NotNull(FlashService.BuildVisual(style, AlertColor.DefaultGlow, glow, cell, 1, speed));
            }
        });
    }

    [Theory]
    [InlineData(GlowStyle.LockOn)]
    [InlineData(GlowStyle.ShineSweep)]
    [InlineData(GlowStyle.ThinRipples)]
    [InlineData(GlowStyle.Sparkle)]
    [InlineData(GlowStyle.RadarSweep)]
    [InlineData(GlowStyle.ScanLine)]
    [InlineData(GlowStyle.NeonFlicker)]
    [InlineData(GlowStyle.ConfettiBurst)]
    [InlineData(GlowStyle.FallingPetals)]
    [InlineData(GlowStyle.Butterfly)]
    public void The_new_styles_build_inside_their_window(GlowStyle style)
    {
        var area = new PixelRect(0, 0, 1280, 720);
        var cell = new ClientRect(1000, 600, 40, 40);
        var glow = GlowLayout.For(area, cell, style)!.Value;

        StaThread.Run(() =>
        {
            var visual = FlashService.BuildVisual(style, AlertColor.DefaultGlow, glow, cell, 1);

            Assert.NotNull(visual);
        });
    }

    [Fact]
    public void A_petal_fades_in_and_out_and_the_new_looks_keep_their_numbers()
    {
        Assert.Equal(0, GlowVisuals.PetalOpacity(0));
        Assert.Equal(1, GlowVisuals.PetalOpacity(0.5));
        Assert.Equal(0, GlowVisuals.PetalOpacity(1));
        Assert.Equal(16, (int)GlowStyle.FallingPetals);
        Assert.Equal(11, (int)ScreenGlowPattern.PetalFall);
        Assert.All(new[] { 2, 3, 9, 10 }, removed => Assert.False(Enum.IsDefined((ScreenGlowPattern)removed)));
        Assert.Equal((4, 8), ((int)ScreenGlowPattern.Rain, (int)ScreenGlowPattern.Scanline));
        Assert.Equal(17, (int)GlowStyle.Butterfly);
        Assert.Equal((12, 13, 14), ((int)ScreenGlowPattern.Fireflies, (int)ScreenGlowPattern.Fireworks, (int)ScreenGlowPattern.CinemaBars));
    }

    [Theory]
    [InlineData(24)]
    [InlineData(40)]
    [InlineData(56)]
    [InlineData(100)]
    public void The_butterfly_stays_inside_its_window(int side)
    {
        var cell = new ClientRect(1000, 600, side, side);
        var glow = GlowLayout.For(new PixelRect(0, 0, 1920, 1080), cell, GlowStyle.Butterfly)!.Value;
        // A wing reaches at most 1.3 of its length from the body.
        var reach = GlowVisuals.WingSize(glow.Spread, glow.Ring) * 1.3;

        for (var i = 0; i <= 200; i++)
        {
            var at = GlowVisuals.ButterflyAt(i / 200.0, side, side, glow.Spread, glow.Ring);

            Assert.InRange(at.X, reach, side + 2 * glow.Spread - reach);
            Assert.InRange(at.Y, reach, side + 2 * glow.Spread - reach);
        }
    }

    [Theory]
    [InlineData(ScreenGlowPattern.Embers, ScreenBorder.EmberCount)]
    [InlineData(ScreenGlowPattern.Aurora, 12)]
    [InlineData(ScreenGlowPattern.SparkleEdge, ScreenBorder.StarCount)]
    [InlineData(ScreenGlowPattern.Scanline, 1)]
    [InlineData(ScreenGlowPattern.PetalFall, ScreenBorder.ScreenPetalCount)]
    [InlineData(ScreenGlowPattern.Fireflies, ScreenBorder.FireflyCount)]
    [InlineData(ScreenGlowPattern.Fireworks, ScreenBorder.FireworkCount * ScreenBorder.FireworkSparks)]
    [InlineData(ScreenGlowPattern.CornerBlooms, 4 * ScreenBorder.BloomsPerCorner)]
    [InlineData(ScreenGlowPattern.CinemaBars, 2)]
    public void The_new_screen_patterns_lay_themselves_out_once_they_have_a_size(ScreenGlowPattern pattern, int pieces)
    {
        StaThread.Run(() =>
        {
            var root = ScreenBorder.Build(AlertColor.DefaultGlow, pattern);
            root.Measure(new System.Windows.Size(1280, 720));
            root.Arrange(new System.Windows.Rect(0, 0, 1280, 720));
            root.UpdateLayout();

            var canvas = root.Children.OfType<System.Windows.Controls.Canvas>().Single();
            Assert.Equal(pieces, canvas.Children.Count);
        });
    }
}
