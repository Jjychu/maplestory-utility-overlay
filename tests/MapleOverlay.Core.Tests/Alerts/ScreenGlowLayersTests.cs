using MapleOverlay.Core.Alerts;

namespace MapleOverlay.Core.Tests.Alerts;

public class ScreenGlowLayersTests
{
    /// <summary>Boss Bind's shape without the module: a first layer with a second (and third) beside it.</summary>
    private sealed class Effect : IScreenGlowChoice
    {
        private readonly ScreenGlowOptions _first = new();

        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged
        {
            add => _first.PropertyChanged += value;
            remove => _first.PropertyChanged -= value;
        }

        public ScreenGlowOptions Second { get; } = new();

        ScreenGlowOptions? IScreenGlowChoice.Second => Second;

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

    private static (ScreenGlowPattern, string, double)? Look(Effect effect, int place) =>
        ScreenGlowLayers.At(effect, place) is { } l ? (l.Pattern, l.GlowColor, l.Intensity) : null;

    private static Effect WithGlow() => new() { Pattern = ScreenGlowPattern.Vignette, GlowColor = "#FF0000", Intensity = 0.3 };

    [Fact]
    public void The_glow_comes_back_as_it_was_after_layers_were_switched_on_without_it()
    {
        var effect = WithGlow();
        var glow = Look(effect, ScreenGlowLayers.Glow);

        ScreenGlowLayers.Use(effect, 0, true);
        ScreenGlowLayers.Use(effect, ScreenGlowLayers.Glow, false);
        Assert.Null(Look(effect, ScreenGlowLayers.Glow));
        ScreenGlowLayers.Use(effect, 1, true);
        ScreenGlowLayers.Use(effect, ScreenGlowLayers.Glow, true);

        Assert.Equal(glow, Look(effect, ScreenGlowLayers.Glow));
        Assert.Equal(3, ScreenGlowLayers.Active(effect).Count);
    }

    [Fact]
    public void Any_order_of_switching_keeps_all_three_layers()
    {
        var random = new Random(7);
        for (var run = 0; run < 200; run++)
        {
            var effect = WithGlow();
            ScreenGlowLayers.Use(effect, 0, true);
            ScreenGlowLayers.Use(effect, 1, true);
            (ScreenGlowLayers.At(effect, 0)!.Pattern, ScreenGlowLayers.At(effect, 0)!.GlowColor) = (ScreenGlowPattern.Embers, "#00FF00");
            (ScreenGlowLayers.At(effect, 1)!.Pattern, ScreenGlowLayers.At(effect, 1)!.GlowColor) = (ScreenGlowPattern.Mist, "#0000FF");
            var all = Enumerable.Range(0, 3).Select(p => Look(effect, p)).ToHashSet();

            for (var step = 0; step < 12; step++)
            {
                ScreenGlowLayers.Use(effect, random.Next(3), random.Next(2) == 0);
            }
            foreach (var place in new[] { 0, 1, ScreenGlowLayers.Glow })
            {
                ScreenGlowLayers.Use(effect, place, true);
            }

            Assert.Equal(all, Enumerable.Range(0, 3).Select(p => Look(effect, p)).ToHashSet());
        }
    }

    [Fact]
    public void What_follows_changes_made_together_runs_once_after_the_outermost_also_when_one_fails()
    {
        var ran = new List<string>();
        void Change(string name) => ChangesTogether.Then(ran, name, () => ran.Add(name));

        Change("a");
        Assert.Equal(["a"], ran);

        ChangesTogether.Make(() =>
        {
            Change("a");
            ChangesTogether.Make(() => Change("b"));
            Change("a");
            Assert.Equal(["a"], ran);
        });
        Assert.Equal(["a", "a", "b"], ran);

        Assert.Throws<InvalidOperationException>(() => ChangesTogether.Make(() =>
        {
            Change("c");
            throw new InvalidOperationException();
        }));
        Change("d");
        Assert.Equal(["a", "a", "b", "c", "d"], ran);
    }
}
