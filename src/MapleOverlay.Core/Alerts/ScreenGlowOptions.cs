using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace MapleOverlay.Core.Alerts;

/// <summary>The screen's corners, for the patterns that are drawn only there.</summary>
[Flags]
public enum ScreenCorners
{
    TopLeft = 1,
    TopRight = 2,
    BottomRight = 4,
    BottomLeft = 8,
    All = 15,
}

/// <summary>The screen's sides, for the patterns that can be shown along only some of them.</summary>
[Flags]
public enum ScreenSides
{
    Top = 1,
    Right = 2,
    Bottom = 4,
    Left = 8,
    All = 15,
}

/// <summary>Where a pattern's particles show, for the patterns that let it be picked (<see cref="ScreenGlowLimits.HasArea"/>).</summary>
public enum ScreenGlowArea
{
    /// <summary>Not picked: where the pattern has always had them (<see cref="ScreenGlowLimits.OwnArea"/>).</summary>
    Own = 0,

    /// <summary>All over the screen.</summary>
    WholeScreen = 1,

    /// <summary>Near the edges, the middle clear; what falls or rises does so only along the left and right sides, what blows sideways only along the top and bottom.</summary>
    Edges = 2,
}

/// <summary>Something that keeps its own screen glow look; raises a change for each property.</summary>
public interface IScreenGlowChoice : IGlowColorChoice
{
    ScreenGlowPattern Pattern { get; set; }

    ScreenGlowMotion Motion { get; set; }

    /// <summary>Peak strength, 0.1-1.</summary>
    double Intensity { get; set; }

    /// <summary>How long it lasts, in ms.</summary>
    int Milliseconds { get; set; }

    /// <summary>How long it takes to fade out, in ms (0: gone at once).</summary>
    int FadeMilliseconds { get; set; }

    /// <summary>How long it takes to come up, in ms (0: at once).</summary>
    int FadeInMilliseconds { get; set; }

    /// <summary>How fast the pattern itself moves or builds up, in percent of normal (<see cref="ScreenGlowLimits.Moves"/>).</summary>
    int PatternSpeed { get; set; }

    /// <summary>How fast the repeating motions go, in percent of normal.</summary>
    int MotionSpeed { get; set; }

    /// <summary>For the motions that play in cycles (<see cref="ScreenGlowMotions.HasCycles"/>): how many times, or 0 to keep repeating.</summary>
    int Cycles { get; set; }

    /// <summary>What comes after the last of those cycles.</summary>
    ScreenGlowAfter After { get; set; }

    /// <summary>Where there is a ramp (<see cref="ScreenGlowMotions.HasRampTime"/>): how long the climb or the drop takes, in ms.</summary>
    int RampMilliseconds { get; set; }

    /// <summary>For Cinema bars: how far each bar reaches in from its edge, in percent of the screen's height.</summary>
    int BarPercent { get; set; }

    /// <summary>For the patterns that build up (<see cref="ScreenGlowLimits.CanRepeat"/>): start over, rather than hold.</summary>
    bool Repeat { get; set; }

    /// <summary>For the patterns drawn in the corners (<see cref="ScreenGlowLimits.HasCorners"/>): which of them, as <see cref="ScreenCorners"/>.</summary>
    int Corners
    {
        get => (int)ScreenCorners.All;
        set { }
    }

    /// <summary>For the patterns that have a size (<see cref="ScreenGlowLimits.HasSize"/>): how thick or deep, in percent of normal.</summary>
    int SizePercent
    {
        get => ScreenGlowLimits.DefaultSizePercent;
        set { }
    }

    /// <summary>For the patterns drawn along the sides (<see cref="ScreenGlowLimits.HasSides"/>): which of them, as <see cref="ScreenSides"/>.</summary>
    int Sides
    {
        get => (int)ScreenSides.All;
        set { }
    }

    /// <summary>For the particle patterns (<see cref="ScreenGlowLimits.HasArea"/>): where on the screen they are.</summary>
    ScreenGlowArea Area
    {
        get => ScreenGlowArea.Own;
        set { }
    }

    /// <summary>For the patterns that Windows moves (<see cref="ScreenGlowLimits.CanBeChoppy"/>): all parts hold still between 20 steps a second.</summary>
    bool Choppy
    {
        get => false;
        set { }
    }

    /// <summary>The second layer that can be shown with it, from the other category (<see cref="ScreenGlowLimits.IsFrame"/>); null where there is none to set.</summary>
    ScreenGlowOptions? Second => null;

