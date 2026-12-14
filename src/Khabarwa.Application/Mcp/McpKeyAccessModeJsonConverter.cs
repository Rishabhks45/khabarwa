using System.Text.Json;
using System.Text.Json.Serialization;
using Khabarwa.Domain.Enums;

namespace Khabarwa.Application.Mcp;

public sealed class McpKeyAccessModeJsonConverter : JsonConverter<McpKeyAccessMode>
{
    public override McpKeyAccessMode Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException($"Expected string value for {nameof(McpKeyAccessMode)}.");

        var raw = reader.GetString();
        if (!string.IsNullOrWhiteSpace(raw) &&
            Enum.TryParse<McpKeyAccessMode>(raw.Trim(), ignoreCase: true, out var parsed) &&
            Enum.IsDefined(parsed))
        {
            return parsed;
        }

        throw new JsonException($"Invalid {nameof(McpKeyAccessMode)} value '{raw}'. Expected 'draft' or 'publish'.");
    }

    public override void Write(Utf8JsonWriter writer, McpKeyAccessMode value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value.ToString().ToLowerInvariant());
    }
}
