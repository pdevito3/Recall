namespace Recall.Server.Resources;

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Domain;

/// <summary>
/// A value that a <c>uint</c> refuses throws a <see cref="JsonException"/> with no message, so the serializer names the
/// path, and <c>BindingProblem</c> names the field.
/// </summary>
public sealed class SeenVersionConverter : JsonConverter<SeenVersion>
{
    public override SeenVersion Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => reader.TokenType switch
        {
            JsonTokenType.Number when reader.TryGetUInt32(out var number) => number,
            JsonTokenType.String when options.NumberHandling.HasFlag(JsonNumberHandling.AllowReadingFromString)
                && uint.TryParse(reader.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out var number) => number,
            _ => throw new JsonException(),
        };

    public override void Write(Utf8JsonWriter writer, SeenVersion value, JsonSerializerOptions options) => writer.WriteNumberValue(value.Value);
}