    /// <summary>Whether it goes off ahead of something, so that a layer can start early.</summary>
    bool HasLead => false;

    /// <summary>Where <see cref="HasLead"/>: how many seconds early this layer starts (0: not early).</summary>
    double LeadSeconds
    {
        get => 0;
        set { }
    }
}

/// <summary>The ranges every screen glow's options share (the Skill notifier, Summons and Boss Bind).</summary>
public static class ScreenGlowLimits
{
    public const double MinIntensity = 0.1;
    public const double MaxIntensity = 1;
    public const double DefaultIntensity = 0.7;
    public const int MinMilliseconds = 200;
    public const int MaxMilliseconds = 30000;
    public const int DefaultMilliseconds = 2000;
    public const int MaxFadeMilliseconds = 5000;
    public const int DefaultFadeMilliseconds = 500;
    public const int MinPatternSpeed = 25;

    /// <summary>Kept at twice normal, so that nothing comes near flashing.</summary>
    public const int MaxPatternSpeed = 200;
    public const int DefaultPatternSpeed = 100;

    /// <summary>Whether anything in the pattern moves, so that it has a speed.</summary>
    public static bool Moves(ScreenGlowPattern pattern) => !IsBasic(pattern);

    public const int MaxFadeInMilliseconds = 5000;
    public const int DefaultFadeInMilliseconds = 60;

    /// <summary>The most a layer can start before the skill is ready, in seconds.</summary>
    public const int MaxLeadSeconds = 30;
    public const int MinMotionSpeed = 25;
    public const int MaxMotionSpeed = 300;
    public const int DefaultMotionSpeed = 100;

    /// <summary>The most times a motion can be set to play before it settles.</summary>
    public const int MaxCycles = 20;
    public const int MinRampMilliseconds = 200;
    public const int MaxRampMilliseconds = 10000;
    public const int DefaultRampMilliseconds = 3000;
    public const int MinBarPercent = 2;
    public const int MaxBarPercent = 20;
    public const int DefaultBarPercent = 6;

    /// <summary>The bar size to put in a look: only Cinema bars has one.</summary>
    public static int? BarPercentFor(ScreenGlowPattern pattern, int percent) => pattern == ScreenGlowPattern.CinemaBars ? percent : null;

    /// <summary>The patterns drawn only in the corners, so the corners can be picked.</summary>
    public static bool HasCorners(ScreenGlowPattern pattern) => pattern is ScreenGlowPattern.CornerBlooms or ScreenGlowPattern.Bloom or ScreenGlowPattern.CornerMarks;

    public const int MinSizePercent = 25;
    public const int MaxSizePercent = 250;
    public const int DefaultSizePercent = 100;

    /// <summary>The patterns whose thickness or depth can be set.</summary>
    public static bool HasSize(ScreenGlowPattern pattern) => pattern is ScreenGlowPattern.Edges or ScreenGlowPattern.Vignette
        or ScreenGlowPattern.SolidFrame or ScreenGlowPattern.NeonFrame or ScreenGlowPattern.CornerMarks;

    /// <summary>The size to put in a look: null is normal size.</summary>
    public static int? SizePercentFor(ScreenGlowPattern pattern, int percent) => HasSize(pattern) && percent != DefaultSizePercent ? percent : null;

    /// <summary>The patterns drawn along the sides, so the sides can be picked.</summary>
    public static bool HasSides(ScreenGlowPattern pattern) => pattern is ScreenGlowPattern.Edges or ScreenGlowPattern.SolidFrame;

    /// <summary>The particle patterns that can be all over the screen or only near its edges.</summary>
    public static bool HasArea(ScreenGlowPattern pattern) => pattern is ScreenGlowPattern.Rain or ScreenGlowPattern.Embers or ScreenGlowPattern.PetalFall
        or ScreenGlowPattern.Fireworks or ScreenGlowPattern.SparkleEdge or ScreenGlowPattern.Fireflies
        or ScreenGlowPattern.Sandstorm or ScreenGlowPattern.PetalGust or ScreenGlowPattern.RavenFlock or ScreenGlowPattern.DiamondDust;

    /// <summary>Where the particles of <paramref name="pattern"/> are when nothing is picked.</summary>
    public static ScreenGlowArea OwnArea(ScreenGlowPattern pattern) =>
        pattern is ScreenGlowPattern.SparkleEdge or ScreenGlowPattern.Fireflies ? ScreenGlowArea.Edges : ScreenGlowArea.WholeScreen;

