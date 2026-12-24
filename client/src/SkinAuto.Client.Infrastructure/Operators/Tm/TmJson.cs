using System.Text.Json;
using System.Text.Json.Serialization;

namespace SkinAuto.Client.Infrastructure.Operators.Tm;

// market.csgo.com flips a field between string and number without notice (the buy id and the buy-info stage did in
// December 2026, each silently breaking a purchase). Web defaults already read numbers from strings; this converter
// reads strings from numbers, for every string property at once.
internal static class TmJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { Converters = { new StringOrNumber() } };

    private sealed class StringOrNumber : JsonConverter<string>
    {
        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.TokenType switch
            {
                JsonTokenType.String => reader.GetString(),
                JsonTokenType.Number => System.Text.Encoding.UTF8.GetString(reader.ValueSpan),
                JsonTokenType.True => "true",
                JsonTokenType.False => "false",
                _ => throw new JsonException($"Expected a string or a number, got {reader.TokenType}."),
            };

        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer.WriteStringValue(value);
    }
}