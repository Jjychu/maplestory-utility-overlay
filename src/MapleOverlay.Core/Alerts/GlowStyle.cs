using System.Text.Json;
using System.Text.Json.Serialization;

namespace MapleOverlay.Core.Alerts;

/// <summary>How the glow around a quickslot cell looks (<see cref="IFlashService"/>).</summary>
public enum GlowStyle
{
    /// <summary>A steady coloured ring with a soft halo. The default.</summary>
    SoftGlow,

    /// <summary>
    /// Like the game's own skill-ready effect (top row): the cell flashes white and tints with the colour, the tint
    /// clears from the middle, a crisp bright border appears and a soft halo pulses outward past the cell edge.
    /// </summary>
    Radiate,

    /// <summary>
    /// Like the game's own skill-ready effect (bottom row): a bright comet-like spot travels round the cell's border
    /// (about one lap a second) over a faint ring.
    /// </summary>
    Orbit,

    /// <summary>Like <see cref="Orbit"/> with two spots on opposite sides of the border (half a lap apart), going round together.</summary>
    OrbitTwin,

    // Number 4 was "Radiate (pulses only, from the centre)", since removed; it stays unused so saved numbers keep their meaning
    // (a saved 4 loads as the soft glow). Number 8 was the Embers icon style, removed again; same for 15 (Glitch split).

    /// <summary>
    /// Radiate with square pulses starting at the centre of the cell, which follow the cell's box (corners barely rounded, like the
    /// game's icon), so they cover the whole icon, corners included. Added last so saved numbers keep their meaning.
    /// </summary>
    RadiateSquarePulse = 5,

    /// <summary>Four corner brackets snap in onto the cell with a flash, again and again. Added last so saved numbers keep their meaning.</summary>
    LockOn = 6,

    /// <summary>A diagonal highlight slides across the icon over a bright ring. Added last so saved numbers keep their meaning.</summary>
    ShineSweep = 7,

    /// <summary>Crisp thin rings expand outward from the cell's edge. Added last so saved numbers keep their meaning.</summary>
    ThinRipples = 9,

    /// <summary>Stars twinkle round the cell's edge over a ring. Added last so saved numbers keep their meaning.</summary>
    Sparkle = 10,


    /// <summary>A wedge of light turns clockwise round the cell, clipped to it, over a faint ring. Added last so saved numbers keep their meaning.</summary>
    RadarSweep = 11,

    /// <summary>A bright line with a fading trail scans down the icon, clipped to it, over a faint ring. Added last so saved numbers keep their meaning.</summary>
    ScanLine = 12,

    /// <summary>A bright ring with a strong halo that drops out now and then like a faulty neon sign. Added last so saved numbers keep their meaning.</summary>
    NeonFlicker = 13,

    /// <summary>A ring that eases down while small squares burst outward from the cell, burst after burst. Added last so saved numbers keep their meaning.</summary>
    ConfettiBurst = 14,

    // 15 was Glitch split (see above).

    /// <summary>Petals tumble down the sides of the cell and over its top, above a ring. Added last so saved numbers keep their meaning.</summary>
    FallingPetals = 16,

    /// <summary>A butterfly with flapping wings circles the cell, above a ring. Added last so saved numbers keep their meaning.</summary>
    Butterfly = 17,

    /// <summary>Four quick sword cuts cross to frame the cell, then stay.</summary>
    BladeCuts = 18,

    /// <summary>Nine linked stars light up round the cell, then stay.</summary>
    Constellation = 19,

    /// <summary>Constellation that keeps moving: the stars circle the cell and twinkle.</summary>
    ConstellationDrift = 20,

    /// <summary>Quick cuts flash round the cell again and again.</summary>
    BladeFlurry = 21,

    /// <summary>Little action spikes burst round the cell.</summary>
    SpeedLines = 22,

    /// <summary>The icon ices over, then the ice shatters.</summary>
    FrozenOver = 23,

    /// <summary>Unseen blades strike the frame and throw sparks.</summary>
    ClashingSteel = 24,

    /// <summary>Streaks spiral in and the icon lights up.</summary>
    Vortex = 25,

    /// <summary>Six slashes tear across the icon, then clear.</summary>
    ChaosBurst = 26,

    // Number 27 was Chaos rend, removed before release; it stays unused.

    /// <summary>A brush paints a Zen circle round the cell, again and again.</summary>
    InkCircle = 28,

    /// <summary>Specks of light are pulled into the icon, then it flares.</summary>
    CollapsingStar = 29,

    /// <summary>Runes are written round the icon, spin up and scatter.</summary>
    SpellCircle = 30,
}