    /// <summary>Where the particles of <paramref name="pattern"/> are with <paramref name="picked"/> set: whole screen or edges, never "own".</summary>
    public static ScreenGlowArea AreaOf(ScreenGlowPattern pattern, ScreenGlowArea picked) =>
        HasArea(pattern) && picked is ScreenGlowArea.WholeScreen or ScreenGlowArea.Edges ? picked : OwnArea(pattern);

    /// <summary>What to save when <paramref name="picked"/> is chosen for <paramref name="pattern"/>: its own place is saved as not picked, so it still matches its preset.</summary>
    public static ScreenGlowArea AreaFor(ScreenGlowPattern pattern, ScreenGlowArea picked) => picked == OwnArea(pattern) ? ScreenGlowArea.Own : picked;

    /// <summary>The patterns that Windows moves at the screen's own rate, so they can be held still between steps. WPF draws the other moving ones 20 times a second (Speed lines 12) anyway.</summary>
    public static bool CanBeChoppy(ScreenGlowPattern pattern) => pattern is ScreenGlowPattern.Rain or ScreenGlowPattern.Embers or ScreenGlowPattern.Aurora
        or ScreenGlowPattern.SparkleEdge or ScreenGlowPattern.Scanline or ScreenGlowPattern.PetalFall or ScreenGlowPattern.Fireflies or ScreenGlowPattern.Fireworks
        or ScreenGlowPattern.CinemaBars or ScreenGlowPattern.CornerBlooms or ScreenGlowPattern.Sandstorm
        or ScreenGlowPattern.Bloom or ScreenGlowPattern.ConstellationDrift or ScreenGlowPattern.PetalGust or ScreenGlowPattern.Mist or ScreenGlowPattern.BladeFlurry
        or ScreenGlowPattern.ChaosClaws or ScreenGlowPattern.ChaosBurst or ScreenGlowPattern.DiamondDust or ScreenGlowPattern.RavenFlock or ScreenGlowPattern.TalismanBurst
        or ScreenGlowPattern.TalismanBurn or ScreenGlowPattern.CollapsingStar or ScreenGlowPattern.SpellCircle or ScreenGlowPattern.LastSecond;

    /// <summary>A saved choice of sides; none at all means all of them.</summary>
    public static int ValidSides(int sides) => (sides & (int)ScreenSides.All) is var picked and not 0 ? picked : (int)ScreenSides.All;

    /// <summary>A saved choice of corners; none at all means all of them.</summary>
    public static int ValidCorners(int corners) => (corners & (int)ScreenCorners.All) is var picked and not 0 ? picked : (int)ScreenCorners.All;

    /// <summary>The patterns that build up on the screen, so they can either stay there or start over.</summary>
    public static bool CanRepeat(ScreenGlowPattern pattern) => pattern is ScreenGlowPattern.CinemaBars or ScreenGlowPattern.CornerBlooms
        or ScreenGlowPattern.BladeCuts or ScreenGlowPattern.Constellation
        or ScreenGlowPattern.BlossomBranch or ScreenGlowPattern.ThornBriar or ScreenGlowPattern.BambooGrove or ScreenGlowPattern.GildedDeco;

    /// <summary>
    /// The two kinds of pattern: frames, which appear and then hold, and effects, which keep moving. A screen glow can
    /// have one of each.
    /// </summary>
    public static bool IsFrame(ScreenGlowPattern pattern) => pattern is ScreenGlowPattern.Edges or ScreenGlowPattern.Vignette
        or ScreenGlowPattern.WholeScreen or ScreenGlowPattern.SolidFrame or ScreenGlowPattern.NeonFrame or ScreenGlowPattern.CornerMarks
        or ScreenGlowPattern.CinemaBars or ScreenGlowPattern.CornerBlooms or ScreenGlowPattern.BladeCuts or ScreenGlowPattern.Constellation;

    /// <summary>The plain glows: a still tint, with no shape or movement of its own. A screen glow can have one besides its two layers.</summary>
    public static bool IsBasic(ScreenGlowPattern pattern) => pattern is ScreenGlowPattern.Edges or ScreenGlowPattern.Vignette or ScreenGlowPattern.WholeScreen
        or ScreenGlowPattern.SolidFrame or ScreenGlowPattern.NeonFrame or ScreenGlowPattern.CornerMarks;

    /// <summary>The order layers are drawn in: a plain glow at the bottom, effects over it, frames on top.</summary>
    public static int DrawOrder(ScreenGlowPattern pattern) => IsBasic(pattern) ? 0 : IsFrame(pattern) ? 2 : 1;

