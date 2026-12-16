using System.ComponentModel.DataAnnotations;

namespace Khabarwa.Application.Contracts.News;

public sealed record ArticleSourceInput(
    [Required, StringLength(200)] string Name,
    [Required, StringLength(2048)] string Url);
public sealed record FacebookPostDraftInput(
    [StringLength(1800)] string? Caption = null,
    bool LinkInComment = true,
    Guid? AccountId = null);
public sealed record SaveArticleRequest(
    [Required, StringLength(300)] string Title,
    [Required, StringLength(200), RegularExpression("^[a-z0-9]+(-[a-z0-9]+)*$")] string Slug,
    [Required, StringLength(1200)] string Summary,
    [Required, StringLength(100000)] string Content,
    Guid CategoryId, Guid? DistrictId,
    [StringLength(160)] string SeoTitle,
    [StringLength(320)] string SeoDescription,
    [StringLength(2200)] string SocialCaption,
    bool IsBreakingNews, bool IsFeatured, DateTimeOffset? EventAt,
    [Required, MaxLength(20)] List<ArticleSourceInput> Sources,
    [Range(0, int.MaxValue)] int Version = 0,
    [MaxLength(20)] List<string>? Tags = null,
    [MaxLength(20)] List<Guid>? AdditionalDistrictIds = null,
    Guid? FeaturedMediaId = null,
    Guid? SubdivisionId = null,
    Guid? BlockId = null,
    ArticleTranslation? English = null,
    FacebookPostDraftInput? FacebookPost = null);
public sealed record ArticleListItem(Guid Id, string Title, string Slug, string Status, string Origin,
    Guid CategoryId, Guid? DistrictId, bool IsBreakingNews, bool IsFeatured, DateTimeOffset UpdatedAt, int Version);
public sealed record ArticlePage(IReadOnlyList<ArticleListItem> Items, int Total, int Page, int PageSize);
public sealed record ArticleDetail(Guid Id, Guid AuthorId, string Status, string Origin, SaveArticleRequest Article,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, DateTimeOffset? PublishedAt);
public sealed record RevisionItem(int Version, Guid EditorId, DateTimeOffset CreatedAt, string SnapshotJson);
public enum ArticleResult { Success, NotFound, Conflict, Invalid, InvalidState }
