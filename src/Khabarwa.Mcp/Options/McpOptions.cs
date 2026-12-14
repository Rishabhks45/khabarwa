using Khabarwa.Domain.Enums;

namespace Khabarwa.Mcp.Options;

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