    /// <summary>
    /// The layers shown along with the first: those of <paramref name="second"/> and its <see cref="ScreenGlowOptions.Third"/>
    /// that are switched on, at most one plain glow and two others in all.
    /// </summary>
    public static IReadOnlyList<ScreenGlowOptions> ExtraLayers(ScreenGlowPattern primary, ScreenGlowOptions? second)
    {
        var basics = IsBasic(primary) ? 1 : 0;
        var others = 1 - basics;
        List<ScreenGlowOptions> extras = [];
        foreach (var layer in new[] { second, second?.Third })
        {
            if (layer is { Enabled: true } && (IsBasic(layer.Pattern) ? basics++ < 1 : others++ < 2))
            {
                extras.Add(layer);
            }
        }
        return extras;
    }

    /// <summary>
    /// <paramref name="primary"/> with <paramref name="second"/> and its third layer shown along with it, those that are
    /// switched on (<see cref="ExtraLayers"/>), each hung on the one before. Each lasts its own max duration, moved by
    /// whatever <paramref name="primaryLength"/> is beyond the first's (an early warning that goes on into the ready
    /// alert).
    /// </summary>
    public static ScreenGlowLook Combine(ScreenGlowLook primary, int primaryMilliseconds, TimeSpan primaryLength, ScreenGlowOptions? second)
    {
        var extras = ExtraLayers(primary.Pattern, second);
        if (extras.Count == 0)
        {
            return primary;
        }
        ScreenGlowSecond? next = null;
        var shortest = TimeSpan.FromMilliseconds(MinMilliseconds);
        for (var i = extras.Count - 1; i >= 0; i--)
        {
            var layer = extras[i];
            var length = primaryLength + TimeSpan.FromMilliseconds(layer.Milliseconds - primaryMilliseconds);
            var look = LookOf(layer) with { Hold = primary.Hold, Second = next };
            next = new ScreenGlowSecond(
                AlertColor.ParseOr(layer.GlowColor, AlertColor.DefaultGlow), layer.Intensity, length > shortest ? length : shortest, look);
        }
        return primary with { Second = next };
    }

    /// <summary>The look to hand the flash service for <paramref name="choice"/>, with its second layer.</summary>
    public static ScreenGlowLook LookOf(IScreenGlowChoice choice)
    {
        ArgumentNullException.ThrowIfNull(choice);
        var look = new ScreenGlowLook(
            choice.Pattern, choice.Motion, Hold: false, NoFade: choice.FadeMilliseconds <= 0, FadeMilliseconds: choice.FadeMilliseconds,
            RampMilliseconds: ScreenGlowMotions.HasRampTime(choice.Motion, choice.Cycles, choice.After) ? choice.RampMilliseconds : null, Speed: choice.MotionSpeed / 100.0, BarPercent: BarPercentFor(choice.Pattern, choice.BarPercent), Repeat: CanRepeat(choice.Pattern) && choice.Repeat, FadeInMilliseconds: choice.FadeInMilliseconds, PatternSpeed: choice.PatternSpeed / 100.0, Corners: choice.Corners, SizePercent: SizePercentFor(choice.Pattern, choice.SizePercent), Sides: choice.Sides, Area: choice.Area, Choppy: CanBeChoppy(choice.Pattern) && choice.Choppy, Cycles: ScreenGlowMotions.CyclesFor(choice.Motion, choice.Cycles), After: choice.After);
        return Combine(look, choice.Milliseconds, TimeSpan.FromMilliseconds(choice.Milliseconds), choice.Second);
    }

    /// <summary>Gives <paramref name="to"/> every value of <paramref name="from"/>, to move a layer into the other's place.</summary>
    public static void CopyLayer(IScreenGlowChoice from, IScreenGlowChoice to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        to.Pattern = from.Pattern;
        to.GlowColor = from.GlowColor;
        to.Motion = from.Motion;
        to.Intensity = from.Intensity;
        to.Milliseconds = from.Milliseconds;
        to.FadeMilliseconds = from.FadeMilliseconds;
        to.FadeInMilliseconds = from.FadeInMilliseconds;
        to.PatternSpeed = from.PatternSpeed;
        to.MotionSpeed = from.MotionSpeed;
        to.Cycles = from.Cycles;
        to.After = from.After;
        to.RampMilliseconds = from.RampMilliseconds;
        to.BarPercent = from.BarPercent;
        to.Repeat = from.Repeat;
        to.Corners = from.Corners;
        to.SizePercent = from.SizePercent;
        to.Sides = from.Sides;
        to.Area = from.Area;
        to.Choppy = from.Choppy;
        to.LeadSeconds = from.LeadSeconds;
    }

