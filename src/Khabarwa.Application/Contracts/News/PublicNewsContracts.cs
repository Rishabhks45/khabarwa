namespace Khabarwa.Application.Contracts.News;

public sealed record PublicNewsItem(string Slug, string Title, string Summary, string Category, string CategorySlug,
    string? District, string? DistrictSlug, Guid? FeaturedMediaId, string? ImageAlt, DateTimeOffset PublishedAt,
    bool IsBreakingNews, bool IsFeatured);
public sealed record PublicNewsPage(IReadOnlyList<PublicNewsItem> Items, int Total, int Page, int PageSize);
public sealed record PublicHome(IReadOnlyList<PublicNewsItem> Featured, IReadOnlyList<PublicNewsItem> Breaking, IReadOnlyList<PublicNewsItem> Latest, IReadOnlyList<PublicNewsItem>? Trending = null);
public sealed record PublicArticle(PublicNewsItem News, string Content, string SeoTitle, string SeoDescription,
    DateTimeOffset? EventAt, DateTimeOffset UpdatedAt, string? ImageCredit, IReadOnlyList<string> Tags,
    IReadOnlyList<ArticleSourceInput> Sources, IReadOnlyList<PublicNewsItem> Related, IReadOnlyList<PublicCorrection>? Corrections = null, ArticleTranslation? English = null);
public sealed record PublicCorrection(string Notice,DateTimeOffset CreatedAt);

public sealed record SitemapArticle(string Slug,string Title,DateTimeOffset PublishedAt,DateTimeOffset UpdatedAt);
