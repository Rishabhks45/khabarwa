using System.Text.Json;
using System.Text.Json.Serialization;

namespace Khabarwa.Mcp.Options;

[JsonConverter(typeof(McpKeyAccessModeJsonConverter))]
public enum McpKeyAccessMode
{
    Draft,
    Publish
}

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

public sealed class McpOptions
{
    public const string SectionName = "KhabarwaMcp";

    public string ApiBaseUrl { get; set; } = string.Empty;
    public string IntegrationApiKey { get; set; } = string.Empty;
    public string? KeysFilePath { get; set; }
    public int HttpTimeoutSeconds { get; set; } = 30;
    public List<McpCallerKey> CallerKeys { get; set; } = [];
}

public sealed class McpCallerKey
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string KeyHash { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public McpKeyAccessMode AccessMode { get; set; } = McpKeyAccessMode.Draft;
}
