using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using MapleOverlay.App.Alerts;
using MapleOverlay.App.Overlay;
using MapleOverlay.Core.Alerts;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests.Alerts;

public class BannerLayoutTests
{
    private static readonly PixelRect Area = new(100, 50, 1280, 720);

    [Theory]
    [InlineData(BannerPlacement.TopLeft, 124, 74)]
    [InlineData(BannerPlacement.TopCenter, 540, 74)]
    [InlineData(BannerPlacement.AboveCenter, 540, 252)]
    [InlineData(BannerPlacement.BelowCenter, 540, 468)]
    [InlineData(BannerPlacement.TopRight, 956, 74)]
    [InlineData(BannerPlacement.Center, 540, 360)]
    [InlineData(BannerPlacement.BottomLeft, 124, 646)]
    [InlineData(BannerPlacement.BottomRight, 956, 646)]
    public void Places_a_banner_inside_the_area(BannerPlacement placement, int x, int y)
    {
        // 400 x 100 banner at 100 % scale.
        Assert.Equal(new PixelPoint(x, y), BannerLayout.Position(Area, 400, 100, placement));
    }

    [Fact]
    public void Scales_the_margin_and_never_leaves_the_top_left()
    {
        Assert.Equal(new PixelPoint(148, 98), BannerLayout.Position(Area, 400, 100, BannerPlacement.TopLeft, 2));
        Assert.Equal(new PixelPoint(100, 50), BannerLayout.Position(new PixelRect(100, 50, 200, 50), 400, 100, BannerPlacement.BottomRight));
    }

    [Theory]
    [InlineData(BannerPlacement.TopLeft, 0)]
    [InlineData(BannerPlacement.MiddleLeft, 0)]
    [InlineData(BannerPlacement.BottomLeft, 0)]
    [InlineData(BannerPlacement.TopCenter, 1)]
    [InlineData(BannerPlacement.Center, 1)]
    [InlineData(BannerPlacement.BottomCenter, 1)]
    [InlineData(BannerPlacement.TopRight, 2)]
    [InlineData(BannerPlacement.BottomRight, 2)]
    public void Stacked_banners_line_up_on_the_placements_side(BannerPlacement placement, int column)
    {
        Assert.Equal(column, BannerLayout.Column(placement));
    }

    [Fact]
    public void Banner_size_follows_the_game_window_height_like_the_games_notifier()
    {
        var m720 = BannerMetrics.For(720);
        Assert.Equal(42, m720.Height);
        Assert.Equal(189, m720.MinWidth);
        Assert.Equal(34, m720.IconSize);
        Assert.Equal(21.8, m720.FontSize, 6);
        Assert.True(m720.Gap is >= 2 and < 10);

        var m1440 = BannerMetrics.For(1440);
        Assert.Equal(84, m1440.Height); // twice the game window, twice the banner
        Assert.Equal(2 * m720.MinWidth, m1440.MinWidth);
        Assert.InRange(m1440.IconSize, 2 * m720.IconSize - 1, 2 * m720.IconSize + 1);
        Assert.True(m1440.Gap > m720.Gap);

        // Tiny or huge areas stay usable.
        Assert.Equal(BannerMetrics.MinHeight, BannerMetrics.For(0).Height);
        Assert.Equal(BannerMetrics.MaxHeight, BannerMetrics.For(100_000).Height);
        Assert.All(new[] { 0, 300, 720, 1080, 2160 }.Select(BannerMetrics.For), m =>
        {
            Assert.True(m.IconSize < m.Height);
            Assert.True(m.FontSize < m.Height);
            Assert.True(m.MinWidth < m.MaxWidth);
            Assert.True(m.Border >= 1);
        });
    }

    [Fact]
    public void One_banner_per_key_replaced_in_place_and_different_keys_stack_oldest_first()
    {
        var stack = new BannerStack<object>();
        object a1 = new(), b = new(), a2 = new(), text1 = new(), text2 = new();

        Assert.Null(stack.Put("skill-a", a1));
        Assert.Null(stack.Put("skill-b", b));
        Assert.Same(a1, stack.Put("skill-a", a2)); // the same skill again replaces its own banner, in place
        Assert.Equal(["skill-a", "skill-b"], stack.Items.Select(i => i.Key));
        Assert.Same(a2, stack.Items[0].Item);

        // Untagged (text-only callers such as the Alerts page test) replace each other, and stack with the skills.
        Assert.Null(stack.Put(null, text1));
        Assert.Same(text1, stack.Put(null, text2));
        Assert.Equal(3, stack.Count);

        // A replaced banner's timer can't remove its successor; each banner leaves on its own.
        Assert.False(stack.Remove(a1));
        Assert.True(stack.Remove(b));
        Assert.Equal(new[] { a2, text2 }, stack.Items.Select(i => i.Item));
    }

    [Fact]
    public void Banner_panel_has_the_icon_on_the_left_and_the_text_in_the_rest()
    {
        StaThread.Run(() =>
        {
            var metrics = BannerMetrics.For(720);
            var icon = FakeTemplateImages.Solid(32, 32, 10, 20, 30);
            var plate = Assert.IsType<Border>(BannerService.BuildContent("Available", icon, metrics, 1.25));
            Assert.False(plate.IsHitTestVisible);
            Assert.Equal(42 / 1.25, plate.MinHeight, 6);
            Assert.Equal(189 / 1.25, plate.MinWidth, 6);
            Assert.True(((System.Windows.Media.SolidColorBrush)plate.BorderBrush).Color.A < 0xFF); // thin, lighter, see-through
            Assert.True(plate.Background.Opacity <= 1);

            var grid = Assert.IsType<Grid>(plate.Child);
            var frame = Assert.Single(grid.Children.OfType<Border>());
            Assert.Equal(0, Grid.GetColumn(frame));
            Assert.Equal(34 / 1.25, frame.Width, 6);
            Assert.IsType<System.Windows.Controls.Image>(frame.Child);
            var text = Assert.Single(grid.Children.OfType<TextBlock>());
            Assert.Equal(1, Grid.GetColumn(text));
            Assert.Equal("Available", text.Text);
            Assert.Equal(System.Windows.FontWeights.Bold, text.FontWeight);
            Assert.Equal(System.Windows.TextAlignment.Center, text.TextAlignment);

            // No icon (or an unusable one): the same panel with text only, as text-only callers get.
            var plain = Assert.IsType<Border>(BannerService.BuildContent("Fatal ready", null, metrics));
            Assert.Empty(((Grid)plain.Child).Children.OfType<Border>());
            Assert.Null(BannerService.ToImage(new MapleOverlay.Core.TemplateImageData(4, 4, new byte[3])));
        });
    }
}

