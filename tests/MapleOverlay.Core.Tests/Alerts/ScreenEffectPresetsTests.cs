using System.Reflection;
using MapleOverlay.Core.Alerts;
using MapleOverlay.TestSupport;

namespace MapleOverlay.Core.Tests.Alerts;

public class ScreenEffectPresetsTests
{
    /// <summary>A thing with a screen effect whose first layer is its own, as a skill or a summon is.</summary>
    private sealed class Target : IScreenGlowChoice
    {
        private readonly ScreenGlowOptions _first = new();

        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged
        {
            add => _first.PropertyChanged += value;
            remove => _first.PropertyChanged -= value;
        }

        public ScreenGlowOptions Layer2 { get; } = new();
        public ScreenGlowOptions? Second => Layer2;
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
        public int SizePercent { get => _first.SizePercent; set => _first.SizePercent = value; }
        public int Sides { get => _first.Sides; set => _first.Sides = value; }
        public ScreenGlowArea Area { get => _first.Area; set => _first.Area = value; }
        public bool Choppy { get => _first.Choppy; set => _first.Choppy = value; }
        public double LeadSeconds { get => _first.LeadSeconds; set => _first.LeadSeconds = value; }
    }

    // Every setting a layer has, found by reflection, so that one added later is covered too.
    private static readonly PropertyInfo[] Settings =
        [.. typeof(ScreenGlowOptions).GetProperties().Where(p => p.CanWrite && p.Name != nameof(ScreenGlowOptions.Third))];

    private static void Change(object layer)
    {
        foreach (var setting in Settings)
        {
            if (layer.GetType().GetProperty(setting.Name) is not { } property)
            {
                continue; // Enabled, on a first layer
            }
            var before = property.GetValue(layer);
            property.SetValue(layer, before switch
            {
                bool b => !b,
                int n when setting.Name is nameof(ScreenGlowOptions.Corners) or nameof(ScreenGlowOptions.Sides) => 5,
                int n => n == 0 ? 7 : n > 1000 ? n - 100 : n + 10,
                double d => d < 0.5 ? d + 1.5 : d - 0.2,
                ScreenGlowPattern => ScreenGlowPattern.ThornBriar,
                ScreenGlowMotion => ScreenGlowMotion.Heartbeat,
                ScreenGlowAfter => ScreenGlowAfter.RampDown,
                ScreenGlowArea => ScreenGlowArea.Edges,
                string => "#123456",
                _ => throw new InvalidOperationException($"Teach this test the setting {setting.Name}."),
            });
            Assert.NotEqual(before, property.GetValue(layer));
        }
    }

    private static void AssertSame(object expected, object actual)
    {
        foreach (var setting in Settings)
        {
            if (expected.GetType().GetProperty(setting.Name) is { } property)
            {
                Assert.Equal((setting.Name, property.GetValue(expected)), (setting.Name, property.GetValue(actual)));
            }
        }
    }

    [Fact]
    public void A_saved_preset_brings_back_every_setting_of_every_layer()
    {
        var section = new InMemorySettingsSection();
        var from = new Target();
        Change(from);
        Change(from.Layer2);
        Change(from.Layer2.EnsureThird());

        Assert.True(new ScreenEffectPresets(section, []).Save("Mine", from));
        var to = new Target();
        Assert.Single(new ScreenEffectPresets(section, []).Own).ApplyTo(to);

        AssertSame(from, to);
        AssertSame(from.Layer2, to.Layer2);
        AssertSame(from.Layer2.Third!, to.Layer2.Third!);
        Assert.True(new ScreenEffectPresets(section, []).Own[0].Matches(to));
    }

    [Fact]
    public void Applying_switches_off_layers_the_preset_has_not()
    {
        var presets = new ScreenEffectPresets(new InMemorySettingsSection(), []);
        presets.Save("One layer", new Target());
        var to = new Target();
        to.Layer2.Enabled = true;
        to.Layer2.EnsureThird().Enabled = true;
        Assert.False(presets.Own[0].Matches(to));

        presets.Own[0].ApplyTo(to);

        Assert.False(to.Layer2.Enabled);
        Assert.False(to.Layer2.Third!.Enabled);
        Assert.True(presets.Own[0].Matches(to));
    }

    [Fact]
    public void A_preset_is_a_copy_not_a_link()
    {
        var presets = new ScreenEffectPresets(new InMemorySettingsSection(), []);
        var from = new Target { Milliseconds = 3000 };
        presets.Save("Mine", from);
        from.Milliseconds = 5000;
        var to = new Target();
        presets.Own[0].ApplyTo(to);
        to.Milliseconds = 7000;

        Assert.Equal(3000, presets.Own[0].First.Milliseconds);
    }

    [Fact]
    public void Saving_under_a_name_again_replaces_it()
    {
        var presets = new ScreenEffectPresets(new InMemorySettingsSection(), []);
        presets.Save("Mine", new Target());
        presets.Save("  mine ", new Target { Milliseconds = 4000 });

        Assert.Equal(4000, Assert.Single(presets.Own).First.Milliseconds);
    }

    [Fact]
    public void Ready_made_names_empty_names_and_a_full_list_are_refused()
    {
        var presets = new ScreenEffectPresets(new InMemorySettingsSection(), [new ScreenEffectPreset { Name = "Chaos" }]);

        Assert.False(presets.Save("chaos", new Target()));
        Assert.False(presets.Save("  ", new Target()));
        for (var i = 0; i < ScreenEffectPresets.MaxOwn; i++)
        {
            Assert.True(presets.Save($"P{i}", new Target()));
        }
        Assert.False(presets.Save("One more", new Target()));
        Assert.True(presets.Save("P0", new Target()));
    }

    [Fact]
    public void Rename_and_delete_change_only_the_players_own()
    {
        var presets = new ScreenEffectPresets(new InMemorySettingsSection(), [new ScreenEffectPreset { Name = "Chaos" }]);
        presets.Save("A", new Target());
        presets.Save("B", new Target());

        Assert.False(presets.Rename("A", "b"));
        Assert.False(presets.Rename("A", "Chaos"));
        Assert.True(presets.Rename("A", "a"));
        Assert.False(presets.Delete("Chaos"));
        Assert.True(presets.Delete("B"));
        Assert.Equal("a", Assert.Single(presets.Own).Name);
    }

    [Fact]
    public void The_ready_made_list_ships_with_the_build() =>
        Assert.Equal(["Final Showdown", "Haunted", "Twinkle Twinkle"], ScreenEffectPresets.LoadReadyMade().Select(p => p.Name));
}
