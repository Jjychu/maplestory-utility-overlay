using System.Text.Json;
using System.Text.Json.Serialization;

namespace MapleOverlay.Features.SkillNotifier;

/// <summary>
/// Reads an enum saved by name, and a name this version doesn't know (a choice since removed or renamed) as the
/// enum's first value instead of failing: one unknown name must never throw away the whole section it is saved in.
/// </summary>
internal sealed class LenientEnumConverter<T> : JsonConverter<T> where T : struct, Enum
{
    private static readonly JsonStringEnumConverter Inner = new();
    private readonly JsonConverter<T> _inner = (JsonConverter<T>)Inner.CreateConverter(typeof(T), new JsonSerializerOptions());

    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String && !Enum.TryParse<T>(reader.GetString(), ignoreCase: true, out _))
        {
            return default;
        }
        try
        {
            return _inner.Read(ref reader, typeToConvert, options);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
        _inner.Write(writer, value, options);
}
