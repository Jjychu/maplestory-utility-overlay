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

    /// <summary>
    /// Like <see cref="Radiate"/> without the steady border: every pulse starts small and bright at the centre of the
    /// cell and radiates outward to the same tight margin, fading as it reaches the margin's edge, pulse after pulse.
    /// Added last so saved numbers keep their meaning.
    /// </summary>
    RadiatePulse,

    /// <summary>
    /// Like <see cref="RadiatePulse"/> with square pulses that follow the cell's box (corners barely rounded, like the
    /// game's icon), so they cover the whole icon, corners included. Added last so saved numbers keep their meaning.
    /// </summary>
    RadiateSquarePulse,
}

/// <summary>Display names and lenient parsing for <see cref="GlowStyle"/>.</summary>
public static class GlowStyles
{
    /// <summary>The styles with the names the settings pages show.</summary>
    public static IReadOnlyList<(GlowStyle Style, string Label)> All { get; } =
    [
        (GlowStyle.SoftGlow, "Soft glow"),
        (GlowStyle.Radiate, "Radiate (steady border + pulses)"),
        (GlowStyle.RadiatePulse, "Radiate (pulses only, from the centre)"),
        (GlowStyle.RadiateSquarePulse, "Radiate (square pulses, from the centre)"),
        (GlowStyle.Orbit, "Orbit (one spot)"),
        (GlowStyle.OrbitTwin, "Orbit (two spots)"),
    ];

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
