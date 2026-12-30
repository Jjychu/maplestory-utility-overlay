using MapleOverlay.App.Overlay;
using MapleOverlay.TestSupport;

namespace MapleOverlay.App.Tests.Overlay;

public class ModuleEnablementTests
{
    [Fact]
    public void Modules_are_enabled_unless_turned_off()
    {
        var enablement = new ModuleEnablement(new InMemorySettingsSection(ModuleEnablement.SectionKey));

        Assert.True(enablement.IsEnabled("fatal"));
    }

    [Fact]
    public void Turning_off_and_on_is_saved_once_per_change()
    {
        var section = new InMemorySettingsSection(ModuleEnablement.SectionKey);
        var enablement = new ModuleEnablement(section);

        enablement.SetEnabled("fatal", false);
        enablement.SetEnabled("fatal", false);
        Assert.False(enablement.IsEnabled("fatal"));
        Assert.True(enablement.IsEnabled("rebuff"));
        Assert.Equal(new[] { "fatal" }, section.Get<ModuleEnablement.ModuleStates>().Disabled);

        enablement.SetEnabled("fatal", true);
        enablement.SetEnabled("fatal", true);
        Assert.True(enablement.IsEnabled("fatal"));
        Assert.Equal(2, section.SaveCount);
    }
}

public class WidgetLayoutTests
{
    [Theory]
    [InlineData(1280, 720)]
    [InlineData(1920, 1080)]
    [InlineData(2560, 1440)]
    public void The_recording_label_starts_between_the_boss_bar_and_the_timer(int width, int height)
    {
        var layout = new WidgetLayout(new InMemorySettingsSection(WidgetLayout.SectionKey));
        layout.SetClientSize(new PixelRect(0, 0, width, height));

        var at = layout.GetPosition("damage-graph", 5);

        var ui = Math.Max(1, height / 768.0);
        Assert.Equal(width / 2, at.X + 28);
        Assert.InRange(at.Y, 20 * ui, 58 * ui - 22);
    }

    [Fact]
    public void Widgets_without_a_saved_position_get_a_column_of_default_slots()
    {
        var layout = new WidgetLayout(new InMemorySettingsSection(WidgetLayout.SectionKey));

        Assert.Equal(new PixelPoint(16, 16), layout.GetPosition("a", 0));
        Assert.Equal(new PixelPoint(16, 16 + 2 * WidgetLayout.DefaultStep), layout.GetPosition("c", 2));
    }

    [Fact]
    public void Saved_positions_are_keyed_by_module_id_and_survive_a_reload()
    {
        var section = new InMemorySettingsSection(WidgetLayout.SectionKey);
        new WidgetLayout(section).SetPosition("skill-notifier", new PixelPoint(300, 40));

        var reloaded = new WidgetLayout(section);

        Assert.Equal(new PixelPoint(300, 40), reloaded.GetPosition("skill-notifier", 5));
        Assert.Equal(300, section.Get<WidgetLayout.LayoutData>().Widgets["skill-notifier"].X);
    }

    [Fact]
    public void Setting_the_same_position_again_does_not_save()
    {
        var section = new InMemorySettingsSection(WidgetLayout.SectionKey);
        var layout = new WidgetLayout(section);

        layout.SetPosition("a", new PixelPoint(1, 2));
        layout.SetPosition("a", new PixelPoint(1, 2));

        Assert.Equal(1, section.SaveCount);
    }

    [Fact]
    public void Files_with_only_x_and_y_read_as_scale_1_and_unknown_widgets_too()
    {
        var section = new InMemorySettingsSection(WidgetLayout.SectionKey);
        section.Set(new System.Text.Json.Nodes.JsonObject
        {
            ["widgets"] = new System.Text.Json.Nodes.JsonObject
            {
                ["fatal"] = new System.Text.Json.Nodes.JsonObject { ["x"] = 40, ["y"] = 50 },
            },
        });
        var layout = new WidgetLayout(section);

        Assert.Equal(new PixelPoint(40, 50), layout.GetPosition("fatal", 0));
        Assert.Equal(1, layout.GetScale("fatal"));
        Assert.Equal(1, layout.GetScale("unknown"));
    }

    [Fact]
    public void Scale_is_saved_clamped_and_moving_keeps_it()
    {
        var section = new InMemorySettingsSection(WidgetLayout.SectionKey);
        var layout = new WidgetLayout(section);

        layout.SetPosition("a", new PixelPoint(5, 6));
        layout.SetScale("a", 100, new PixelPoint(0, 0));
        Assert.Equal(WidgetLayout.MaxScale, layout.GetScale("a"));
        layout.SetScale("a", 0.01, new PixelPoint(0, 0));
        Assert.Equal(WidgetLayout.MinScale, layout.GetScale("a"));
        layout.SetScale("a", 1.5, new PixelPoint(0, 0));
        layout.SetPosition("a", new PixelPoint(9, 9));

        Assert.Equal(1.5, new WidgetLayout(section).GetScale("a"));
        Assert.Equal(new PixelPoint(9, 9), new WidgetLayout(section).GetPosition("a", 0));
        Assert.Equal(1.5, section.Get<WidgetLayout.LayoutData>().Widgets["a"].Scale);
    }