    /// <summary>Shows the screen glow <paramref name="choice"/> describes (the settings pages' Test button, and the alert itself).</summary>
    public static void Flash(IFlashService flash, IScreenGlowChoice choice)
    {
        ArgumentNullException.ThrowIfNull(flash);
        ArgumentNullException.ThrowIfNull(choice);
        flash.FlashBorder(
            AlertColor.ParseOr(choice.GlowColor, AlertColor.DefaultGlow), choice.Intensity,
            TimeSpan.FromMilliseconds(choice.Milliseconds), LookOf(choice));
    }
}

/// <summary>A screen glow's own look, kept as one piece a feature can hold and save with its settings.</summary>
public sealed class ScreenGlowOptions : IScreenGlowChoice
{
    private string _glowColor = AlertColor.DefaultGlow.ToHex();
    private ScreenGlowPattern _pattern;
    private ScreenGlowMotion _motion;
    private int _cycles;
    private ScreenGlowAfter _after;
    private double _intensity = ScreenGlowLimits.DefaultIntensity;
    private int _milliseconds = ScreenGlowLimits.DefaultMilliseconds;
    private int _fadeMilliseconds = ScreenGlowLimits.DefaultFadeMilliseconds;
    private int _motionSpeed = ScreenGlowLimits.DefaultMotionSpeed;
    private int _fadeInMilliseconds = ScreenGlowLimits.DefaultFadeInMilliseconds;
    private double _leadSeconds;
    private int _patternSpeed = ScreenGlowLimits.DefaultPatternSpeed;
    private int _rampMilliseconds = ScreenGlowLimits.DefaultRampMilliseconds;
    private int _barPercent = ScreenGlowLimits.DefaultBarPercent;
    private bool _repeat;
    private int _corners = (int)ScreenCorners.All;
    private int _sizePercent = ScreenGlowLimits.DefaultSizePercent;
    private int _sides = (int)ScreenSides.All;
    private ScreenGlowArea _area;
    private bool _choppy;
    private bool _enabled;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary><c>#RRGGBB</c>; text that isn't a colour keeps the old one.</summary>
    public string GlowColor
    {
        get => _glowColor;
        set
        {
            if (AlertColor.TryParse(value, out var color))
            {
                Set(ref _glowColor, color.ToHex());
            }
        }
    }

    [JsonConverter(typeof(LenientEnumConverter<ScreenGlowPattern>))]
    public ScreenGlowPattern Pattern
    {
        get => _pattern;
        set => Set(ref _pattern, Enum.IsDefined(value) ? value : ScreenGlowPattern.Edges);
    }

    [JsonConverter(typeof(LenientEnumConverter<ScreenGlowMotion>))]
    public ScreenGlowMotion Motion
    {
        get => _motion;
        set => Set(ref _motion, Enum.IsDefined(value) ? value : ScreenGlowMotion.Steady);
    }

    public int Cycles
    {
        get => _cycles;
        set => Set(ref _cycles, Math.Clamp(value, 0, ScreenGlowLimits.MaxCycles));
    }

    [JsonConverter(typeof(LenientEnumConverter<ScreenGlowAfter>))]
    public ScreenGlowAfter After
    {
        get => _after;
        set => Set(ref _after, Enum.IsDefined(value) ? value : ScreenGlowAfter.Steady);
    }

    public double Intensity
    {
        get => _intensity;
        set => Set(ref _intensity, double.IsFinite(value) ? Math.Clamp(value, ScreenGlowLimits.MinIntensity, ScreenGlowLimits.MaxIntensity) : _intensity);
    }

    public int Milliseconds
    {
        get => _milliseconds;
        set => Set(ref _milliseconds, Math.Clamp(value, ScreenGlowLimits.MinMilliseconds, ScreenGlowLimits.MaxMilliseconds));
    }

    public int FadeMilliseconds
    {
        get => _fadeMilliseconds;
        set => Set(ref _fadeMilliseconds, Math.Clamp(value, 0, ScreenGlowLimits.MaxFadeMilliseconds));
    }

    public int FadeInMilliseconds
    {
        get => _fadeInMilliseconds;
        set => Set(ref _fadeInMilliseconds, Math.Clamp(value, 0, ScreenGlowLimits.MaxFadeInMilliseconds));
    }