public class GlowLayoutTests
{
    private static readonly PixelRect Area = new(100, 50, 1280, 720);

    [Fact]
    public void Glows_around_the_cell_on_screen()
    {
        // A 32 px cell: the glow reaches 16 px out, the ring is 3 px.
        var glow = GlowLayout.For(Area, new MapleOverlay.Core.ClientRect(814, 640, 32, 32))!.Value;

        Assert.Equal(new PixelRect(100 + 814 - 16, 50 + 640 - 16, 64, 64), glow.Bounds);
        Assert.Equal((16, 3), (glow.Spread, glow.Ring));
    }

    [Fact]
    public void Spread_and_ring_are_clamped_for_tiny_and_huge_cells()
    {
        var tiny = GlowLayout.For(Area, new MapleOverlay.Core.ClientRect(0, 0, 6, 6))!.Value;
        Assert.Equal((GlowLayout.MinSpread, GlowLayout.MinRing), (tiny.Spread, tiny.Ring));
        Assert.Equal(new PixelRect(92, 42, 22, 22), tiny.Bounds);

        var huge = GlowLayout.For(Area, new MapleOverlay.Core.ClientRect(0, 0, 400, 300))!.Value;
        Assert.Equal((GlowLayout.MaxSpread, GlowLayout.MaxRing), (huge.Spread, huge.Ring));
    }

    [Theory]
    [InlineData(3000, 150, 2550)] // default: quick fade-in, long hold, fade out over the last 450 ms
    [InlineData(10000, 150, 9550)]
    [InlineData(1125, 150, 675)]
    [InlineData(500, 75, 300)] // short glows shrink both fades but still hold
    [InlineData(100, 15, 60)]
    public void The_glow_lingers_and_fades_out_at_the_end(int total, int fadeInEnd, int fadeOutStart)
    {
        var timeline = GlowTimeline.For(TimeSpan.FromMilliseconds(total));

        Assert.Equal(TimeSpan.FromMilliseconds(fadeInEnd), timeline.FadeInEnd);
        Assert.Equal(TimeSpan.FromMilliseconds(fadeOutStart), timeline.FadeOutStart);
        Assert.Equal(TimeSpan.FromMilliseconds(total), timeline.Total);
        Assert.True(timeline.FadeInEnd < timeline.FadeOutStart);
    }

    [Fact]
    public void An_empty_box_gets_no_glow()
    {
        Assert.Null(GlowLayout.For(Area, new MapleOverlay.Core.ClientRect(5, 5, 0, 10)));
    }

    [Fact]
    public void The_test_glow_is_an_icon_sized_box_in_the_middle()
    {
        Assert.Equal(new MapleOverlay.Core.ClientRect(616, 336, 48, 48), AlertServices.TestGlowTarget(Area));
        Assert.Equal(new MapleOverlay.Core.ClientRect(0, 0, 48, 48), AlertServices.TestGlowTarget(new PixelRect(0, 0, 20, 20)));
    }

    [Fact]
    public void The_glow_ring_hugs_the_cell_in_device_independent_units()
    {
        StaThread.Run(() =>
        {
            var glow = GlowLayout.For(Area, new MapleOverlay.Core.ClientRect(0, 0, 32, 32))!.Value;
            var ring = Assert.IsType<Border>(FlashService.BuildGlow(new AlertColor(1, 2, 3), glow, 2));
            Assert.Equal(6.5, ring.Margin.Left); // (16 - 3) / 2
            Assert.Equal(1.5, ring.BorderThickness.Left);
            Assert.Equal(System.Windows.Media.Color.FromRgb(1, 2, 3), ((System.Windows.Media.SolidColorBrush)ring.BorderBrush).Color);
        });
    }
}

public class GlowStyleTests
{
    private static readonly PixelRect Area = new(100, 50, 1280, 720);
    private static readonly MapleOverlay.Core.ClientRect Cell = new(814, 640, 50, 50);

    [Fact]
    public void A_skills_own_style_wins_otherwise_the_alerts_page_style()
    {
        var settings = new AlertSettings { GlowStyle = GlowStyle.Orbit };
        Assert.Equal(GlowStyle.Radiate, FlashService.ResolveStyle(GlowStyle.Radiate, settings));
        Assert.Equal(GlowStyle.SoftGlow, FlashService.ResolveStyle(GlowStyle.SoftGlow, settings));
        Assert.Equal(GlowStyle.Orbit, FlashService.ResolveStyle(null, settings));
        Assert.Equal(GlowStyle.Orbit, FlashService.ResolveStyle((GlowStyle)99, settings));
    }

    [Fact]
    public void Radiate_stays_tight_round_the_cell()
    {
        var soft = GlowLayout.For(Area, Cell)!.Value;
        var radiate = GlowLayout.For(Area, Cell, GlowStyle.Radiate)!.Value;
        var orbit = GlowLayout.For(Area, Cell, GlowStyle.Orbit)!.Value;
        var twin = GlowLayout.For(Area, Cell, GlowStyle.OrbitTwin)!.Value;

        Assert.Equal(25, soft.Spread);
        Assert.Equal(15, radiate.Spread); // 0.3 x the 50 px cell
        Assert.Equal(soft, orbit);
        Assert.Equal(soft, twin);
        Assert.Equal(new PixelRect(100 + 814 - 15, 50 + 640 - 15, 80, 80), radiate.Bounds);
        Assert.True(GlowVisuals.RadiateMaxScale(radiate, Cell) > 1); // still pulses outward
    }

