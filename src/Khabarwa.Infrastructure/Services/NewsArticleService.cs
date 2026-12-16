using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Khabarwa.Application.Contracts.News;
using Khabarwa.Application.Services;
using Khabarwa.Domain.Entities;
using Khabarwa.Domain.Enums;
using Khabarwa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Khabarwa.Infrastructure.Services;

public sealed class NewsArticleService(AppDbContext db, TimeProvider clock) : INewsArticleService
{
    private IQueryable<NewsArticle> Visible(Guid actorId, bool isAdmin) =>
        db.NewsArticles.Where(x => isAdmin || x.AuthorId == actorId);

    public async Task<ArticlePage> ListAsync(Guid actorId, bool isAdmin, string? search, string? status,
        int page, int pageSize, CancellationToken ct)
    {
        page = Math.Clamp(page, 1, 100000);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var query = Visible(actorId, isAdmin).AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(x => x.Title.Contains(term) || x.Slug.Contains(term) || x.Summary.Contains(term));
        }
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<NewsStatus>(status, true, out var parsed) || !Enum.IsDefined(parsed))
                return new ArticlePage([], 0, page, pageSize);
            query = query.Where(x => x.Status == parsed);
        }
        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(x => x.UpdatedAt).ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new ArticleListItem(x.Id, x.Title, x.Slug, x.Status.ToString(), x.Origin.ToString(),
                x.CategoryId, x.DistrictId, x.IsBreakingNews, x.IsFeatured, x.UpdatedAt, x.Version)).ToListAsync(ct);
        return new ArticlePage(rows, total, page, pageSize);
    }

    public async Task<ArticleDetail?> GetAsync(Guid id, Guid actorId, bool isAdmin, CancellationToken ct)
    {
        var entity = await Visible(actorId, isAdmin).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (entity is null) return null;
        var sources = await db.NewsArticleSources.AsNoTracking().Where(x => x.ArticleId == id).OrderBy(x => x.Url)
            .Select(x => new ArticleSourceInput(x.Name, x.Url)).ToListAsync(ct);
        var additional = await db.NewsArticleDistricts.AsNoTracking().Where(x => x.ArticleId == id).OrderBy(x => x.DistrictId).Select(x => x.DistrictId).ToListAsync(ct);
        return Detail(entity, sources, additional);
    }

    public Task<(ArticleResult Result, ArticleDetail? Article)> SaveAsync(Guid? id, Guid actorId, bool isAdmin,
        SaveArticleRequest request, CancellationToken ct) => SaveCoreAsync(id, actorId, isAdmin, request, null, ct);

    internal Task<(ArticleResult Result, ArticleDetail? Article)> IngestAsync(Guid actorId, SaveArticleRequest request,
        IngestionReceipt receipt, CancellationToken ct) => SaveCoreAsync(null, actorId, false, request, receipt, ct);

    private async Task<(ArticleResult Result, ArticleDetail? Article)> SaveCoreAsync(Guid? id, Guid actorId, bool isAdmin,
        SaveArticleRequest request, IngestionReceipt? receipt, CancellationToken ct)
    {
        if (!TryNormalizeSources(request.Sources, out var sources)
            || string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Summary)
            || string.IsNullOrWhiteSpace(request.Content) || string.IsNullOrWhiteSpace(request.Slug)
            || !Regex.IsMatch(request.Slug, "^[a-z0-9]+(-[a-z0-9]+)*$") || request.Slug is "latest" or "breaking" or "search" or "trending" or "category" or "district")
            return (ArticleResult.Invalid, null);

        if (!await db.NewsCategories.AnyAsync(x => x.Id == request.CategoryId && x.IsActive, ct))
            return (ArticleResult.Invalid, null);
        if (request.DistrictId is Guid districtId)
        {
            var activeStates = db.States.Where(x => x.IsActive).Select(x => x.Id);
            var activeDivisions = db.Divisions.Where(x => x.IsActive && activeStates.Contains(x.StateId)).Select(x => x.Id);
            if (!await db.Districts.AnyAsync(x => x.Id == districtId && x.IsActive && activeDivisions.Contains(x.DivisionId), ct))
                return (ArticleResult.Invalid, null);
        }

        if (!await LocalRegionValidation.ValidAsync(db,request.DistrictId,request.SubdivisionId,request.BlockId,ct))
            return (ArticleResult.Invalid,null);

        var rawTags = request.Tags ?? [];
        if (rawTags.Count > 20 || rawTags.Any(x => string.IsNullOrWhiteSpace(x) || x.Length > 80))
            return (ArticleResult.Invalid, null);
        var tags = rawTags.Select(x => x.Trim().Normalize(NormalizationForm.FormKC)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var additional = (request.AdditionalDistrictIds ?? []).Distinct().OrderBy(x => x).ToList();
        if (additional.Count > 20 || additional.Contains(Guid.Empty) || (request.DistrictId is Guid primary && additional.Contains(primary))
            || (additional.Count > 0 && request.DistrictId is null))
            return (ArticleResult.Invalid, null);
        if (additional.Count > 0)
        {
            var states = db.States.Where(x => x.IsActive).Select(x => x.Id);
            var divisions = db.Divisions.Where(x => x.IsActive && states.Contains(x.StateId)).Select(x => x.Id);
            if (await db.Districts.CountAsync(x => additional.Contains(x.Id) && x.IsActive && divisions.Contains(x.DivisionId), ct) != additional.Count)
                return (ArticleResult.Invalid, null);
        }

        var allowAnyMedia = isAdmin || receipt is not null;
        if (request.FeaturedMediaId is Guid mediaId && !await db.MediaFiles.AnyAsync(x => x.Id == mediaId && (allowAnyMedia || x.OwnerId == actorId), ct))
            return (ArticleResult.Invalid, null);

        if (receipt is not null && sources.Count == 0)
            return (ArticleResult.Invalid, null);
        if (request.English is { } english && !ArticleTranslationHelper.IsValid(english))
            return (ArticleResult.Invalid, null);

        var now = clock.GetUtcNow();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        NewsArticle article;
        if (id.HasValue)
        {
            var existing = await Visible(actorId, isAdmin).SingleOrDefaultAsync(x => x.Id == id.Value, ct);
            if (existing is null) return (ArticleResult.NotFound, null);
            if (existing.Status is not (NewsStatus.Draft or NewsStatus.Rejected)) return (ArticleResult.InvalidState, null);
            if (request.Version != existing.Version) return (ArticleResult.Conflict, null);
            article = existing;
            article.Version++;
        }
        else
        {
            if (request.Version != 0) return (ArticleResult.Invalid, null);
            article = new NewsArticle { AuthorId = actorId, CreatedAt = now, Status = NewsStatus.Draft, Origin = NewsOrigin.Manual, Version = 1 };
            db.NewsArticles.Add(article);
        }

        if (receipt is not null)
        {
            article.Status = NewsStatus.PendingApproval;
            article.Origin = NewsOrigin.AiIngestion;
            receipt.ArticleId = article.Id;
            receipt.CreatedAt = now;
            db.IngestionReceipts.Add(receipt);
            db.NewsApprovalHistory.Add(new NewsApprovalHistory { ArticleId = article.Id, ActorId = actorId,
                FromStatus = NewsStatus.Draft, ToStatus = NewsStatus.PendingApproval, Version = article.Version,
                Note = "Submitted through external integration.", CreatedAt = now });
        }
        article.FeaturedMediaId = request.FeaturedMediaId;
        article.Tags = tags;
        article.Title = request.Title.Trim();
        article.Slug = request.Slug;
        article.Summary = request.Summary.Trim();
        article.Content = request.Content.Trim();
        article.CategoryId = request.CategoryId;
        article.DistrictId = request.DistrictId;
        article.SubdivisionId = request.SubdivisionId;
        article.BlockId = request.BlockId;
        article.SeoTitle = request.SeoTitle?.Trim() ?? "";
        article.SeoDescription = request.SeoDescription?.Trim() ?? "";
        article.SocialCaption = request.SocialCaption?.Trim() ?? "";
        article.IsBreakingNews = request.IsBreakingNews;
        article.IsFeatured = request.IsFeatured;
        article.EventAt = request.EventAt?.ToUniversalTime();
        article.UpdatedAt = now;
        article.Fingerprint = Fingerprint(article.Title, article.CategoryId, article.DistrictId);
        if (request.English is { } englishTranslation)
            ArticleTranslationHelper.Apply(article, englishTranslation);

        var previous = id.HasValue
            ? await db.NewsArticleSources.Where(x => x.ArticleId == article.Id).ToListAsync(ct)
            : new List<NewsArticleSource>();
        var desired = sources.ToDictionary(x => x.Url, StringComparer.Ordinal);
        foreach (var old in previous)
        {
            if (desired.Remove(old.Url, out var replacement)) old.Name = replacement.Name;
            else db.NewsArticleSources.Remove(old);
        }
        foreach (var source in desired.Values)
            db.NewsArticleSources.Add(new NewsArticleSource { ArticleId = article.Id, Name = source.Name, Url = source.Url });

        var oldDistricts = id.HasValue
            ? await db.NewsArticleDistricts.Where(x => x.ArticleId == article.Id).ToListAsync(ct) : [];
        foreach (var old in oldDistricts.Where(x => !additional.Contains(x.DistrictId))) db.NewsArticleDistricts.Remove(old);
        foreach (var district in additional.Where(x => oldDistricts.All(old => old.DistrictId != x)))
            db.NewsArticleDistricts.Add(new NewsArticleDistrict { ArticleId = article.Id, DistrictId = district });

        var detail = Detail(article, sources, additional);
        db.NewsRevisions.Add(new NewsRevision
        {
            ArticleId = article.Id, EditorId = actorId, Version = article.Version, CreatedAt = now,
            SnapshotJson = JsonSerializer.Serialize(detail.Article, new JsonSerializerOptions(JsonSerializerDefaults.Web))
        });
        try
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return (ArticleResult.Success, detail);
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            return (ArticleResult.Conflict, null);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            await tx.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            return (ArticleResult.Conflict, null);
        }
    }

    public async Task<IReadOnlyList<RevisionItem>?> RevisionsAsync(Guid id, Guid actorId, bool isAdmin, CancellationToken ct)
    {
        if (!await Visible(actorId, isAdmin).AnyAsync(x => x.Id == id, ct)) return null;
        return await db.NewsRevisions.AsNoTracking().Where(x => x.ArticleId == id)
            .OrderByDescending(x => x.Version).Select(x => new RevisionItem(x.Version, x.EditorId, x.CreatedAt, x.SnapshotJson)).ToListAsync(ct);
    }

    private static ArticleDetail Detail(NewsArticle x, List<ArticleSourceInput> sources, List<Guid> additional) =>
        new(x.Id, x.AuthorId, x.Status.ToString(), x.Origin.ToString(),
            new SaveArticleRequest(x.Title, x.Slug, x.Summary, x.Content, x.CategoryId, x.DistrictId,
                x.SeoTitle, x.SeoDescription, x.SocialCaption, x.IsBreakingNews, x.IsFeatured, x.EventAt, sources, x.Version, x.Tags.ToList(), additional, x.FeaturedMediaId, x.SubdivisionId, x.BlockId, ArticleTranslationHelper.Read(x)),
            x.CreatedAt, x.UpdatedAt, x.PublishedAt);

    internal static string Fingerprint(string title, Guid category, Guid? district)
    {
        var normalized = Regex.Replace(title.Normalize(NormalizationForm.FormKC).Trim(), @"\s+", " ").ToUpperInvariant();
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{category:N}|{district:N}|{normalized}")));
    }

    internal static bool TryNormalizeSources(List<ArticleSourceInput>? inputs, out List<ArticleSourceInput> sources)
    {
        sources = [];
        if (inputs is null || inputs.Count > 20) return false;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var source in inputs)
        {
            if (source is null || string.IsNullOrWhiteSpace(source.Name) || source.Name.Length > 200
                || !Uri.TryCreate(source.Url, UriKind.Absolute, out var uri)
                || uri.Scheme is not ("http" or "https") || string.IsNullOrWhiteSpace(uri.Host)
                || !string.IsNullOrEmpty(uri.UserInfo)) return false;
            var url = new UriBuilder(uri) { Fragment = "" }.Uri.AbsoluteUri;
            if (url.Length > 2048 || !seen.Add(url)) return false;
            sources.Add(new ArticleSourceInput(source.Name.Trim(), url));
        }
        return true;
    }
}
