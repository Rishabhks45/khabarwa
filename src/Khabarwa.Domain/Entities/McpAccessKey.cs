using Khabarwa.Domain.Enums;

namespace Khabarwa.Domain.Entities;

public sealed class McpAccessKey
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string KeyHash { get; set; } = "";
    public string Prefix { get; set; } = "";
    public bool IsEnabled { get; set; } = true;
    public McpKeyAccessMode AccessMode { get; set; } = McpKeyAccessMode.Draft;
    public int? Permissions { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}