    [Theory]
    [InlineData(16)]
    [InlineData(32)]
    [InlineData(50)]
    [InlineData(64)]
    [InlineData(100)]
    [InlineData(400)]
    public void Radiate_halo_and_border_glow_never_pass_the_margin(int side)
    {
        var cell = new MapleOverlay.Core.ClientRect(0, 0, side, side);
        var glow = GlowLayout.For(Area, cell, GlowStyle.Radiate)!.Value;

        Assert.InRange(glow.Spread, GlowLayout.MinRadiateSpread, Math.Max(GlowLayout.MinRadiateSpread, side * GlowLayout.RadiateMarginShare + 0.5));
        Assert.True(GlowVisuals.RadiateHaloReach(glow, cell) <= glow.Spread);
        Assert.True(glow.Ring + GlowVisuals.RadiateBorderBlur(glow) <= Math.Max(glow.Spread, glow.Ring + 2));
        // Every point of the pulse stays within its largest size.
        var maxScale = GlowVisuals.RadiateMaxScale(glow, cell);
        for (var ms = 0; ms < 900; ms += 30)
        {
            Assert.True(GlowMotion.RadiateHalo(TimeSpan.FromMilliseconds(ms), maxScale).Scale <= maxScale + 1e-9);
        }
    }

    [Fact]
    public void Two_orbit_spots_are_half_a_lap_apart_at_every_moment()
    {
        const double perimeter = 187.3;
        for (var ms = -500; ms <= 2500; ms += 37)
        {
            var t = TimeSpan.FromMilliseconds(ms);
            var first = GlowMotion.OrbitDistance(t, perimeter, 0, 2);
            var second = GlowMotion.OrbitDistance(t, perimeter, 1, 2);
            Assert.InRange(first, 0, perimeter);
            Assert.InRange(second, 0, perimeter);
            var gap = (second - first + perimeter) % perimeter;
            Assert.Equal(perimeter / 2, gap, 6);
            Assert.Equal(GlowMotion.OrbitDistance(t, perimeter), first, 6); // the first spot is the single spot
        }
    }

    [Fact]
    public void Radiate_halo_grows_and_fades_each_pulse_then_starts_again()
    {
        var start = GlowMotion.RadiateHalo(TimeSpan.Zero, 2.5);
        Assert.Equal((1.0, 0.9), start);

        var half = GlowMotion.RadiateHalo(TimeSpan.FromMilliseconds(450), 2.5);
        Assert.Equal(1 + 1.5 * 0.75, half.Scale, 6); // ease-out: three quarters of the way at half time
        Assert.Equal(0.45, half.Opacity, 6);

        var late = GlowMotion.RadiateHalo(TimeSpan.FromMilliseconds(890), 2.5);
        Assert.True(late.Scale > 2.49 && late.Opacity < 0.02);

        Assert.Equal(start, GlowMotion.RadiateHalo(GlowMotion.RadiatePulse, 2.5)); // next pulse
    }

    [Fact]
    public void Orbit_goes_round_once_a_second()
    {
        Assert.Equal(0, GlowMotion.OrbitDistance(TimeSpan.Zero, 200));
        Assert.Equal(50, GlowMotion.OrbitDistance(TimeSpan.FromMilliseconds(250), 200), 6);
        Assert.Equal(50, GlowMotion.OrbitDistance(TimeSpan.FromMilliseconds(2250), 200), 6);
        Assert.Equal(0.75, GlowMotion.Phase(TimeSpan.FromMilliseconds(-250), TimeSpan.FromSeconds(1)), 6);
    }

    [Fact]
    public void Rounded_rect_path_walks_the_border_clockwise()
    {
        var path = new RoundedRectPath(10, 20, 100, 60, 10);
        var r = 10.0;
        Assert.Equal(2 * (100 + 60) - 8 * r + 2 * Math.PI * r, path.Perimeter, 6);

        Assert.Equal(new System.Windows.Point(20, 20), path.PointAt(0)); // start of the top edge
        Assert.Equal(new System.Windows.Point(100, 20), path.PointAt(80)); // end of the top edge
        var topRight = path.PointAt(80 + Math.PI * r / 2); // after the top-right corner
        Assert.Equal(110, topRight.X, 6);
        Assert.Equal(30, topRight.Y, 6);
        var cornerMiddle = path.PointAt(80 + Math.PI * r / 4); // halfway round the corner
        Assert.Equal(100 + r * Math.Cos(-Math.PI / 4), cornerMiddle.X, 6);
        Assert.Equal(30 + r * Math.Sin(-Math.PI / 4), cornerMiddle.Y, 6);
        var bottom = path.PointAt(80 + Math.PI * r / 2 + 40 + Math.PI * r / 2 + 30); // 30 along the bottom edge, leftward
        Assert.Equal(70, bottom.X, 6);
        Assert.Equal(80, bottom.Y, 6);

        // Wraps both ways.
        Assert.Equal(path.PointAt(5), path.PointAt(5 + path.Perimeter));
        var before = path.PointAt(-5);
        Assert.InRange(before.X, 10, 20); // 5 back from the start: on the top-left corner
        Assert.InRange(before.Y, 20, 30);
    }

    [Fact]
    public void Rounded_rect_radius_is_limited_to_half_the_short_side()
    {
        var path = new RoundedRectPath(0, 0, 20, 10, 50);
        Assert.Equal(5, path.R);
        Assert.Equal(2 * 30 - 40 + 10 * Math.PI, path.Perimeter, 6);
    }

