using System.ComponentModel.DataAnnotations;
using Khabarwa.Application.Contracts.News;
using Khabarwa.Domain.Enums;

namespace Khabarwa.Application.Contracts.Integration;

public sealed record CreateIntegrationKeyRequest([Required, StringLength(120)] string Name, Guid OwnerId, [Range(1,365)] int ValidDays = 90);
public sealed record IntegrationKeyItem(Guid Id, Guid OwnerId, string Name, string Prefix, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt, DateTimeOffset? RevokedAt);
public sealed record CreatedIntegrationKey(IntegrationKeyItem Key, string Secret);
public sealed record IntegrationIdentity(Guid KeyId, Guid OwnerId);
public sealed record IngestNewsRequest([Required] SaveArticleRequest Article);
public sealed record IngestedNews(Guid NewsId, string Status, string Slug, int Version, string? PublicUrl = null);
public sealed record DuplicateCheckRequest([Required, StringLength(300)] string Title, Guid CategoryId, Guid? DistrictId,
    [Required, StringLength(200)] string Slug, [MaxLength(20)] List<ArticleSourceInput>? Sources = null);
public sealed record DuplicateCheckResponse(bool ExactHeadline, bool ExistingSlug, bool SharedSource);
public enum IngestionResult { Created, Replayed, Conflict, Invalid, Forbidden }

public sealed record CreateMcpKeyRequest([Required, StringLength(120)] string Name, [Range(1, 365)] int ValidDays = 90, bool IsEnabled = true, McpKeyAccessMode? AccessMode = null, McpKeyPermissions? Permissions = null);
public sealed record UpdateMcpKeyAccessRequest(bool IsEnabled, McpKeyAccessMode AccessMode, McpKeyPermissions? Permissions = null);
public sealed record McpAccessKeyItem(Guid Id, string Name, string Prefix, bool IsEnabled, McpKeyAccessMode AccessMode, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt, DateTimeOffset? RevokedAt, McpKeyPermissions Permissions = McpKeyPermissions.None);
public sealed record CreatedMcpKey(McpAccessKeyItem Key, string Secret);
public sealed record VerifyMcpCallerRequest([Required, StringLength(256)] string CallerSecret);
public sealed record VerifyMcpCallerResponse(bool IsAuthorized, int StatusCode, string? ErrorMessage, Guid? KeyId = null, string? KeyName = null, McpKeyAccessMode? AccessMode = null, McpKeyPermissions? Permissions = null);
