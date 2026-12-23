using System.Text.Json;
using System.Text.Json.Serialization;

namespace MapleOverlay.Core.Alerts;

/// <summary>
/// Reads an enum saved by name, and anything this version doesn't know (a choice since removed or renamed, a number
/// out of range, another kind of value) as a fallback instead of failing: one unknown value must never throw away the
/// whole section it is saved in. The fallback is the enum's first value; a property whose default is another one derives
/// its own converter and passes it.
/// </summary>
public class LenientEnumConverter<T> : JsonConverter<T> where T : struct, Enum
{
    private readonly T _fallback;

    public LenientEnumConverter()
    {
    }

    protected LenientEnumConverter(T fallback) => _fallback = fallback;

    public override bool HandleNull => true;

    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.String when Enum.TryParse<T>(reader.GetString(), ignoreCase: true, out var named) && Enum.IsDefined(named):
                return named;
            case JsonTokenType.Number when reader.TryGetInt32(out var number):
                var numbered = (T)Enum.ToObject(typeof(T), number);
                return Enum.IsDefined(numbered) ? numbered : _fallback;
            case JsonTokenType.StartObject or JsonTokenType.StartArray:
                reader.Skip();
                return _fallback;
            default:
                return _fallback;
        }
    }

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
        writer.WriteStringValue(JsonNamingPolicy.CamelCase.ConvertName(value.ToString()));
}
