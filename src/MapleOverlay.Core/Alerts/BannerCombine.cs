using System.Text.Json;
using System.Text.Json.Serialization;

namespace MapleOverlay.Core.Alerts;

/// <summary>How banners for different skills share the banner's spot when more than one is showing.</summary>
public enum BannerCombine
{
    /// <summary>One under the other (above the spot for bottom placements), a small gap apart. The default.</summary>
    Stacked,

    /// <summary>Each newer banner sits over the one before, offset a little so the earlier one still shows.</summary>
    Overlap,

    /// <summary>Each new banner takes the spot and the one before fades away.</summary>
    OnTop,
}

/// <summary>Reads <see cref="BannerCombine"/> leniently: unknown names, numbers out of range or other tokens load as <see cref="BannerCombine.Stacked"/>.</summary>
public sealed class LenientBannerCombineConverter : JsonConverter<BannerCombine>
{
    public override BannerCombine Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.String when Enum.TryParse<BannerCombine>(reader.GetString(), ignoreCase: true, out var named)
                                           && Enum.IsDefined(named) && !int.TryParse(reader.GetString(), out _):
                return named;
            case JsonTokenType.Number when reader.TryGetInt32(out var number) && Enum.IsDefined((BannerCombine)number):
                return (BannerCombine)number;
            case JsonTokenType.StartObject or JsonTokenType.StartArray:
                reader.Skip();
                return BannerCombine.Stacked;
            default:
                return BannerCombine.Stacked;
        }
    }

    public override void Write(Utf8JsonWriter writer, BannerCombine value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}

/// <summary>What a banner does when the same skill (the same key) is ready again while its banner is still showing.</summary>
public enum BannerRepeat
{
    /// <summary>A new copy drawn over the earlier one, offset a little sideways so a strip of it still shows. The default.</summary>
    SidewaysOverlap,

    /// <summary>One banner with a "2x", "3x", ... count beside it; the count starts over once the banner has gone.</summary>
    Counter,

    /// <summary>The new banner replaces the earlier one in place (the behaviour before this setting).</summary>
    Replace,
}

/// <summary>Reads <see cref="BannerRepeat"/> leniently: unknown names, numbers out of range or other tokens load as <see cref="BannerRepeat.SidewaysOverlap"/>.</summary>
public sealed class LenientBannerRepeatConverter : JsonConverter<BannerRepeat>
{
    public override BannerRepeat Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.String when Enum.TryParse<BannerRepeat>(reader.GetString(), ignoreCase: true, out var named)
                                           && Enum.IsDefined(named) && !int.TryParse(reader.GetString(), out _):
                return named;
            case JsonTokenType.Number when reader.TryGetInt32(out var number) && Enum.IsDefined((BannerRepeat)number):
                return (BannerRepeat)number;
            case JsonTokenType.StartObject or JsonTokenType.StartArray:
                reader.Skip();
                return BannerRepeat.SidewaysOverlap;
            default:
                return BannerRepeat.SidewaysOverlap;
        }
    }

    public override void Write(Utf8JsonWriter writer, BannerRepeat value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}