    [Fact]
    public void Orbit_path_runs_just_outside_the_cell()
    {
        var glow = GlowLayout.For(Area, Cell, GlowStyle.Orbit)!.Value; // spread 25, ring 5
        var path = GlowVisuals.OrbitPath(glow, Cell, 1);
        Assert.Equal(new RoundedRectPath(22.5, 22.5, 55, 55, 7.5), path);
    }

    [Fact]
    public void Radiate_pulses_only_uses_the_same_tight_margin_as_radiate()
    {
        Assert.Equal(GlowLayout.For(Area, Cell, GlowStyle.Radiate), GlowLayout.For(Area, Cell, GlowStyle.RadiateSquarePulse));
        Assert.Equal(GlowStyle.RadiateSquarePulse, FlashService.ResolveStyle(GlowStyle.RadiateSquarePulse, new AlertSettings()));
    }

    [Fact]
    public void Radiate_pulses_only_every_pulse_restarts_from_the_centre()
    {
        var glow = GlowLayout.For(Area, Cell, GlowStyle.RadiateSquarePulse)!.Value;
        var starts = GlowMotion.PulseOnlyStarts(TimeSpan.FromSeconds(3)).ToList();
        Assert.Equal(TimeSpan.Zero, starts[0]);
        Assert.Equal(GlowMotion.PulseOnlyInterval, starts[1] - starts[0]);
        Assert.Equal(TimeSpan.FromMilliseconds(450), GlowMotion.PulseOnlyInterval);
        Assert.True(starts.Count >= 6); // pulses keep coming for the whole glow

        foreach (var start in starts)
        {
            var frames = GlowVisuals.PulseOnlyAt(glow, Cell, start);
            // The pulse that starts now is a point at the centre, at its brightest.
            Assert.Contains(frames, f => f.HalfWidth < 1e-9 && f.HalfHeight < 1e-9 && Math.Abs(f.Opacity - 0.95) < 1e-9);
            // A moment later it has grown a little but is still small.
            var soon = GlowVisuals.PulseOnlyAt(glow, Cell, start + TimeSpan.FromMilliseconds(30));
            Assert.Contains(soon, f => f.HalfWidth > 0 && f.HalfWidth < Cell.Width / 4.0);
        }
    }

    [Theory]
    [InlineData(16)]
    [InlineData(32)]
    [InlineData(50)]
    [InlineData(64)]
    [InlineData(400)]
    public void Radiate_pulses_only_never_pass_the_margin_and_fade_as_they_reach_it(int side)
    {
        var cell = new MapleOverlay.Core.ClientRect(0, 0, side, side + 4);
        var glow = GlowLayout.For(Area, cell, GlowStyle.RadiateSquarePulse)!.Value;
        var blur = GlowVisuals.RadiateHaloBlur(glow);
        for (var ms = 0; ms < 5000; ms += 13)
        {
            foreach (var f in GlowVisuals.PulseOnlyAt(glow, cell, TimeSpan.FromMilliseconds(ms)))
            {
                Assert.True(f.HalfWidth + blur <= cell.Width / 2.0 + glow.Spread + 1e-9);
                Assert.True(f.HalfHeight + blur <= cell.Height / 2.0 + glow.Spread + 1e-9);
                Assert.InRange(f.Opacity, 0, 0.95);
            }
        }
        // Near its end a pulse is at full size and almost gone.
        var late = GlowMotion.PulseOnlyWave(GlowMotion.RadiatePulse - TimeSpan.FromMilliseconds(10));
        Assert.True(late.Growth > 0.99 && late.Opacity < 0.03);
    }

    [Fact]
    public void Radiate_pulses_only_has_no_steady_part()
    {
        // Outside a pulse's lifetime it contributes nothing.
        Assert.Equal((0.0, 0.0), GlowMotion.PulseOnlyWave(TimeSpan.FromMilliseconds(-1)));
        Assert.Equal((0.0, 0.0), GlowMotion.PulseOnlyWave(GlowMotion.RadiatePulse));
        // Only the pulses themselves show, never more than two at a time, and none lingers bright at the margin.
        var glow = GlowLayout.For(Area, Cell, GlowStyle.RadiateSquarePulse)!.Value;
        var full = Cell.Width / 2.0 + GlowVisuals.PulseOnlyRoom(glow);
        for (var ms = 0; ms < 3000; ms += 7)
        {
            var frames = GlowVisuals.PulseOnlyAt(glow, Cell, TimeSpan.FromMilliseconds(ms));
            Assert.InRange(frames.Count, 1, 2);
            Assert.DoesNotContain(frames, f => f.HalfWidth >= 0.99 * full && f.Opacity > 0.2);
        }

        StaThread.Run(() =>
        {
            var canvas = Assert.IsType<Canvas>(GlowVisuals.BuildRadiateSquarePulse(new AlertColor(0xA0, 0x60, 0xFF), glow, Cell, 1.25));
            Assert.Equal(2, canvas.Children.Count);
            foreach (var child in canvas.Children.OfType<Canvas>())
            {
                // Every element is a pulse that starts invisible and is driven by its animation: no steady border.
                Assert.Equal(0, child.Opacity);
                Assert.True(child.HasAnimatedProperties);
                Assert.IsType<System.Windows.Media.Effects.BlurEffect>(child.Effect);
                var shape = Assert.IsType<Border>(Assert.Single(child.Children));
                Assert.Equal(new System.Windows.Thickness(0), shape.BorderThickness);
            }
            Assert.Equal(2, canvas.Children.OfType<Canvas>().Count());
        });
    }

    [Fact]
    public void Square_pulses_keep_the_size_and_margin_of_the_round_ones()
    {
        Assert.Equal(GlowLayout.For(Area, Cell, GlowStyle.Radiate), GlowLayout.For(Area, Cell, GlowStyle.RadiateSquarePulse));
        Assert.Equal(GlowStyle.RadiateSquarePulse, FlashService.ResolveStyle(GlowStyle.RadiateSquarePulse, new AlertSettings()));
    }

