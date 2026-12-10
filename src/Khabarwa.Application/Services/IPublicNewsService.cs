using Khabarwa.Application.Contracts.News;
using Khabarwa.Application.Contracts.Media;

namespace Khabarwa.Application.Services;
public interface IPublicNewsService
{
    Task<IReadOnlyList<SitemapArticle>> SitemapAsync(bool newsOnly,int offset,int limit,CancellationToken ct);
    Task<int> SitemapCountAsync(CancellationToken ct);
    Task<PublicHome> HomeAsync(CancellationToken ct);
    Task<PublicNewsPage> ListAsync(string? categorySlug, string? districtSlug, string? search, bool breaking, int page, int pageSize, CancellationToken ct);
    Task<PublicNewsPage> LocalAsync(Guid id,bool block,int page,int pageSize,CancellationToken ct);
    Task<PublicNewsPage> StateAsync(string slug,int page,int pageSize,CancellationToken ct);
    Task<PublicNewsPage> TrendingAsync(int page,int pageSize,CancellationToken ct);
    Task<bool> RecordViewAsync(string slug,CancellationToken ct);
    Task<PublicArticle?> ArticleAsync(string slug, CancellationToken ct);
    Task<MediaContent?> SocialImageAsync(Guid id,CancellationToken ct);
    Task<MediaContent?> ThumbnailAsync(Guid id,CancellationToken ct);
    Task<MediaContent?> MediaAsync(Guid id, CancellationToken ct);
}
