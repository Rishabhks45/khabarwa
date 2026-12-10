using Khabarwa.Application.Contracts.News;

namespace Khabarwa.Application.Services;

public interface INewsArticleService
{
    Task<ArticlePage> ListAsync(Guid actorId, bool isAdmin, string? search, string? status, int page, int pageSize, CancellationToken ct);
    Task<ArticleDetail?> GetAsync(Guid id, Guid actorId, bool isAdmin, CancellationToken ct);
    Task<(ArticleResult Result, ArticleDetail? Article)> SaveAsync(Guid? id, Guid actorId, bool isAdmin, SaveArticleRequest request, CancellationToken ct);
    Task<IReadOnlyList<RevisionItem>?> RevisionsAsync(Guid id, Guid actorId, bool isAdmin, CancellationToken ct);
}