    [Fact]
    public void Setting_a_scale_for_an_unplaced_widget_stores_the_given_position_and_same_scale_does_not_save()
    {
        var section = new InMemorySettingsSection(WidgetLayout.SectionKey);
        var layout = new WidgetLayout(section);

        layout.SetScale("a", 2, new PixelPoint(16, 80));
        layout.SetScale("a", 2, new PixelPoint(16, 80));

        Assert.Equal(1, section.SaveCount);
        Assert.Equal(new PixelPoint(16, 80), layout.GetPosition("a", 7));
    }

    [Theory]
    [InlineData(double.NaN, 1)]
    [InlineData(0, 1)]
    [InlineData(-2, 1)]
    [InlineData(1.25, 1.25)]
    [InlineData(99, WidgetLayout.MaxScale)]
    [InlineData(0.1, WidgetLayout.MinScale)]
    public void ClampScale_handles_bad_values(double value, double expected) =>
        Assert.Equal(expected, WidgetLayout.ClampScale(value));

    [Theory]
    [InlineData(10, 20, 10, 20)]       // inside
    [InlineData(-5, -9, 0, 0)]         // off the top-left
    [InlineData(950, 700, 900, 650)]   // off the bottom-right: widget stays fully visible
    public void Clamp_keeps_a_widget_inside_the_area(double x, double y, double expectedX, double expectedY)
    {
        Assert.Equal((expectedX, expectedY), WidgetLayout.Clamp(x, y, 100, 50, 1000, 700));
    }

    [Fact]
    public void Clamp_keeps_the_top_left_visible_when_the_widget_is_bigger_than_the_area()
    {
        Assert.Equal((0d, 0d), WidgetLayout.Clamp(50, 50, 500, 500, 200, 200));
        Assert.Equal((0d, 0d), WidgetLayout.Clamp(double.NaN, 5, 10, 10, 0, 0));
    }
}

public class PixelConversionTests
{
    [Theory]
    [InlineData(150, 1.0, 150)]
    [InlineData(150, 1.5, 100)]
    [InlineData(250, 1.25, 200)]
    public void Pixels_to_dips_divides_by_the_monitor_scale(int pixels, double scale, double dips)
    {
        Assert.Equal(dips, PixelConversion.ToDips(pixels, scale), 6);
    }

    [Fact]
    public void Round_trip_at_fractional_scales_lands_on_the_same_pixel()
    {
        foreach (var scale in new[] { 1.0, 1.25, 1.5, 1.75, 2.0, 2.25 })
        {
            for (var px = 0; px < 3000; px += 7)
            {
                Assert.Equal(px, PixelConversion.ToPixels(PixelConversion.ToDips(px, scale), scale));
            }
        }
    }

    [Fact]
    public void Rejects_a_bad_scale()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PixelConversion.ToDips(1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => PixelConversion.ToPixels(1, double.NaN));
    }
}

public class OffByDefaultModuleTests
{
    [Fact]
    public void The_damage_graph_module_starts_off() =>
        Assert.False(new ModuleEnablement(new InMemorySettingsSection(ModuleEnablement.SectionKey)).IsEnabled(
            MapleOverlay.Features.DamageGraph.DamageGraphModule.ModuleId));

    [Fact]
    public void The_boss_bind_module_starts_off_and_stays_on_once_turned_on()
    {
        var section = new InMemorySettingsSection(ModuleEnablement.SectionKey);
        var enablement = new ModuleEnablement(section);

        Assert.False(enablement.IsEnabled("boss-bind"));
        Assert.True(enablement.IsEnabled("fatal"));

        enablement.SetEnabled("boss-bind", true);
        enablement.SetEnabled("boss-bind", true);
        Assert.True(enablement.IsEnabled("boss-bind"));
        Assert.Equal(new[] { "boss-bind" }, section.Get<ModuleEnablement.ModuleStates>().Enabled);
        Assert.Empty(section.Get<ModuleEnablement.ModuleStates>().Disabled);
        Assert.Equal(1, section.SaveCount);

        enablement.SetEnabled("boss-bind", false);
        Assert.False(enablement.IsEnabled("boss-bind"));
        Assert.Empty(section.Get<ModuleEnablement.ModuleStates>().Enabled);
    }
}