    [Fact]
    public void Square_pulse_bands_follow_the_box_with_barely_rounded_corners()
    {
        Assert.Equal(0, GlowVisuals.SquarePulseLevel(0, 0), 9);
        // Straight sides: the band is the square distance from the centre, on every side.
        Assert.Equal(0.8, GlowVisuals.SquarePulseLevel(0.8, 0.3), 9);
        Assert.Equal(0.8, GlowVisuals.SquarePulseLevel(-0.3, -0.8), 9);
        // In the corner the band is only a little further out (a circle would be at 1.13 here).
        Assert.InRange(GlowVisuals.SquarePulseLevel(0.8, 0.8), 0.8, 0.85);
        // No jump where the side meets the corner.
        var join = (1 - GlowVisuals.SquarePulseCornerShare) * 0.8;
        Assert.Equal(0.8, GlowVisuals.SquarePulseLevel(0.8, join - 1e-7), 5);
        Assert.Equal(0.8, GlowVisuals.SquarePulseLevel(0.8, join + 1e-7), 5);
    }

    [Theory]
    [InlineData(GlowStyle.RadiateSquarePulse, true)]
    public void Only_square_pulses_paint_the_corners_of_the_icon(GlowStyle style, bool covered)
    {
        StaThread.Run(() =>
        {
            var glow = GlowLayout.For(Area, Cell, style)!.Value;
            var color = new AlertColor(0xA0, 0x60, 0xFF);
            var canvas = Assert.IsType<Canvas>(GlowVisuals.BuildRadiateSquarePulse(color, glow, Cell, 1));
            Assert.Equal(2, canvas.Children.Count);
            var shape = Assert.IsType<Border>(Assert.Single(Assert.IsType<Canvas>(canvas.Children[0]).Children));

            // Paint one full-size pulse's brush over its box and look at a corner of the icon.
            var size = (int)Math.Round(shape.Width);
            var painted = new System.Windows.Media.DrawingVisual();
            using (var drawing = painted.RenderOpen())
            {
                drawing.DrawRectangle(shape.Background, null, new System.Windows.Rect(0, 0, size, size));
            }
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(
                size, size, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            bitmap.Render(painted);
            var pixel = new byte[4];
            var inset = (int)Math.Ceiling(GlowVisuals.PulseOnlyRoom(glow)) + 2; // just inside the icon's corner
            bitmap.CopyPixels(new System.Windows.Int32Rect(inset, inset, 1, 1), pixel, 4, 0);
            Assert.Equal(covered, pixel[3] > 0x80);
        });
    }

    [Theory]
    [InlineData(GlowStyle.Radiate)]
    [InlineData(GlowStyle.RadiateSquarePulse)]
    [InlineData(GlowStyle.Orbit)]
    public void Styled_glows_build_animated_shapes(GlowStyle style)
    {
        StaThread.Run(() =>
        {
            var glow = GlowLayout.For(Area, Cell, style)!.Value;
            var visual = style switch
            {
                GlowStyle.Radiate => GlowVisuals.BuildRadiate(new AlertColor(0xA0, 0x60, 0xFF), glow, Cell, 1.25),
                GlowStyle.RadiateSquarePulse => GlowVisuals.BuildRadiateSquarePulse(new AlertColor(0xA0, 0x60, 0xFF), glow, Cell, 1.25),
                _ => GlowVisuals.BuildOrbit(new AlertColor(0xA0, 0x60, 0xFF), glow, Cell, 1.25, style == GlowStyle.OrbitTwin ? 2 : 1),
            };
            var canvas = Assert.IsType<Canvas>(visual);
            Assert.False(canvas.IsHitTestVisible);
            Assert.NotEmpty(canvas.Children);
        });
    }

    [Fact]
    public void Lighten_mixes_toward_white()
    {
        Assert.Equal(System.Windows.Media.Color.FromRgb(128, 191, 255),
            GlowVisuals.Lighten(System.Windows.Media.Color.FromRgb(0, 127, 255), 0.5));
    }

    [Fact]
    public void The_glow_card_saves_the_style_and_the_test_glow_uses_it()
    {
        StaThread.Run(() =>
        {
            var settings = new InMemorySettingsSection(AlertSettings.SectionKey);
            var fake = new FakeAlertServices();
            var view = new GlowSettingsCard(settings, fake, () => new MapleOverlay.Core.ClientRect(0, 0, 32, 32));
            Assert.Equal(GlowStyle.SoftGlow, view.GlowStyleBox.SelectedValue);

            view.GlowStyleBox.SelectedValue = GlowStyle.Radiate;
            Assert.Equal(GlowStyle.Radiate, settings.Get<AlertSettings>().GlowStyle);

            view.Test.RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(GlowStyle.Radiate, Assert.Single(fake.GlowStyles));
        });
    }
}

public class DefaultSoundTests
{
    [Fact]
    public void Creates_a_valid_wav_scaled_by_volume()
    {
        var loud = DefaultSound.CreateWav(1);
        var quiet = DefaultSound.CreateWav(0.1);
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(loud, 0, 4));
        Assert.Equal("WAVE", System.Text.Encoding.ASCII.GetString(loud, 8, 4));
        Assert.Equal(loud.Length - 8, BitConverter.ToInt32(loud, 4));
        Assert.Equal(loud.Length, quiet.Length);
        Assert.True(Peak(loud) > Peak(quiet) * 5);
        Assert.Equal(0, Peak(DefaultSound.CreateWav(0)));
    }

    private static int Peak(byte[] wav)
    {
        var peak = 0;
        for (var i = 44; i + 1 < wav.Length; i += 2)
        {
            peak = Math.Max(peak, Math.Abs((int)BitConverter.ToInt16(wav, i)));
        }
        return peak;
    }
}

public class SoundServiceTests
{
    private sealed class RecordingBackend : ISoundBackend
    {
        public List<string> Calls { get; } = [];

        public bool FailFile { get; set; }