/// <summary>Display names and lenient parsing for <see cref="GlowStyle"/>.</summary>
public static class GlowStyles
{
    /// <summary>The styles with the names the settings pages show.</summary>
    public static IReadOnlyList<(GlowStyle Style, string Label)> All { get; } =
    [
        (GlowStyle.SoftGlow, "Soft glow"),
        (GlowStyle.Radiate, "Radiate (steady border + pulses)"),
        (GlowStyle.RadiateSquarePulse, "Radiate (square pulses, from the centre)"),
        (GlowStyle.ThinRipples, "Thin ripples"),
        (GlowStyle.LockOn, "Lock-on brackets"),
        (GlowStyle.Orbit, "Orbit (one spot)"),
        (GlowStyle.OrbitTwin, "Orbit (two spots)"),
        (GlowStyle.NeonFlicker, "Neon flicker"),
        (GlowStyle.Sparkle, "Sparkle"),
        (GlowStyle.ClashingSteel, "Clashing steel"),
        (GlowStyle.ConfettiBurst, "Confetti burst"),
        (GlowStyle.ShineSweep, "Shine sweep"),
        (GlowStyle.FallingPetals, "Falling petals"),
        (GlowStyle.Butterfly, "Butterfly"),
        (GlowStyle.ScanLine, "Scan line"),
        (GlowStyle.RadarSweep, "Radar sweep"),
        (GlowStyle.InkCircle, "Ink circle"),
        (GlowStyle.Constellation, "Constellation"),
        (GlowStyle.ConstellationDrift, "Constellation drift"),
        (GlowStyle.ChaosBurst, "Chaos burst"),
        (GlowStyle.BladeCuts, "Blade cuts"),
        (GlowStyle.BladeFlurry, "Blade flurry"),
        (GlowStyle.SpeedLines, "Speed lines"),
        (GlowStyle.Vortex, "Vortex"),
        (GlowStyle.CollapsingStar, "Collapsing star"),
        (GlowStyle.SpellCircle, "Spell circle"),
        (GlowStyle.FrozenOver, "Frozen over"),
    ];

    /// <summary>Whether <paramref name="style"/> has an end: it can play once and then hold what it ends on, mostly the glow round the edge, instead of starting over.</summary>
    public static bool CanPlayOnce(GlowStyle? style) =>
        style is GlowStyle.SpellCircle or GlowStyle.CollapsingStar or GlowStyle.FrozenOver or GlowStyle.ChaosBurst or GlowStyle.Vortex or GlowStyle.InkCircle
            or GlowStyle.ConfettiBurst or GlowStyle.ShineSweep or GlowStyle.LockOn or GlowStyle.Radiate or GlowStyle.ThinRipples;

    /// <summary>The heading the lists show a style under.</summary>
    public static string Group(GlowStyle style) => style switch
    {
        GlowStyle.SoftGlow or GlowStyle.Radiate or GlowStyle.RadiateSquarePulse or GlowStyle.ThinRipples
            or GlowStyle.LockOn or GlowStyle.Orbit or GlowStyle.OrbitTwin or GlowStyle.NeonFlicker => "Basic Borders and Pulses",
        GlowStyle.Sparkle or GlowStyle.ClashingSteel or GlowStyle.ConfettiBurst or GlowStyle.ShineSweep
            or GlowStyle.FallingPetals or GlowStyle.Butterfly or GlowStyle.ScanLine or GlowStyle.RadarSweep
            or GlowStyle.InkCircle or GlowStyle.Constellation or GlowStyle.ConstellationDrift or GlowStyle.ChaosBurst
            or GlowStyle.BladeCuts or GlowStyle.BladeFlurry or GlowStyle.SpeedLines or GlowStyle.Vortex => "Scenes and Particles",
        GlowStyle.CollapsingStar or GlowStyle.SpellCircle or GlowStyle.FrozenOver => "Build and Burst",
        _ => "Other",
    };

    /// <summary>The label for <paramref name="style"/>.</summary>
    public static string Label(GlowStyle style) => All.FirstOrDefault(s => s.Style == style).Label ?? style.ToString();

    /// <summary>Reads a style name (any case) or number; null when it isn't a known style.</summary>
    public static GlowStyle? TryParse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }
        return Enum.TryParse<GlowStyle>(text.Trim(), ignoreCase: true, out var style) && Enum.IsDefined(style) ? style : null;
    }

    internal static GlowStyle? Read(ref Utf8JsonReader reader)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.String:
                return TryParse(reader.GetString());
            case JsonTokenType.Number:
                return reader.TryGetInt32(out var n) && Enum.IsDefined((GlowStyle)n) ? (GlowStyle)n : null;
            default:
                reader.Skip();
                return null;
        }
    }

    internal static string Name(GlowStyle style) => JsonNamingPolicy.CamelCase.ConvertName(style.ToString());
}

/// <summary>Reads a <see cref="GlowStyle"/> leniently: unknown or bad values load as <see cref="GlowStyle.SoftGlow"/> instead of failing the whole settings section.</summary>
public sealed class LenientGlowStyleConverter : JsonConverter<GlowStyle>
{
    public override GlowStyle Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        GlowStyles.Read(ref reader) ?? GlowStyle.SoftGlow;

    public override void Write(Utf8JsonWriter writer, GlowStyle value, JsonSerializerOptions options) =>
        writer.WriteStringValue(GlowStyles.Name(value));
}

/// <summary>Reads an optional <see cref="GlowStyle"/> leniently: null, unknown or bad values load as null ("use the default").</summary>
public sealed class LenientOptionalGlowStyleConverter : JsonConverter<GlowStyle?>
{
    public override bool HandleNull => true;

    public override GlowStyle? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.Null ? null : GlowStyles.Read(ref reader);

    public override void Write(Utf8JsonWriter writer, GlowStyle? value, JsonSerializerOptions options)
    {
        if (value is { } style)
        {
            writer.WriteStringValue(GlowStyles.Name(style));
        }
        else
        {
            writer.WriteNullValue();
        }
    }
}