    /// <summary>As a second layer of Burst or Mini burst: how many seconds before it is ready this layer starts (0: when it is ready).</summary>
    public double LeadSeconds
    {
        get => _leadSeconds;
        set => Set(ref _leadSeconds, Math.Clamp(Math.Round(value, 1), 0, ScreenGlowLimits.MaxLeadSeconds));
    }

    public int PatternSpeed
    {
        get => _patternSpeed;
        set => Set(ref _patternSpeed, Math.Clamp(value, ScreenGlowLimits.MinPatternSpeed, ScreenGlowLimits.MaxPatternSpeed));
    }

    public int MotionSpeed
    {
        get => _motionSpeed;
        set => Set(ref _motionSpeed, Math.Clamp(value, ScreenGlowLimits.MinMotionSpeed, ScreenGlowLimits.MaxMotionSpeed));
    }

    public int RampMilliseconds
    {
        get => _rampMilliseconds;
        set => Set(ref _rampMilliseconds, Math.Clamp(value, ScreenGlowLimits.MinRampMilliseconds, ScreenGlowLimits.MaxRampMilliseconds));
    }

    public int BarPercent
    {
        get => _barPercent;
        set => Set(ref _barPercent, Math.Clamp(value, ScreenGlowLimits.MinBarPercent, ScreenGlowLimits.MaxBarPercent));
    }

    public bool Repeat
    {
        get => _repeat;
        set => Set(ref _repeat, value);
    }

    public int Corners
    {
        get => _corners;
        set => Set(ref _corners, ScreenGlowLimits.ValidCorners(value));
    }

    public int SizePercent
    {
        get => _sizePercent;
        set => Set(ref _sizePercent, Math.Clamp(value, ScreenGlowLimits.MinSizePercent, ScreenGlowLimits.MaxSizePercent));
    }

    public int Sides
    {
        get => _sides;
        set => Set(ref _sides, ScreenGlowLimits.ValidSides(value));
    }

    [JsonConverter(typeof(LenientEnumConverter<ScreenGlowArea>))]
    public ScreenGlowArea Area
    {
        get => _area;
        set => Set(ref _area, Enum.IsDefined(value) ? value : ScreenGlowArea.Own);
    }

    public bool Choppy
    {
        get => _choppy;
        set => Set(ref _choppy, value);
    }

    /// <summary>As a second layer: whether there is one.</summary>
    public bool Enabled
    {
        get => _enabled;
        set => Set(ref _enabled, value);
    }

    private ScreenGlowOptions? _third;

    /// <summary>On a second layer: the third one, kept with it so that everything that saves and copies the second takes it along.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ScreenGlowOptions? Third
    {
        get => _third;
        set
        {
            _third = value;
            if (value is not null)
            {
                value.PropertyChanged += (_, _) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Third)));
            }
        }
    }

    /// <summary><see cref="Third"/>, made switched off if there is none yet.</summary>
    public ScreenGlowOptions EnsureThird()
    {
        if (_third is null)
        {
            Third = new ScreenGlowOptions();
        }
        return _third!;
    }

    public ScreenGlowOptions Clone()
    {
        var copy = new ScreenGlowOptions();
        copy.CopyFrom(this);
        return copy;
    }

    /// <summary>Every value as one text, to compare two looks.</summary>
    public string Signature() => string.Join(
        ",", Enabled, PatternSpeed, LeadSeconds, FadeInMilliseconds, GlowColor, Pattern, Motion, Intensity, Milliseconds, FadeMilliseconds, MotionSpeed, Cycles, After, RampMilliseconds, BarPercent, Repeat, Corners, SizePercent, Sides, Area, Choppy, _third is { Enabled: true } ? _third.Signature() : "");

    public void CopyFrom(IScreenGlowChoice other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (other is ScreenGlowOptions options)
        {
            Enabled = options.Enabled;
            LeadSeconds = options.LeadSeconds;
            if (options.Third is { } third)
            {
                EnsureThird().CopyFrom(third);
            }
            else if (_third is not null)
            {
                _third.Enabled = false;
            }
        }
        GlowColor = other.GlowColor;
        Pattern = other.Pattern;
        Motion = other.Motion;
        Intensity = other.Intensity;
        Milliseconds = other.Milliseconds;
        FadeMilliseconds = other.FadeMilliseconds;
        MotionSpeed = other.MotionSpeed;
        Cycles = other.Cycles;
        After = other.After;
        FadeInMilliseconds = other.FadeInMilliseconds;
        PatternSpeed = other.PatternSpeed;
        RampMilliseconds = other.RampMilliseconds;
        BarPercent = other.BarPercent;
        Repeat = other.Repeat;
        Corners = other.Corners;
        SizePercent = other.SizePercent;
        Sides = other.Sides;
        Area = other.Area;
        Choppy = other.Choppy;
    }

    public bool SameAs(IScreenGlowChoice other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return GlowColor == other.GlowColor && Pattern == other.Pattern && Motion == other.Motion && Intensity == other.Intensity
            && Milliseconds == other.Milliseconds && FadeMilliseconds == other.FadeMilliseconds && FadeInMilliseconds == other.FadeInMilliseconds && PatternSpeed == other.PatternSpeed
            && MotionSpeed == other.MotionSpeed && Cycles == other.Cycles && After == other.After && RampMilliseconds == other.RampMilliseconds && BarPercent == other.BarPercent && Repeat == other.Repeat && Corners == other.Corners && SizePercent == other.SizePercent && Sides == other.Sides && Area == other.Area && Choppy == other.Choppy;
    }

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}