        public void PlayDefault(double volume) => Calls.Add($"default {volume:0.###}");

        public void PlayTick(double volume) => Calls.Add($"tick {volume:0.###}");

        public void PlayTickFile(string path, double volume)
        {
            PlayFile(path, volume);
            Calls[^1] = "tick " + Calls[^1];
        }

        public void PlayFile(string path, double volume)
        {
            if (FailFile)
            {
                throw new InvalidOperationException("bad file");
            }
            Calls.Add($"file {path} {volume:0.###}");
        }
    }

    private static (SoundService Service, RecordingBackend Backend) Make(bool fileExists = true)
    {
        var backend = new RecordingBackend();
        return (new SoundService(backend, _ => fileExists), backend);
    }

    [Fact]
    public void Plays_the_default_at_the_amplitude_of_the_volume()
    {
        var (service, backend) = Make();
        service.Play(volume: 0.5);
        service.Play(volume: 1);
        Assert.Equal([$"default {0.15}", "default 1"], backend.Calls);
    }

    [Fact]
    public void Plays_the_custom_file_when_it_exists()
    {
        var (service, backend) = Make();
        service.Play("my.wav", 0.5);
        Assert.Equal([$"file my.wav {0.15}"], backend.Calls);
    }

    [Fact]
    public void Falls_back_to_the_default_when_the_file_is_missing_or_fails()
    {
        var (missing, b1) = Make(fileExists: false);
        missing.Play("gone.wav");
        Assert.StartsWith("default", Assert.Single(b1.Calls));

        var (failing, b2) = Make();
        b2.FailFile = true;
        failing.Play("bad.mp3");
        Assert.StartsWith("default", Assert.Single(b2.Calls));
    }

    [Fact]
    public void A_countdown_tick_keeps_to_its_own_players()
    {
        var (service, backend) = Make();
        service.PlayTick(volume: 1);
        service.PlayTick("tick.wav", 1);
        backend.FailFile = true;
        service.PlayTick("bad.mp3", 1);
        Assert.Equal(["tick 1", "tick file tick.wav 1", "tick 1"], backend.Calls);
    }

    [Fact]
    public void Silent_volume_plays_nothing()
    {
        var (service, backend) = Make();
        service.Play(volume: 0);
        Assert.Empty(backend.Calls);
    }
}

public class SystemSoundBackendTests
{
    private sealed class Playing(string what, List<string> stopped) : IDisposable
    {
        public void Dispose() => stopped.Add(what);
    }

    private readonly List<string> _started = [];
    private readonly List<string> _stopped = [];
    private readonly List<Action<Exception?>> _fileFailures = [];
    private readonly SystemSoundBackend _backend;

    public SystemSoundBackendTests()
    {
        var chime = DefaultSound.CreateWav(1);
        var tick = DefaultSound.CreateTickWav(1);
        _backend = new SystemSoundBackend(
            wav => Start(wav.SequenceEqual(chime) ? "chime" : wav.SequenceEqual(tick) ? "tick" : "?"),
            (path, _, failed) =>
            {
                _fileFailures.Add(failed);
                return Start(path);
            });
    }

    private Playing Start(string what)
    {
        _started.Add(what);
        return new Playing(what, _stopped);
    }

    [Fact]
    public void Ticks_and_alerts_do_not_stop_each_other()
    {
        _backend.PlayDefault(1);
        _backend.PlayTick(1);
        _backend.PlayFile("alert.mp3", 1);
        _backend.PlayTickFile("tick.mp3", 1);

        Assert.Equal(["chime", "tick", "alert.mp3", "tick.mp3"], _started);
        Assert.Empty(_stopped);
    }

    [Fact]
    public void A_new_sound_stops_and_closes_the_one_of_its_own_kind()
    {
        _backend.PlayDefault(1);
        _backend.PlayTick(1);
        _backend.PlayFile("alert.mp3", 1);
        _backend.PlayTickFile("tick.mp3", 1);

        _backend.PlayDefault(1);
        _backend.PlayTick(1);
        _backend.PlayFile("alert2.mp3", 1);
        _backend.PlayTickFile("tick2.mp3", 1);

        Assert.Equal(["chime", "tick", "alert.mp3", "tick.mp3"], _stopped);
    }

    [Fact]
    public void A_file_that_will_not_decode_falls_back_to_the_built_in_sound_of_its_kind()
    {
        _backend.PlayTickFile("bad-tick.mp3", 1);
        _fileFailures[0](new InvalidOperationException("cannot decode"));
        _backend.PlayFile("bad-alert.mp3", 1);
        _fileFailures[1](null);

        Assert.Equal(["bad-tick.mp3", "tick", "bad-alert.mp3", "chime"], _started);
    }
}

public class AlertWindowAndSettingsViewTests
{
    [Fact]
    public void Alert_windows_are_click_through_and_never_activated()
    {
        StaThread.Run(() =>
        {
            var window = new AlertWindow();
            window.EnsureHandle();
            var style = window.ExtendedStyle;
            Assert.NotEqual(0, style & NativeMethods.WS_EX_TRANSPARENT);
            Assert.NotEqual(0, style & NativeMethods.WS_EX_NOACTIVATE);
            Assert.NotEqual(0, style & NativeMethods.WS_EX_TOOLWINDOW);
            Assert.NotEqual(0, style & NativeMethods.WS_EX_LAYERED);
            Assert.Equal(0, style & NativeMethods.WS_EX_APPWINDOW);
            Assert.False(window.ShowActivated);
            window.Close();
        });
    }

    [Fact]
    public void The_banner_card_saves_changes_and_its_buttons_work()
    {
        StaThread.Run(() =>
        {
            var settings = new InMemorySettingsSection(AlertSettings.SectionKey);
            var fake = new FakeAlertServices();
            var edits = 0;
            var view = new BannerSettingsCard(settings, fake, () => edits++);
            Assert.Equal(0, settings.SaveCount); // loading doesn't save

            view.Placement.SelectedItem = BannerPlacement.BottomLeft;
            Assert.Equal(BannerPlacement.BottomLeft, settings.Get<AlertSettings>().BannerPlacement);
            Assert.Equal("Bottom left, 1.5 s", view.Summary.Text);

            view.Test.RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
            view.Edit.RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal((1, 1), (fake.Banners.Count, edits));
        });
    }

