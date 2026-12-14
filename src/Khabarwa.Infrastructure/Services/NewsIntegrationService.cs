using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Khabarwa.Application.Contracts.Integration;
using Khabarwa.Application.Contracts.News;
using Khabarwa.Application.Services;
using Khabarwa.Domain.Entities;
using Khabarwa.Domain.Enums;
using Khabarwa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Khabarwa.Infrastructure.Services;

public sealed class NewsIntegrationService(AppDbContext db, NewsArticleService articles, TimeProvider clock) : INewsIntegrationService
{
    private static IngestedNews ToResult(NewsArticle x) => new(x.Id, x.Status.ToString(), x.Slug, x.Version);
    private IQueryable<NewsArticle> Owned(IntegrationIdentity identity) =>
        from receipt in db.IngestionReceipts.AsNoTracking()
        join article in db.NewsArticles.AsNoTracking() on receipt.ArticleId equals article.Id
        where receipt.ApiKeyId == identity.KeyId
        select article;

    public async Task<(IngestionResult Result, IngestedNews? News)> IngestAsync(IntegrationIdentity identity, string idempotencyKey,
        IngestNewsRequest request, CancellationToken ct)
    {
        if (idempotencyKey.Length is < 1 or > 128 || !Regex.IsMatch(idempotencyKey, "^[a-zA-Z0-9._:-]+$") ||
            request.Article is null || request.Article.Version != 0 ||
            request.Article.Sources is not { Count: > 0 }) return (IngestionResult.Invalid, null);
        if (request.Article.FeaturedMediaId is Guid mediaId && !await db.MediaFiles.AnyAsync(x => x.Id == mediaId, ct))
            return (IngestionResult.Invalid, null);
        var now = clock.GetUtcNow();
        if (!await (from k in db.IntegrationApiKeys join u in db.Users on k.OwnerId equals u.Id
                    where k.Id == identity.KeyId && k.OwnerId == identity.OwnerId && k.RevokedAt == null && k.ExpiresAt > now
                        && u.IsActive && u.Role == UserRole.BackOfficeUser select k.Id).AnyAsync(ct))
            return (IngestionResult.Forbidden, null);

        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(request, new JsonSerializerOptions(JsonSerializerDefaults.Web)))));
        var existing = await ReplayAsync(identity, idempotencyKey, hash, ct);
        if (existing.HasValue) return existing.Value;
        var result = await articles.IngestAsync(identity.OwnerId, request.Article,
            new IngestionReceipt { ApiKeyId = identity.KeyId, IdempotencyKey = idempotencyKey, RequestHash = hash }, ct);
        if (result.Result == ArticleResult.Success)
        {
            var saved = result.Article!;
            return (IngestionResult.Created, new IngestedNews(saved.Id, saved.Status, saved.Article.Slug, saved.Article.Version));
        }
        if (result.Result == ArticleResult.Conflict)
            return await ReplayAsync(identity, idempotencyKey, hash, ct) ?? (IngestionResult.Conflict, null);
        return (IngestionResult.Invalid, null);
    }
    private async Task<(IngestionResult Result, IngestedNews? News)?> ReplayAsync(IntegrationIdentity identity, string key, string hash, CancellationToken ct)
    {
        var receipt = await db.IngestionReceipts.AsNoTracking().SingleOrDefaultAsync(x => x.ApiKeyId == identity.KeyId && x.IdempotencyKey == key, ct);
        if (receipt is null) return null;
        if (!string.Equals(receipt.RequestHash, hash, StringComparison.Ordinal)) return (IngestionResult.Conflict, null);
        return (IngestionResult.Replayed, await StatusAsync(identity, receipt.ArticleId, ct));
    }
    public async Task<IngestedNews?> StatusAsync(IntegrationIdentity identity, Guid id, CancellationToken ct)
    {
        var row = await Owned(identity).SingleOrDefaultAsync(x => x.Id == id, ct);
        return row is null ? null : ToResult(row);
    }
    public async Task<IReadOnlyList<IngestedNews>> RecentAsync(IntegrationIdentity identity, CancellationToken ct)
    {
        var rows = await Owned(identity).OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id).Take(50).ToListAsync(ct);
        return rows.Select(ToResult).ToList();
    }
    public async Task<DuplicateCheckResponse?> CheckDuplicatesAsync(DuplicateCheckRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Slug)
            || !NewsArticleService.TryNormalizeSources(request.Sources ?? [], out var sources)) return null;
        var fingerprint = NewsArticleService.Fingerprint(request.Title, request.CategoryId, request.DistrictId);
        var urls = sources.Select(x => x.Url).ToList();
        return new DuplicateCheckResponse(await db.NewsArticles.AnyAsync(x => x.Fingerprint == fingerprint, ct),
            await db.NewsArticles.AnyAsync(x => x.Slug == request.Slug, ct),
            await db.NewsArticleSources.AnyAsync(x => urls.Contains(x.Url), ct));
    }
}