/// <summary>The names the settings pages show for the screen glow's patterns and motions.</summary>
public static class ScreenGlowNames
{
    /// <summary>Every pattern in the order the lists show them: like ones side by side.</summary>
    public static IReadOnlyList<ScreenGlowPattern> Patterns { get; } =
    [
        ScreenGlowPattern.Edges, ScreenGlowPattern.Vignette, ScreenGlowPattern.WholeScreen, ScreenGlowPattern.SolidFrame, ScreenGlowPattern.NeonFrame, ScreenGlowPattern.CornerMarks, // plain borders and washes
        ScreenGlowPattern.CinemaBars, ScreenGlowPattern.Mist, ScreenGlowPattern.BlossomBranch, ScreenGlowPattern.Scanline, ScreenGlowPattern.SpeedLines, ScreenGlowPattern.CornerBlooms, ScreenGlowPattern.Bloom, ScreenGlowPattern.ThornBriar, ScreenGlowPattern.BambooGrove, ScreenGlowPattern.GildedDeco, ScreenGlowPattern.BladeCuts, ScreenGlowPattern.BladeFlurry, ScreenGlowPattern.Constellation, ScreenGlowPattern.ConstellationDrift, ScreenGlowPattern.ChaosClaws, // drawn borders
        ScreenGlowPattern.DiamondDust, ScreenGlowPattern.PetalFall, ScreenGlowPattern.PetalGust, ScreenGlowPattern.Rain, ScreenGlowPattern.RavenFlock, ScreenGlowPattern.Embers, ScreenGlowPattern.Sandstorm, ScreenGlowPattern.SparkleEdge, ScreenGlowPattern.Fireworks, ScreenGlowPattern.Fireflies, ScreenGlowPattern.Aurora, // particles
        ScreenGlowPattern.CollapsingStar, ScreenGlowPattern.SpellCircle, ScreenGlowPattern.LastSecond, ScreenGlowPattern.TalismanBurst, ScreenGlowPattern.TalismanBurn, ScreenGlowPattern.ChaosBurst, // build and burst
    ];

    /// <summary>The heading the lists show a pattern under.</summary>
    public static string Group(ScreenGlowPattern pattern) => pattern switch
    {
        ScreenGlowPattern.Edges or ScreenGlowPattern.Vignette or ScreenGlowPattern.WholeScreen or ScreenGlowPattern.SolidFrame
            or ScreenGlowPattern.NeonFrame or ScreenGlowPattern.CornerMarks => "Plain Borders and Washes",
        ScreenGlowPattern.CinemaBars or ScreenGlowPattern.Mist or ScreenGlowPattern.BlossomBranch or ScreenGlowPattern.Scanline
            or ScreenGlowPattern.SpeedLines or ScreenGlowPattern.CornerBlooms or ScreenGlowPattern.Bloom or ScreenGlowPattern.ThornBriar
            or ScreenGlowPattern.BambooGrove or ScreenGlowPattern.GildedDeco or ScreenGlowPattern.BladeCuts or ScreenGlowPattern.BladeFlurry
            or ScreenGlowPattern.Constellation or ScreenGlowPattern.ConstellationDrift or ScreenGlowPattern.ChaosClaws => "Drawn Borders",
        ScreenGlowPattern.DiamondDust or ScreenGlowPattern.PetalFall or ScreenGlowPattern.PetalGust or ScreenGlowPattern.Rain
            or ScreenGlowPattern.RavenFlock or ScreenGlowPattern.Embers or ScreenGlowPattern.Sandstorm or ScreenGlowPattern.SparkleEdge
            or ScreenGlowPattern.Fireworks or ScreenGlowPattern.Fireflies or ScreenGlowPattern.Aurora => "Particles",
        ScreenGlowPattern.CollapsingStar or ScreenGlowPattern.SpellCircle or ScreenGlowPattern.LastSecond or ScreenGlowPattern.TalismanBurst
            or ScreenGlowPattern.TalismanBurn or ScreenGlowPattern.ChaosBurst => "Build and Burst",
        _ => "Other",
    };