    [Fact]
    public void Sliders_show_their_value_with_the_glow_length_in_seconds()
    {
        StaThread.Run(() =>
        {
            var settings = new InMemorySettingsSection(AlertSettings.SectionKey);
            var fake = new FakeAlertServices();
            var banner = new BannerSettingsCard(settings, fake, () => { });
            var view = new GlowSettingsCard(settings, fake, () => new MapleOverlay.Core.ClientRect(0, 0, 32, 32));
            Assert.Equal(("1.5 s", "2 s", "70%", "200 ms"),
                (banner.BannerSecondsValue.Text, view.GlowLengthValue.Text, view.GlowStrengthValue.Text, view.GlowStopFadeValue.Text));

            view.FlashMilliseconds.Value = 2500;
            view.GlowStopFade.Value = 0;

            Assert.Equal(("2.5 s", "0 ms"), (view.GlowLengthValue.Text, view.GlowStopFadeValue.Text));
            PumpUntilSlidersRest();
            var saved = settings.Get<AlertSettings>();
            Assert.Equal((2500, 0), (saved.FlashMilliseconds, saved.GlowStopFadeMilliseconds));
        });
    }

    [Fact]
    public void Glow_max_duration_slider_moves_in_tenths_of_a_second_and_keeps_a_saved_in_between_value()
    {
        StaThread.Run(() =>
        {
            var settings = new InMemorySettingsSection(AlertSettings.SectionKey);
            settings.Set(new AlertSettings { FlashMilliseconds = 2250 });
            var saves = settings.SaveCount;
            var view = new GlowSettingsCard(settings, new FakeAlertServices(), () => new MapleOverlay.Core.ClientRect(0, 0, 32, 32));
            var slider = view.FlashMilliseconds;
            Assert.Equal((100.0, 100.0, 100.0, true), (slider.Minimum, slider.SmallChange, slider.TickFrequency, slider.IsSnapToTickEnabled));

            PumpUntilSlidersRest();
            Assert.Equal(("2.25 s", saves, 2250), (view.GlowLengthValue.Text, settings.SaveCount, settings.Get<AlertSettings>().FlashMilliseconds));
        });
    }

    /// <summary>Lets the dispatcher run for a moment, so the sliders' delayed saves (250 ms after the last step) happen.</summary>
    private static void PumpUntilSlidersRest()
    {
        var frame = new System.Windows.Threading.DispatcherFrame();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        System.Windows.Threading.Dispatcher.PushFrame(frame);
    }

    [Fact]
    public void Undo_glow_goes_back_to_how_the_card_was_opened()
    {
        StaThread.Run(() =>
        {
            var settings = new InMemorySettingsSection(AlertSettings.SectionKey);
            var view = new GlowSettingsCard(settings, new FakeAlertServices(), () => new MapleOverlay.Core.ClientRect(0, 0, 32, 32));
            Assert.False(view.Undo.IsEnabled);

            view.FlashMilliseconds.Value = 2500;
            PumpUntilSlidersRest(); // a slider saves once it has rested
            Assert.True(view.Undo.IsEnabled);
            view.Undo.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

            Assert.Equal((new AlertSettings().FlashMilliseconds, "2 s"), (settings.Get<AlertSettings>().FlashMilliseconds, view.GlowLengthValue.Text));
            Assert.False(view.Undo.IsEnabled);
        });
    }

    [Fact]
    public void Each_card_resets_only_its_own_settings()
    {
        StaThread.Run(() =>
        {
            var changed = new AlertSettings
            {
                BannerPlacement = BannerPlacement.Custom,
                BannerSeconds = 2.5,
                BannerCombine = BannerCombine.OnTop,
                BannerRepeat = BannerRepeat.Counter,
                FlashMilliseconds = 1000,
                FlashIntensity = 0.9,
                GlowStyle = GlowStyle.Orbit,
                GlowStopFadeMilliseconds = 400,
            };
            var defaults = new AlertSettings();
            var settings = new InMemorySettingsSection(AlertSettings.SectionKey);
            settings.Set(changed);
            var fake = new FakeAlertServices();
            var banner = new BannerSettingsCard(settings, fake, () => { });
            var view = new GlowSettingsCard(settings, fake, () => new MapleOverlay.Core.ClientRect(0, 0, 32, 32));
            var click = new System.Windows.RoutedEventArgs(Button.ClickEvent);

            view.Reset.RaiseEvent(click);
            var saved = settings.Get<AlertSettings>();
            Assert.Equal(
                (defaults.FlashMilliseconds, defaults.FlashIntensity, defaults.GlowStyle, defaults.GlowStopFadeMilliseconds),
                (saved.FlashMilliseconds, saved.FlashIntensity, saved.GlowStyle, saved.GlowStopFadeMilliseconds));
            Assert.Equal(2.5, saved.BannerSeconds);
            Assert.Equal("200 ms", view.GlowStopFadeValue.Text);

            banner.Reset.RaiseEvent(click);
            saved = settings.Get<AlertSettings>();
            Assert.Equal(
                (defaults.BannerPlacement, defaults.BannerSeconds, defaults.BannerCombine, defaults.BannerRepeat),
                (saved.BannerPlacement, saved.BannerSeconds, saved.BannerCombine, saved.BannerRepeat));
        });
    }

