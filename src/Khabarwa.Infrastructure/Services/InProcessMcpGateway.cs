using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Khabarwa.Application.Contracts.Integration;
using Khabarwa.Application.Contracts.Masters;
using Khabarwa.Application.Contracts.Media;
using Khabarwa.Application.Contracts.News;
using Khabarwa.Application.Mcp;
using Khabarwa.Application.Services;
using Khabarwa.Domain.Entities;
using Khabarwa.Domain.Enums;
using Khabarwa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Khabarwa.Infrastructure.Services;

public sealed class InProcessMcpGateway(
    AppDbContext db,
    IMcpKeyService mcpKeys,
    IIntegrationKeyService integrationKeys,
    IMasterDataService masters,
    INewsIntegrationService news,
    IMediaService media,
    IConfiguration configuration,
    TimeProvider clock) : IMcpGateway
{
    private string? GetIntegrationApiKey() => configuration["KhabarwaMcp:IntegrationApiKey"]?.Trim();

    private async Task<IntegrationIdentity> AuthenticateIntegrationAsync(CancellationToken ct)
    {
        var secret = GetIntegrationApiKey();
        if (!string.IsNullOrWhiteSpace(secret))
        {
            return await integrationKeys.AuthenticateAsync(secret, ct)
                ?? throw new McpUpstreamException(403, "KhabarwaMcp:IntegrationApiKey is not authorized.");
        }

        return await integrationKeys.ResolveDefaultActiveAsync(ct)
            ?? throw new McpUpstreamException(403, "No active IntegrationApiKey with an active BackOfficeUser exists in database. Create one in /admin/integration.");
    }

    public async Task<VerifyMcpCallerResponse> VerifyCallerAsync(string rawSecret, CancellationToken ct)
    {
        var trimmed = rawSecret?.Trim() ?? "";
        try
        {
            return await mcpKeys.VerifyCallerAsync(trimmed, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new McpUpstreamException(500, SecretScrubber.ScrubException(ex, GetIntegrationApiKey(), trimmed));
        }
    }

    public Task<IReadOnlyList<RegionItem>> GetDistrictsAsync(Guid? divisionId, CancellationToken ct) =>
        masters.RegionsAsync(RegionLevel.District, divisionId, false, ct);

    public Task<IReadOnlyList<RegionItem>> GetRegionsByLevelAsync(string level, Guid? parentId, CancellationToken ct)
    {
        RegionLevel? regionLevel = level.ToLowerInvariant() switch
        {
            "state" => RegionLevel.State,
            "division" => RegionLevel.Division,
            "district" => RegionLevel.District,
            "subdivision" => RegionLevel.Subdivision,
            "block" => RegionLevel.Block,
            _ => null
        };

        if (regionLevel is null || parentId == Guid.Empty ||
            (regionLevel == RegionLevel.State && parentId.HasValue) ||
            (regionLevel != RegionLevel.State && !parentId.HasValue))
        {
            throw new McpUpstreamException(400, "Select a valid region level and its parent ID.");
        }

        return masters.RegionsAsync(regionLevel.Value, parentId, false, ct);
    }

    public Task<IReadOnlyList<CategoryItem>> GetCategoriesAsync(CancellationToken ct) =>
        masters.CategoriesAsync(false, ct);

    public async Task<DuplicateCheckResponse> CheckDuplicateAsync(DuplicateCheckRequest request, CancellationToken ct)
    {
        var result = await news.CheckDuplicatesAsync(request, ct);
        return result ?? throw new McpUpstreamException(400, "Invalid duplicate check request.");
    }

    public async Task<(IngestedNews News, bool Replayed)> SubmitDraftAsync(
        string idempotencyKey,
        SaveArticleRequest article,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            throw new McpUpstreamException(400, "Idempotency-Key is required.");

        try
        {
            var identity = await AuthenticateIntegrationAsync(ct);
            var (result, ingested) = await news.IngestAsync(identity, idempotencyKey, new IngestNewsRequest(article), ct);
            return result switch
            {
                IngestionResult.Created when ingested is not null => (ingested, false),
                IngestionResult.Replayed when ingested is not null => (ingested, true),
                IngestionResult.Conflict => throw new McpUpstreamException(409, "Duplicate article or idempotency key reused with different data."),
                IngestionResult.Forbidden => throw new McpUpstreamException(403, "Integration key is not authorized for draft ingestion."),
                _ => throw new McpUpstreamException(400, "Invalid article, source or classification.")
            };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (McpUpstreamException) { throw; }
        catch (Exception ex) { throw new McpUpstreamException(500, SecretScrubber.ScrubException(ex, GetIntegrationApiKey())); }
    }

    public async Task<IngestedNews?> GetDraftStatusAsync(Guid articleId, CancellationToken ct)
    {
        try
        {
            var identity = await AuthenticateIntegrationAsync(ct);
            return await news.StatusAsync(identity, articleId, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (McpUpstreamException) { throw; }
        catch (Exception ex) { throw new McpUpstreamException(500, SecretScrubber.ScrubException(ex, GetIntegrationApiKey())); }
    }

    public async Task<IReadOnlyList<ResolvedRegionMatch>> ResolveRegionAsync(string query, int limit, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(query))
            throw new McpUpstreamException(400, "Region query is required.");

        var clampedLimit = Math.Clamp(limit, 1, 20);
        var normalizedQuery = NormalizeText(query);
        var tokens = normalizedQuery
            .Split([',', ';', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (tokens.Length == 0)
            return [];

        var states = await db.States.AsNoTracking().Where(x => x.IsActive).ToDictionaryAsync(x => x.Id, ct);
        var divisions = (await db.Divisions.AsNoTracking().Where(x => x.IsActive).ToListAsync(ct))
            .Where(x => states.ContainsKey(x.StateId))
            .ToDictionary(x => x.Id);
        var districts = (await db.Districts.AsNoTracking().Where(x => x.IsActive).ToListAsync(ct))
            .Where(x => divisions.ContainsKey(x.DivisionId))
            .ToDictionary(x => x.Id);
        var subdivisions = (await db.Subdivisions.AsNoTracking().Where(x => x.IsActive).ToListAsync(ct))
            .Where(x => districts.ContainsKey(x.DistrictId))
            .ToDictionary(x => x.Id);
        var blocks = (await db.Blocks.AsNoTracking().Where(x => x.IsActive).ToListAsync(ct))
            .Where(x => subdivisions.ContainsKey(x.SubdivisionId))
            .ToList();

        var scored = new List<(int Score, ResolvedRegionMatch Match)>();

        foreach (var d in districts.Values)
        {
            var div = divisions[d.DivisionId];
            var st = states[div.StateId];
            var match = new ResolvedRegionMatch(st.Id, st.Name, div.Id, div.Name, d.Id, d.Name, null, null, null, null, "District");
            var score = ScoreCandidate(normalizedQuery, tokens,
                [d.Name, d.NameHindi, d.Slug],
                [div.Name, div.NameHindi, div.Slug, st.Name, st.NameHindi, st.Slug],
                levelWeight: 10);
            if (score > 0) scored.Add((score, match));
        }

        foreach (var s in subdivisions.Values)
        {
            var d = districts[s.DistrictId];
            var div = divisions[d.DivisionId];
            var st = states[div.StateId];
            var match = new ResolvedRegionMatch(st.Id, st.Name, div.Id, div.Name, d.Id, d.Name, s.Id, s.Name, null, null, "Subdivision");
            var score = ScoreCandidate(normalizedQuery, tokens,
                [s.Name, s.NameHindi, s.Slug],
                [d.Name, d.NameHindi, d.Slug, div.Name, div.NameHindi, div.Slug, st.Name, st.NameHindi, st.Slug],
                levelWeight: 20);
            if (score > 0) scored.Add((score, match));
        }

        foreach (var b in blocks)
        {
            var s = subdivisions[b.SubdivisionId];
            var d = districts[s.DistrictId];
            var div = divisions[d.DivisionId];
            var st = states[div.StateId];
            var match = new ResolvedRegionMatch(st.Id, st.Name, div.Id, div.Name, d.Id, d.Name, s.Id, s.Name, b.Id, b.Name, "Block");
            var score = ScoreCandidate(normalizedQuery, tokens,
                [b.Name, b.NameHindi, b.Slug],
                [s.Name, s.NameHindi, s.Slug, d.Name, d.NameHindi, d.Slug, div.Name, div.NameHindi, div.Slug, st.Name, st.NameHindi, st.Slug],
                levelWeight: 30);
            if (score > 0) scored.Add((score, match));
        }

        return scored
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Match.DistrictName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Match.SubdivisionName ?? "", StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Match.BlockName ?? "", StringComparer.OrdinalIgnoreCase)
            .Take(clampedLimit)
            .Select(x => x.Match)
            .ToList();
    }

    public async Task<IReadOnlyList<McpMediaSummary>> SearchMediaAsync(string? query, int limit, CancellationToken ct)
    {
        var page = await media.ListAsync(Guid.Empty, true, query, 1, Math.Clamp(limit, 1, 25), ct);
        return page.Items.Select(ToMediaSummary).ToList();
    }

    public async Task<McpMediaSummary> UploadMediaAsync(UploadMcpMediaRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.AltText) || request.AltText.Trim().Length > 300)
            throw new McpUpstreamException(400, "altText is required and must be 1..300 characters.");
        if (string.IsNullOrWhiteSpace(request.Credit) || request.Credit.Trim().Length > 300)
            throw new McpUpstreamException(400, "credit is required and must be 1..300 characters.");

        var rightsNote = string.IsNullOrWhiteSpace(request.RightsNote)
            ? "Editorial attribution provided via MCP"
            : request.RightsNote.Trim();
        if (rightsNote.Length > 500)
            throw new McpUpstreamException(400, "rightsNote must be <= 500 characters.");

        var hasUrl = !string.IsNullOrWhiteSpace(request.ImageUrl);
        var hasBase64 = !string.IsNullOrWhiteSpace(request.Base64Data);
        if (hasUrl == hasBase64)
            throw new McpUpstreamException(400, "Provide exactly one of imageUrl or base64Data.");

        var identity = await AuthenticateIntegrationAsync(ct);

        byte[] bytes;
        string fileName;

        if (hasBase64)
        {
            (bytes, var inferredExt) = DecodeBase64Image(request.Base64Data!);
            fileName = string.IsNullOrWhiteSpace(request.FileName)
                ? $"mcp-upload{inferredExt}"
                : request.FileName.Trim();
        }
        else
        {
            (bytes, var urlFileName) = await DownloadImageSafelyAsync(request.ImageUrl!.Trim(), ct);
            fileName = string.IsNullOrWhiteSpace(request.FileName) ? urlFileName : request.FileName.Trim();
        }

        var saved = await media.UploadAsync(
            identity.OwnerId,
            new MediaUpload(fileName, request.AltText.Trim(), request.Credit.Trim(), rightsNote, bytes),
            ct);

        if (saved is null)
            throw new McpUpstreamException(400, "Image could not be decoded or validated as JPEG, PNG, or WebP within size/dimension limits.");

        return ToMediaSummary(saved);
    }

    public async Task<McpDraftStatusResult?> GetDraftDetailStatusAsync(Guid articleId, CancellationToken ct)
    {
        var identity = await AuthenticateIntegrationAsync(ct);
        var article = await (from receipt in db.IngestionReceipts.AsNoTracking()
                             join a in db.NewsArticles.AsNoTracking() on receipt.ArticleId equals a.Id
                             where receipt.ApiKeyId == identity.KeyId && a.Id == articleId
                             select a).SingleOrDefaultAsync(ct);
        if (article is null)
            return null;

        var rejectionReason = await db.NewsApprovalHistory.AsNoTracking()
            .Where(h => h.ArticleId == articleId && h.ToStatus == NewsStatus.Rejected)
            .OrderByDescending(h => h.Version)
            .Select(h => h.Note)
            .FirstOrDefaultAsync(ct);

        return new McpDraftStatusResult(
            article.Id,
            article.Status.ToString(),
            article.Slug,
            article.Version,
            article.Status == NewsStatus.Published ? $"/news/{article.Slug}" : null,
            article.FeaturedMediaId,
            rejectionReason);
    }

    public async Task<IReadOnlyList<McpDraftSummary>> ListMyDraftsAsync(string? status, int limit, CancellationToken ct)
    {
        var identity = await AuthenticateIntegrationAsync(ct);
        NewsStatus? parsedStatus = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<NewsStatus>(status.Trim(), true, out var s) || !Enum.IsDefined(s))
                throw new McpUpstreamException(400, "Invalid draft status filter.");
            parsedStatus = s;
        }

        var clampedLimit = Math.Clamp(limit, 1, 50);
        var query = from receipt in db.IngestionReceipts.AsNoTracking()
                    join a in db.NewsArticles.AsNoTracking() on receipt.ArticleId equals a.Id
                    join c in db.NewsCategories.AsNoTracking() on a.CategoryId equals c.Id
                    join d in db.Districts.AsNoTracking() on a.DistrictId equals d.Id into dj
                    from d in dj.DefaultIfEmpty()
                    where receipt.ApiKeyId == identity.KeyId
                        && (!parsedStatus.HasValue || a.Status == parsedStatus.Value)
                    orderby a.UpdatedAt descending, a.Id
                    select new
                    {
                        a.Id,
                        a.Title,
                        a.Slug,
                        Status = a.Status.ToString(),
                        a.Version,
                        a.CategoryId,
                        CategoryName = c.Name,
                        a.DistrictId,
                        DistrictName = d != null ? d.Name : null,
                        a.FeaturedMediaId,
                        a.CreatedAt,
                        a.UpdatedAt
                    };

        var rows = await query.Take(clampedLimit).ToListAsync(ct);
        if (rows.Count == 0)
            return [];

        var ids = rows.Select(x => x.Id).ToList();
        var sourceCounts = await db.NewsArticleSources.AsNoTracking()
            .Where(x => ids.Contains(x.ArticleId))
            .GroupBy(x => x.ArticleId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var rejectionReasons = await GetLatestRejectionNotesAsync(ids, ct);

        return rows.Select(r => new McpDraftSummary(
            r.Id,
            r.Title,
            r.Slug,
            r.Status,
            r.Version,
            r.CategoryId,
            r.CategoryName,
            r.DistrictId,
            r.DistrictName,
            r.FeaturedMediaId,
            sourceCounts.GetValueOrDefault(r.Id, 0),
            r.CreatedAt,
            r.UpdatedAt,
            rejectionReasons.GetValueOrDefault(r.Id))).ToList();
    }

    public async Task<IngestedNews> UpdateDraftAsync(Guid articleId, SaveArticleRequest article, CancellationToken ct)
    {
        var identity = await AuthenticateIntegrationAsync(ct);
        var isOwned = await db.IngestionReceipts.AsNoTracking()
            .AnyAsync(x => x.ApiKeyId == identity.KeyId && x.ArticleId == articleId, ct);
        if (!isOwned)
            throw new McpUpstreamException(404, $"Requested draft '{articleId:D}' was not found.");

        if (!NewsArticleService.TryNormalizeSources(article.Sources, out var sources) || sources.Count == 0
            || string.IsNullOrWhiteSpace(article.Title) || string.IsNullOrWhiteSpace(article.Summary)
            || string.IsNullOrWhiteSpace(article.Content) || string.IsNullOrWhiteSpace(article.Slug)
            || !Regex.IsMatch(article.Slug, "^[a-z0-9]+(-[a-z0-9]+)*$")
            || article.Slug is "latest" or "breaking" or "search" or "trending" or "category" or "district")
        {
            throw new McpUpstreamException(400, "Invalid article fields, slug, or sources.");
        }

        var rawTags = article.Tags ?? [];
        if (rawTags.Count > 20 || rawTags.Any(x => string.IsNullOrWhiteSpace(x) || x.Length > 80))
            throw new McpUpstreamException(400, "Invalid article tags.");
        var tags = rawTags.Select(x => x.Trim().Normalize(NormalizationForm.FormKC)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        var additional = (article.AdditionalDistrictIds ?? []).Distinct().OrderBy(x => x).ToList();
        if (additional.Count > 20 || additional.Contains(Guid.Empty)
            || (article.DistrictId is Guid primary && additional.Contains(primary))
            || (additional.Count > 0 && article.DistrictId is null))
        {
            throw new McpUpstreamException(400, "Invalid additionalDistrictIds configuration.");
        }

        await ValidateClassificationAndRegionsAsync(
            article.CategoryId,
            article.DistrictId,
            article.SubdivisionId,
            article.BlockId,
            additional,
            ct);

        if (article.FeaturedMediaId is Guid mediaId && !await db.MediaFiles.AnyAsync(x => x.Id == mediaId, ct))
            throw new McpUpstreamException(400, $"FeaturedMediaId '{mediaId:D}' does not exist.");

        if (await db.NewsArticles.AnyAsync(x => x.Slug == article.Slug && x.Id != articleId, ct))
            throw new McpUpstreamException(409, $"Slug '{article.Slug}' is already in use.");

        var now = clock.GetUtcNow();
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var existing = await db.NewsArticles.SingleOrDefaultAsync(x => x.Id == articleId, ct);
        if (existing is null)
            throw new McpUpstreamException(404, $"Requested draft '{articleId:D}' was not found.");

        if (existing.Status is not (NewsStatus.PendingApproval or NewsStatus.Rejected))
            throw new McpUpstreamException(409, $"Article in status '{existing.Status}' cannot be edited via update_news_draft.");

        if (article.Version != existing.Version)
            throw new McpUpstreamException(409, $"Version conflict: expected version {existing.Version}.");

        var previousStatus = existing.Status;
        existing.Version++;
        existing.Status = NewsStatus.PendingApproval;
        existing.FeaturedMediaId = article.FeaturedMediaId;
        existing.Tags = tags;
        existing.Title = article.Title.Trim();
        existing.Slug = article.Slug;
        existing.Summary = article.Summary.Trim();
        existing.Content = article.Content.Trim();
        existing.CategoryId = article.CategoryId;
        existing.DistrictId = article.DistrictId;
        existing.SubdivisionId = article.SubdivisionId;
        existing.BlockId = article.BlockId;
        existing.SeoTitle = article.SeoTitle?.Trim() ?? "";
        existing.SeoDescription = article.SeoDescription?.Trim() ?? "";
        existing.SocialCaption = article.SocialCaption?.Trim() ?? "";
        existing.IsBreakingNews = article.IsBreakingNews;
        existing.IsFeatured = article.IsFeatured;
        existing.EventAt = article.EventAt?.ToUniversalTime();
        existing.UpdatedAt = now;
        existing.Fingerprint = NewsArticleService.Fingerprint(existing.Title, existing.CategoryId, existing.DistrictId);

        var previousSources = await db.NewsArticleSources.Where(x => x.ArticleId == articleId).ToListAsync(ct);
        var desiredSources = sources.ToDictionary(x => x.Url, StringComparer.Ordinal);
        foreach (var old in previousSources)
        {
            if (desiredSources.Remove(old.Url, out var replacement)) old.Name = replacement.Name;
            else db.NewsArticleSources.Remove(old);
        }
        foreach (var source in desiredSources.Values)
            db.NewsArticleSources.Add(new NewsArticleSource { ArticleId = articleId, Name = source.Name, Url = source.Url });

        var oldDistricts = await db.NewsArticleDistricts.Where(x => x.ArticleId == articleId).ToListAsync(ct);
        foreach (var old in oldDistricts.Where(x => !additional.Contains(x.DistrictId)))
            db.NewsArticleDistricts.Remove(old);
        foreach (var dId in additional.Where(x => oldDistricts.All(old => old.DistrictId != x)))
            db.NewsArticleDistricts.Add(new NewsArticleDistrict { ArticleId = articleId, DistrictId = dId });

        db.NewsApprovalHistory.Add(new NewsApprovalHistory
        {
            ArticleId = articleId,
            ActorId = existing.AuthorId,
            FromStatus = previousStatus,
            ToStatus = NewsStatus.PendingApproval,
            Version = existing.Version,
            Note = "Draft updated via MCP.",
            CreatedAt = now
        });

        var snapshotPayload = new SaveArticleRequest(
            existing.Title, existing.Slug, existing.Summary, existing.Content, existing.CategoryId, existing.DistrictId,
            existing.SeoTitle, existing.SeoDescription, existing.SocialCaption, existing.IsBreakingNews, existing.IsFeatured,
            existing.EventAt, sources, existing.Version, tags.ToList(), additional, existing.FeaturedMediaId,
            existing.SubdivisionId, existing.BlockId);
        db.NewsRevisions.Add(new NewsRevision
        {
            ArticleId = articleId,
            EditorId = existing.AuthorId,
            Version = existing.Version,
            CreatedAt = now,
            SnapshotJson = JsonSerializer.Serialize(snapshotPayload, new JsonSerializerOptions(JsonSerializerDefaults.Web))
        });

        try
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return new IngestedNews(existing.Id, existing.Status.ToString(), existing.Slug, existing.Version);
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            throw new McpUpstreamException(409, "Concurrent modification detected while updating draft.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            await tx.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            throw new McpUpstreamException(409, "Duplicate headline, slug, or version conflict while updating draft.");
        }
    }

    public async Task<IReadOnlyList<McpRecentArticleSummary>> SearchRecentArticlesAsync(
        string? query,
        Guid? districtId,
        Guid? categoryId,
        int hours,
        int limit,
        CancellationToken ct)
    {
        var clampedHours = Math.Clamp(hours, 1, 168);
        var clampedLimit = Math.Clamp(limit, 1, 30);
        var cutoff = clock.GetUtcNow().AddHours(-clampedHours);
        var term = string.IsNullOrWhiteSpace(query) ? null : query.Trim();

        var q = from a in db.NewsArticles.AsNoTracking()
                join c in db.NewsCategories.AsNoTracking() on a.CategoryId equals c.Id
                join d in db.Districts.AsNoTracking() on a.DistrictId equals d.Id into dj
                from d in dj.DefaultIfEmpty()
                where a.Status == NewsStatus.Published
                    && a.PublishedAt != null
                    && a.PublishedAt >= cutoff
                    && (!districtId.HasValue || a.DistrictId == districtId.Value)
                    && (!categoryId.HasValue || a.CategoryId == categoryId.Value)
                    && (term == null || a.Title.Contains(term) || a.Summary.Contains(term))
                orderby a.PublishedAt descending, a.Id
                select new McpRecentArticleSummary(
                    a.Id,
                    a.Title,
                    a.Slug,
                    a.Summary,
                    c.Name,
                    d != null ? d.Name : null,
                    a.FeaturedMediaId,
                    a.PublishedAt!.Value,
                    "/news/" + a.Slug);

        return await q.Take(clampedLimit).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<McpDraftSummary>> ListPendingDraftsAsync(
        Guid? districtId,
        Guid? categoryId,
        int limit,
        CancellationToken ct)
    {
        var clampedLimit = Math.Clamp(limit, 1, 50);
        var query = from a in db.NewsArticles.AsNoTracking()
                    join c in db.NewsCategories.AsNoTracking() on a.CategoryId equals c.Id
                    join d in db.Districts.AsNoTracking() on a.DistrictId equals d.Id into dj
                    from d in dj.DefaultIfEmpty()
                    where (a.Status == NewsStatus.PendingApproval || a.Status == NewsStatus.UnderReview)
                        && (!districtId.HasValue || a.DistrictId == districtId.Value)
                        && (!categoryId.HasValue || a.CategoryId == categoryId.Value)
                    orderby a.UpdatedAt descending, a.Id
                    select new
                    {
                        a.Id,
                        a.Title,
                        a.Slug,
                        Status = a.Status.ToString(),
                        a.Version,
                        a.CategoryId,
                        CategoryName = c.Name,
                        a.DistrictId,
                        DistrictName = d != null ? d.Name : null,
                        a.FeaturedMediaId,
                        a.CreatedAt,
                        a.UpdatedAt
                    };

        var rows = await query.Take(clampedLimit).ToListAsync(ct);
        if (rows.Count == 0)
            return [];

        var ids = rows.Select(x => x.Id).ToList();
        var sourceCounts = await db.NewsArticleSources.AsNoTracking()
            .Where(x => ids.Contains(x.ArticleId))
            .GroupBy(x => x.ArticleId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var rejectionReasons = await GetLatestRejectionNotesAsync(ids, ct);

        return rows.Select(r => new McpDraftSummary(
            r.Id,
            r.Title,
            r.Slug,
            r.Status,
            r.Version,
            r.CategoryId,
            r.CategoryName,
            r.DistrictId,
            r.DistrictName,
            r.FeaturedMediaId,
            sourceCounts.GetValueOrDefault(r.Id, 0),
            r.CreatedAt,
            r.UpdatedAt,
            rejectionReasons.GetValueOrDefault(r.Id))).ToList();
    }

    public async Task<McpDraftDetail?> GetPendingDraftDetailAsync(Guid articleId, CancellationToken ct)
    {
        var row = await (from a in db.NewsArticles.AsNoTracking()
                         join c in db.NewsCategories.AsNoTracking() on a.CategoryId equals c.Id
                         join d in db.Districts.AsNoTracking() on a.DistrictId equals d.Id into dj
                         from d in dj.DefaultIfEmpty()
                         join s in db.Subdivisions.AsNoTracking() on a.SubdivisionId equals s.Id into sj
                         from s in sj.DefaultIfEmpty()
                         join b in db.Blocks.AsNoTracking() on a.BlockId equals b.Id into bj
                         from b in bj.DefaultIfEmpty()
                         where a.Id == articleId &&
                             (a.Status == NewsStatus.PendingApproval || a.Status == NewsStatus.UnderReview ||
                              a.Status == NewsStatus.Rejected || a.Status == NewsStatus.Published)
                         select new
                         {
                             Article = a,
                             CategoryName = c.Name,
                             DistrictName = d != null ? d.Name : null,
                             SubdivisionName = s != null ? s.Name : null,
                             BlockName = b != null ? b.Name : null
                         }).SingleOrDefaultAsync(ct);

        if (row is null)
            return null;

        var sources = await db.NewsArticleSources.AsNoTracking()
            .Where(x => x.ArticleId == articleId)
            .OrderBy(x => x.Url)
            .Select(x => new ArticleSourceInput(x.Name, x.Url))
            .ToListAsync(ct);

        var rejectionReason = await db.NewsApprovalHistory.AsNoTracking()
            .Where(h => h.ArticleId == articleId && h.ToStatus == NewsStatus.Rejected)
            .OrderByDescending(h => h.Version)
            .Select(h => h.Note)
            .FirstOrDefaultAsync(ct);

        var article = row.Article;
        return new McpDraftDetail(
            article.Id,
            article.Title,
            article.Slug,
            article.Summary,
            article.Content,
            article.Status.ToString(),
            article.Version,
            article.CategoryId,
            row.CategoryName,
            article.DistrictId,
            row.DistrictName,
            article.SubdivisionId,
            row.SubdivisionName,
            article.BlockId,
            row.BlockName,
            article.FeaturedMediaId,
            article.Tags,
            sources,
            article.SeoTitle,
            article.SeoDescription,
            article.SocialCaption,
            article.IsBreakingNews,
            article.IsFeatured,
            article.EventAt,
            article.CreatedAt,
            article.UpdatedAt,
            rejectionReason,
            UntrustedExternalContent: true);
    }

    public async Task<McpWorkflowActionResult> PublishVerifiedDraftAsync(
        McpCallerContext caller,
        Guid articleId,
        int version,
        string verificationNote,
        Guid? featuredMediaId,
        CancellationToken ct)
    {
        if (caller.AccessMode != McpKeyAccessMode.Publish)
            throw new McpUpstreamException(403, "This MCP key has Draft-only access; publishing requires Publish access mode.");

        var trimmedNote = verificationNote?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(trimmedNote) || trimmedNote.Length > 1500)
            throw new McpUpstreamException(400, "verificationNote is required and must be 1..1500 characters.");

        var actor = await db.Users.AsNoTracking()
            .Where(x => x.IsActive && x.Role == UserRole.SuperAdmin)
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .FirstOrDefaultAsync(ct);
        if (actor is null)
            throw new McpUpstreamException(403, "No active SuperAdmin actor exists in the database.");

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var article = await db.NewsArticles.SingleOrDefaultAsync(x => x.Id == articleId, ct);
        if (article is null)
            throw new McpUpstreamException(404, $"Requested draft '{articleId:D}' was not found.");

        if (article.Status is not (NewsStatus.PendingApproval or NewsStatus.UnderReview))
            throw new McpUpstreamException(409, $"Article in '{article.Status}' status cannot be published from the pending queue.");

        if (article.Version != version)
            throw new McpUpstreamException(409, $"Version conflict: expected version {article.Version}.");

        if (!await db.NewsArticleSources.AnyAsync(x => x.ArticleId == articleId, ct))
            throw new McpUpstreamException(400, "Article must have at least one valid source before publishing.");

        var additionalDistricts = await db.NewsArticleDistricts.AsNoTracking()
            .Where(x => x.ArticleId == articleId)
            .Select(x => x.DistrictId)
            .ToListAsync(ct);

        await ValidateClassificationAndRegionsAsync(
            article.CategoryId,
            article.DistrictId,
            article.SubdivisionId,
            article.BlockId,
            additionalDistricts,
            ct);

        if (featuredMediaId.HasValue)
        {
            if (!await db.MediaFiles.AnyAsync(x => x.Id == featuredMediaId.Value, ct))
                throw new McpUpstreamException(400, $"FeaturedMediaId '{featuredMediaId.Value:D}' does not exist.");
            article.FeaturedMediaId = featuredMediaId.Value;
        }

        var now = clock.GetUtcNow();
        var previousStatus = article.Status;
        var keyLabel = caller.KeyName ?? caller.KeyId?.ToString("D") ?? "unknown";
        var note = $"[MCP Key: {keyLabel}] Cross-verified & published: {trimmedNote}";

        article.Version++;
        db.NewsApprovalHistory.Add(new NewsApprovalHistory
        {
            ArticleId = articleId,
            ActorId = actor.Id,
            FromStatus = previousStatus,
            ToStatus = NewsStatus.Approved,
            Version = article.Version,
            Note = note,
            CreatedAt = now
        });

        article.Version++;
        article.Status = NewsStatus.Published;
        article.PublishedAt = now;
        article.UpdatedAt = now;
        db.NewsApprovalHistory.Add(new NewsApprovalHistory
        {
            ArticleId = articleId,
            ActorId = actor.Id,
            FromStatus = NewsStatus.Approved,
            ToStatus = NewsStatus.Published,
            Version = article.Version,
            Note = note,
            CreatedAt = now
        });

        try
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return new McpWorkflowActionResult(
                article.Id,
                article.Status.ToString(),
                article.Slug,
                article.Version,
                article.UpdatedAt,
                article.PublishedAt,
                $"/news/{article.Slug}",
                note);
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            throw new McpUpstreamException(409, "Concurrent modification detected while publishing draft.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            await tx.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            throw new McpUpstreamException(409, "Conflict while recording approval history or publishing draft.");
        }
    }

    public async Task<McpWorkflowActionResult> RejectDraftAsync(
        McpCallerContext caller,
        Guid articleId,
        int version,
        string reason,
        CancellationToken ct)
    {
        if (caller.AccessMode != McpKeyAccessMode.Publish)
            throw new McpUpstreamException(403, "This MCP key has Draft-only access; rejecting drafts requires Publish access mode.");

        var trimmedReason = reason?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(trimmedReason) || trimmedReason.Length > 1500)
            throw new McpUpstreamException(400, "reason is required and must be 1..1500 characters.");

        var actor = await db.Users.AsNoTracking()
            .Where(x => x.IsActive && x.Role == UserRole.SuperAdmin)
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .FirstOrDefaultAsync(ct);
        if (actor is null)
            throw new McpUpstreamException(403, "No active SuperAdmin actor exists in the database.");

        var article = await db.NewsArticles.SingleOrDefaultAsync(x => x.Id == articleId, ct);
        if (article is null)
            throw new McpUpstreamException(404, $"Requested draft '{articleId:D}' was not found.");

        if (article.Status is not (NewsStatus.PendingApproval or NewsStatus.UnderReview))
            throw new McpUpstreamException(409, $"Article in '{article.Status}' status cannot be rejected.");

        if (article.Version != version)
            throw new McpUpstreamException(409, $"Version conflict: expected version {article.Version}.");

        var now = clock.GetUtcNow();
        var previousStatus = article.Status;
        var keyLabel = caller.KeyName ?? caller.KeyId?.ToString("D") ?? "unknown";
        var note = $"[MCP Key: {keyLabel}] Rejected: {trimmedReason}";

        article.Version++;
        article.Status = NewsStatus.Rejected;
        article.UpdatedAt = now;
        db.NewsApprovalHistory.Add(new NewsApprovalHistory
        {
            ArticleId = articleId,
            ActorId = actor.Id,
            FromStatus = previousStatus,
            ToStatus = NewsStatus.Rejected,
            Version = article.Version,
            Note = note,
            CreatedAt = now
        });

        try
        {
            await db.SaveChangesAsync(ct);
            return new McpWorkflowActionResult(
                article.Id,
                article.Status.ToString(),
                article.Slug,
                article.Version,
                article.UpdatedAt,
                article.PublishedAt,
                null,
                note);
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            throw new McpUpstreamException(409, "Concurrent modification detected while rejecting draft.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            db.ChangeTracker.Clear();
            throw new McpUpstreamException(409, "Conflict while recording rejection history.");
        }
    }

    private async Task ValidateClassificationAndRegionsAsync(
        Guid categoryId,
        Guid? districtId,
        Guid? subdivisionId,
        Guid? blockId,
        IReadOnlyList<Guid> additionalDistrictIds,
        CancellationToken ct)
    {
        if (!await db.NewsCategories.AnyAsync(x => x.Id == categoryId && x.IsActive, ct))
            throw new McpUpstreamException(400, $"Category '{categoryId:D}' is invalid or inactive.");

        var activeStates = db.States.Where(x => x.IsActive).Select(x => x.Id);
        var activeDivisions = db.Divisions.Where(x => x.IsActive && activeStates.Contains(x.StateId)).Select(x => x.Id);
        var activeDistricts = db.Districts.Where(x => x.IsActive && activeDivisions.Contains(x.DivisionId)).Select(x => x.Id);

        if (districtId is Guid primary && !await activeDistricts.ContainsAsync(primary, ct))
            throw new McpUpstreamException(400, $"District '{primary:D}' is invalid or inactive.");

        if (!await LocalRegionValidation.ValidAsync(db, districtId, subdivisionId, blockId, ct))
            throw new McpUpstreamException(400, "Subdivision or block hierarchy is invalid or inactive.");

        if (additionalDistrictIds.Count > 0 &&
            await db.Districts.CountAsync(x => additionalDistrictIds.Contains(x.Id) && activeDistricts.Contains(x.Id), ct) != additionalDistrictIds.Count)
        {
            throw new McpUpstreamException(400, "One or more additionalDistrictIds are invalid or inactive.");
        }
    }

    private async Task<Dictionary<Guid, string>> GetLatestRejectionNotesAsync(IReadOnlyList<Guid> articleIds, CancellationToken ct)
    {
        var history = await db.NewsApprovalHistory.AsNoTracking()
            .Where(h => articleIds.Contains(h.ArticleId) && h.ToStatus == NewsStatus.Rejected)
            .OrderByDescending(h => h.Version)
            .Select(h => new { h.ArticleId, h.Note })
            .ToListAsync(ct);

        var map = new Dictionary<Guid, string>();
        foreach (var item in history)
            map.TryAdd(item.ArticleId, item.Note);
        return map;
    }

    private static McpMediaSummary ToMediaSummary(MediaItem m) =>
        new(m.Id, m.OriginalName, m.AltText, m.Credit, m.ContentType, m.Width, m.Height,
            (int)Math.Min(m.SizeBytes, int.MaxValue), $"/api/v1/media/{m.Id}/thumbnail", m.CreatedAt);

    private static string NormalizeText(string value) =>
        value.Trim().Normalize(NormalizationForm.FormKC);

    private static int ScoreCandidate(
        string fullQuery,
        string[] tokens,
        string[] primaryFields,
        string[] ancestorFields,
        int levelWeight)
    {
        var normalizedPrimary = primaryFields.Select(NormalizeText).Where(x => x.Length > 0).ToArray();
        var normalizedAncestors = ancestorFields.Select(NormalizeText).Where(x => x.Length > 0).ToArray();

        var bestPrimary = 0;
        if (normalizedPrimary.Any(f => string.Equals(f, fullQuery, StringComparison.OrdinalIgnoreCase)))
            bestPrimary = 2000;
        else
        {
            foreach (var token in tokens)
            {
                if (normalizedPrimary.Any(f => string.Equals(f, token, StringComparison.OrdinalIgnoreCase)))
                    bestPrimary = Math.Max(bestPrimary, 1000);
                else if (normalizedPrimary.Any(f => f.StartsWith(token, StringComparison.OrdinalIgnoreCase)))
                    bestPrimary = Math.Max(bestPrimary, 500);
                else if (normalizedPrimary.Any(f => f.Contains(token, StringComparison.OrdinalIgnoreCase)))
                    bestPrimary = Math.Max(bestPrimary, 250);
            }
        }

        var ancestorMatches = 0;
        foreach (var token in tokens)
        {
            var matchesPrimary = normalizedPrimary.Any(f => f.Contains(token, StringComparison.OrdinalIgnoreCase));
            var matchesAncestor = normalizedAncestors.Any(f => f.Contains(token, StringComparison.OrdinalIgnoreCase));
            if (!matchesPrimary && !matchesAncestor)
                return 0;
            if (matchesAncestor)
                ancestorMatches++;
        }

        if (bestPrimary == 0 && ancestorMatches == 0)
            return 0;

        return bestPrimary + (ancestorMatches * 100) + levelWeight;
    }

    private static (byte[] Bytes, string Extension) DecodeBase64Image(string raw)
    {
        var trimmed = raw.Trim();
        var ext = ".png";

        if (trimmed.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            var marker = trimmed.IndexOf(";base64,", StringComparison.OrdinalIgnoreCase);
            if (marker < 0)
                throw new McpUpstreamException(400, "base64Data data URI must use ';base64,' encoding.");

            var mime = trimmed["data:".Length..marker].Trim();
            if (!mime.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                throw new McpUpstreamException(400, "base64Data MIME type must start with 'image/'.");

            ext = mime.ToLowerInvariant() switch
            {
                "image/jpeg" or "image/jpg" => ".jpg",
                "image/webp" => ".webp",
                _ => ".png"
            };
            trimmed = trimmed[(marker + ";base64,".Length)..].Trim();
        }

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(trimmed);
        }
        catch (FormatException)
        {
            throw new McpUpstreamException(400, "base64Data is not valid base64.");
        }

        if (bytes.Length is < 1 or > MediaService.MaximumInputBytes)
            throw new McpUpstreamException(400, $"Decoded image size must be 1..{MediaService.MaximumInputBytes} bytes.");

        return (bytes, ext);
    }

    private static async Task<(byte[] Bytes, string FileName)> DownloadImageSafelyAsync(string imageUrl, CancellationToken ct)
    {
        if (!Uri.TryCreate(imageUrl, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            string.IsNullOrWhiteSpace(uri.Host))
        {
            throw new McpUpstreamException(400, "imageUrl must be a valid HTTPS URL without userinfo.");
        }

        IPAddress[] addresses;
        try
        {
            addresses = IPAddress.TryParse(uri.Host, out var literalIp)
                ? [literalIp]
                : await Dns.GetHostAddressesAsync(uri.Host, ct);
        }
        catch (Exception ex) when (ex is SocketException or ArgumentException)
        {
            throw new McpUpstreamException(400, "imageUrl host could not be resolved.");
        }

        if (addresses.Length == 0 || addresses.Any(IsDisallowedIp))
            throw new McpUpstreamException(400, "imageUrl resolves to a disallowed private, loopback, or link-local IP address.");

        using var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            ConnectTimeout = TimeSpan.FromSeconds(10),
            ConnectCallback = async (context, token) =>
            {
                Exception? lastError = null;
                foreach (var ip in addresses)
                {
                    var socket = new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                    try
                    {
                        await socket.ConnectAsync(new IPEndPoint(ip, context.DnsEndPoint.Port), token);
                        return new NetworkStream(socket, ownsSocket: true);
                    }
                    catch (Exception ex) when (ex is SocketException or OperationCanceledException)
                    {
                        socket.Dispose();
                        if (token.IsCancellationRequested) throw;
                        lastError = ex;
                    }
                }

                throw lastError ?? new HttpRequestException("Unable to connect to image host.");
            }
        };

        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) };
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new McpUpstreamException(400, "Failed to download image from imageUrl.");
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
                throw new McpUpstreamException(400, $"imageUrl returned HTTP {(int)response.StatusCode}; redirects and error responses are not allowed.");

            var mediaType = response.Content.Headers.ContentType?.MediaType;
            if (string.IsNullOrWhiteSpace(mediaType) || !mediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                throw new McpUpstreamException(400, "imageUrl response Content-Type must be an image/* MIME type.");

            if (response.Content.Headers.ContentLength is > MediaService.MaximumInputBytes)
                throw new McpUpstreamException(400, $"Image exceeds maximum size of {MediaService.MaximumInputBytes} bytes.");

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var ms = new MemoryStream();
            var buffer = new byte[16 * 1024];
            var total = 0;
            while (true)
            {
                var read = await stream.ReadAsync(buffer, ct);
                if (read == 0) break;
                total += read;
                if (total > MediaService.MaximumInputBytes)
                    throw new McpUpstreamException(400, $"Downloaded image exceeds maximum size of {MediaService.MaximumInputBytes} bytes.");
                ms.Write(buffer, 0, read);
            }

            if (total == 0)
                throw new McpUpstreamException(400, "Downloaded image is empty.");

            var rawSegment = uri.Segments.LastOrDefault()?.Trim('/');
            var ext = mediaType.ToLowerInvariant() switch
            {
                "image/png" => ".png",
                "image/webp" => ".webp",
                _ => ".jpg"
            };
            var fileName = string.IsNullOrWhiteSpace(rawSegment) || !rawSegment.Contains('.')
                ? $"mcp-image{ext}"
                : rawSegment;

            return (ms.ToArray(), fileName);
        }
    }

    private static bool IsDisallowedIp(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6)
            ip = ip.MapToIPv4();

        if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any) ||
            ip.Equals(IPAddress.Broadcast) || ip.Equals(IPAddress.None) || ip.Equals(IPAddress.IPv6None))
            return true;

        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = ip.GetAddressBytes();
            return b[0] == 0                                        // 0.0.0.0/8
                || b[0] == 10                                       // 10.0.0.0/8
                || (b[0] == 100 && (b[1] & 0xC0) == 64)             // 100.64.0.0/10 (CGNAT)
                || b[0] == 127                                      // 127.0.0.0/8
                || (b[0] == 169 && b[1] == 254)                     // 169.254.0.0/16 (link-local)
                || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)        // 172.16.0.0/12
                || (b[0] == 192 && b[1] == 168)                     // 192.168.0.0/16
                || (b[0] == 192 && b[1] == 0 && (b[2] == 0 || b[2] == 2))
                || (b[0] == 198 && (b[1] == 18 || b[1] == 19))
                || b[0] >= 224;                                     // 224.0.0.0/4 multicast + 240/4 reserved
        }

        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast || ip.IsIPv6Teredo)
                return true;
            var b = ip.GetAddressBytes();
            if ((b[0] & 0xFE) == 0xFC)                              // fc00::/7 unique local
                return true;
            return false;
        }

        return true;
    }
}