    public static string Pattern(ScreenGlowPattern pattern) => pattern switch
    {
        ScreenGlowPattern.Vignette => "Vignette",
        ScreenGlowPattern.SolidFrame => "Solid frame",
        ScreenGlowPattern.NeonFrame => "Neon frame",
        ScreenGlowPattern.CornerMarks => "Corner marks",
        ScreenGlowPattern.Rain => "Rain",
        ScreenGlowPattern.Embers => "Embers",
        ScreenGlowPattern.Aurora => "Aurora",
        ScreenGlowPattern.SparkleEdge => "Sparkle",
        ScreenGlowPattern.Scanline => "Scanline",
        ScreenGlowPattern.PetalFall => "Petal drift",
        ScreenGlowPattern.Fireflies => "Fireflies",
        ScreenGlowPattern.Fireworks => "Fireworks",
        ScreenGlowPattern.CinemaBars => "Cinema bars",
        ScreenGlowPattern.CornerBlooms => "Corner blooms",
        ScreenGlowPattern.BladeCuts => "Blade cuts",
        ScreenGlowPattern.Constellation => "Constellation",
        ScreenGlowPattern.ConstellationDrift => "Constellation drift",
        ScreenGlowPattern.Bloom => "Bloom",
        ScreenGlowPattern.Sandstorm => "Sandstorm",
        ScreenGlowPattern.PetalGust => "Petal gust",
        ScreenGlowPattern.Mist => "Drifting mist",
        ScreenGlowPattern.BladeFlurry => "Blade flurry",
        ScreenGlowPattern.SpeedLines => "Speed lines",
        ScreenGlowPattern.WholeScreen => "Whole screen",
        ScreenGlowPattern.BlossomBranch => "Blossom branch",
        ScreenGlowPattern.ThornBriar => "Thorn briar",
        ScreenGlowPattern.BambooGrove => "Bamboo grove",
        ScreenGlowPattern.GildedDeco => "Gilded deco",
        ScreenGlowPattern.ChaosClaws => "Chaos claws",
        ScreenGlowPattern.ChaosBurst => "Chaos burst",
        ScreenGlowPattern.DiamondDust => "Diamond dust",
        ScreenGlowPattern.RavenFlock => "Raven flock",
        ScreenGlowPattern.TalismanBurst => "Talisman burst",
        ScreenGlowPattern.TalismanBurn => "Talisman burn",
        ScreenGlowPattern.CollapsingStar => "Collapsing star",
        ScreenGlowPattern.SpellCircle => "Spell circle",
        ScreenGlowPattern.LastSecond => "Last second",
        _ => "Edges",
    };

    public static string Motion(ScreenGlowMotion motion) => motion switch
    {
        ScreenGlowMotion.Pulse => "Pulse",
        ScreenGlowMotion.Heartbeat => "Heartbeat",
        ScreenGlowMotion.Ramp => "Ramp up",
        ScreenGlowMotion.RampDown => "Ramp down",
        ScreenGlowMotion.Swell => "Swell and snap",
        ScreenGlowMotion.Wander => "Wander",
        _ => "Steady",
    };

    public static string After(ScreenGlowAfter after) => after switch
    {
        ScreenGlowAfter.RampDown => "Ramp down",
        _ => "Steady",
    };

    /// <summary>The motions the pages offer, in order (the removed numbers are left out).</summary>
    public static IReadOnlyList<ScreenGlowMotion> Motions { get; } =
        [ScreenGlowMotion.Steady, ScreenGlowMotion.Pulse, ScreenGlowMotion.Heartbeat, ScreenGlowMotion.Ramp, ScreenGlowMotion.RampDown, ScreenGlowMotion.Swell, ScreenGlowMotion.Wander];
}