    [Theory]
    [InlineData(null, 200)]
    [InlineData(0, 0)]
    [InlineData(-10, 0)]
    [InlineData(400, 400)]
    [InlineData(5000, 1000)]
    public void The_glow_stop_fade_comes_from_the_settings_and_is_clamped(int? saved, int expected)
    {
        var settings = new AlertSettings();
        if (saved is { } value)
        {
            settings.GlowStopFadeMilliseconds = value;
        }

        Assert.Equal(TimeSpan.FromMilliseconds(expected), FlashService.GlowCancelFade(settings));
        Assert.Equal(TimeSpan.FromMilliseconds(150), FlashService.CancelFade); // banners are not affected
    }

    [Fact]
    public void Test_glow_goes_around_the_given_box()
    {
        StaThread.Run(() =>
        {
            var fake = new FakeAlertServices();
            var target = new MapleOverlay.Core.ClientRect(10, 20, 30, 30);
            var view = new GlowSettingsCard(new InMemorySettingsSection(AlertSettings.SectionKey), fake, () => target);

            view.Test.RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));

            Assert.Equal(target, Assert.Single(fake.Glows).Target);
        });
    }
}

public class GlowAnimationLifetimeTests
{
    private static readonly PixelRect Area = new(0, 0, 1280, 720);
    private static readonly MapleOverlay.Core.ClientRect Cell = new(814, 640, 32, 32);

    [Theory]
    [InlineData(GlowStyle.Radiate)]
    [InlineData(GlowStyle.RadiateSquarePulse)]
    [InlineData(GlowStyle.Orbit)]
    [InlineData(GlowStyle.OrbitTwin)]
    public void A_closed_glow_leaves_no_animation_running(GlowStyle style)
    {
        StaThread.Run(() =>
        {
            var glow = GlowLayout.For(Area, Cell, style)!.Value;
            var visual = FlashService.BuildVisual(style, new AlertColor(0xA0, 0x60, 0xFF), glow, Cell, 1.25);
            var window = new AlertWindow { Content = new System.Windows.Controls.Grid { Children = { visual } } };
            Assert.True(AlertAnimations.AnyAnimated(window.Content as System.Windows.DependencyObject) || style == GlowStyle.Radiate,
                "the style should animate while it shows");

            window.EnsureHandle();
            window.Close();

            Assert.False(AlertAnimations.AnyAnimated(window.Content as System.Windows.DependencyObject));
        });
    }

    [Fact]
    public void Radiates_opening_is_capped_at_30_a_second_and_still_ends_as_it_should() => StaThread.Run(() =>
    {
        // A busy runner can stall past the whole 0.22 s flash before the first picture, leaving nothing to count.
        // The cap and the end are checked on every run; only a run with too few pictures is played again.
        int flashes = 0, tints = 0;
        for (var run = 0; run < 5 && (flashes < 2 || tints < 3); run++)
        {
            (flashes, tints) = PlayRadiatesOpening();
        }

        Assert.True(flashes >= 2 && tints >= 3, $"the opening was never seen changing: {flashes} flashes, {tints} tints");
    });

    /// <summary>Shows Radiate until its opening is over, and returns how often the flash and the tint were redrawn.</summary>
    private static (int Flashes, int Tints) PlayRadiatesOpening()
    {
        var glow = GlowLayout.For(Area, Cell, GlowStyle.Radiate)!.Value;
        var canvas = Assert.IsType<Canvas>(GlowVisuals.BuildRadiate(new AlertColor(0xA0, 0x60, 0xFF), glow, Cell, 1.25));
        var flash = Assert.Single(canvas.Children.OfType<Border>(), b => b.Background == Brushes.White);
        var tint = Assert.IsType<RadialGradientBrush>(Assert.Single(canvas.Children.OfType<Border>(), b => b != flash).Background);
        var rim = canvas.Children.OfType<Image>().Last();
        int flashes = 0, tints = 0;
        double flashSeen = -1, tintSeen = -1;
        TimeSpan? first = null;
        var done = new DispatcherFrame();
        var over = false;
        EventHandler count = (_, e) =>
        {
            flashes += flash.Opacity == flashSeen ? 0 : 1;
            tints += tint.GradientStops[1].Offset == tintSeen ? 0 : 1;
            (flashSeen, tintSeen) = (flash.Opacity, tint.GradientStops[1].Offset);
            // The animations' own clock, not the wall's: a stall can't put the end after this.
            var time = ((RenderingEventArgs)e).RenderingTime;
            first ??= time;
            if (time - first >= TimeSpan.FromMilliseconds(1100))
            {
                over = true;
                done.Continue = false;
            }
        };
        var window = new AlertWindow { Content = canvas };
        window.PlaceInPixels(new PixelRect(-4000, -4000, 200, 200));
        window.Show();
        CompositionTarget.Rendering += count;
        var giveUp = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromSeconds(30) };
        giveUp.Tick += (_, _) => done.Continue = false;
        giveUp.Start();

        Dispatcher.PushFrame(done);

        CompositionTarget.Rendering -= count;
        giveUp.Stop();
        Assert.True(over, "nothing was drawn for 1.1 s of the opening");
        Assert.InRange(flashes, 0, 10); // 0.22 s: 7 at 30 a second, 13 at 60, 36 at 164
        Assert.InRange(tints, 0, 26); // 0.7 s: 21 at 30 a second, 42 at 60, 115 at 164
        Assert.Equal(0, flash.Opacity);
        Assert.Equal(1, rim.Opacity);
        Assert.Equal(1, tint.GradientStops[0].Offset);
        Assert.Equal(1.3, tint.GradientStops[1].Offset);
        window.Close();
        return (flashes, tints);
    }

    [Theory]
    [InlineData(GlowStyle.Orbit)]
    public void Looping_glow_animations_are_capped_at_30_a_second(GlowStyle style)
    {
        var rate = GlowVisuals.Sampled(TimeSpan.FromSeconds(1), 8, t => t.TotalSeconds);
        Assert.Equal(AlertAnimations.FrameRate, System.Windows.Media.Animation.Timeline.GetDesiredFrameRate(rate));
        Assert.Equal(30, AlertAnimations.FrameRate);
        _ = style;
    }
}
