using System.ComponentModel.DataAnnotations;
using Khabarwa.Application.Contracts.News;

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
