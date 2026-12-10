using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Khabarwa.Application.Contracts.News;
using Khabarwa.Application.Services;
using Khabarwa.Domain.Entities;
using Khabarwa.Domain.Enums;
using Khabarwa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Khabarwa.Infrastructure.Services;

public sealed class NewsWorkflowService(AppDbContext db, TimeProvider clock) : INewsWorkflowService
{
    private Task<User?> ActorAsync(Guid id, CancellationToken ct) =>
        db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.IsActive, ct);

    public async Task<(WorkflowResult Result, NewsTransitionResponse? Article)> TransitionAsync(Guid id, Guid actorId,
        NewsAction action, NewsTransitionRequest request, CancellationToken ct)
    {
        var actor = await ActorAsync(actorId, ct);
        if (actor is null) return (WorkflowResult.Forbidden, null);
        var admin = actor.Role == UserRole.SuperAdmin;
        if (!admin && action != NewsAction.Submit) return (WorkflowResult.Forbidden, null);
        var article = await db.NewsArticles.SingleOrDefaultAsync(x => x.Id == id && (admin || x.AuthorId == actorId), ct);
        if (article is null) return (WorkflowResult.NotFound, null);
        if (article.Version != request.Version) return (WorkflowResult.Conflict, null);
        var next = (article.Status, action) switch
        {
            (NewsStatus.Draft or NewsStatus.Rejected, NewsAction.Submit) => NewsStatus.PendingApproval,
            (NewsStatus.PendingApproval, NewsAction.Review) => NewsStatus.UnderReview,
            (NewsStatus.PendingApproval or NewsStatus.UnderReview, NewsAction.Approve) => NewsStatus.Approved,
            (NewsStatus.PendingApproval or NewsStatus.UnderReview or NewsStatus.Approved, NewsAction.Reject) => NewsStatus.Rejected,
            (NewsStatus.Approved, NewsAction.Publish) => NewsStatus.Published,
            (NewsStatus.Published, NewsAction.Archive) => NewsStatus.Archived,
            _ => (NewsStatus?)null
        };
        if (next is null) return (WorkflowResult.InvalidState, null);
        var note = request.Note?.Trim() ?? "";
        if (note.Length > 2000 || (action is NewsAction.Reject or NewsAction.Archive && string.IsNullOrWhiteSpace(note)))
            return (WorkflowResult.Invalid, null);

        if (action is NewsAction.Submit or NewsAction.Approve or NewsAction.Publish)
        {
            if (!await db.NewsArticleSources.AnyAsync(x => x.ArticleId == id, ct)
                || !await db.NewsCategories.AnyAsync(x => x.Id == article.CategoryId && x.IsActive, ct))
                return (WorkflowResult.Invalid, null);
            if (!await LocalRegionValidation.ValidAsync(db,article.DistrictId,article.SubdivisionId,article.BlockId,ct))
                return (WorkflowResult.Invalid,null);
            var states = db.States.Where(x => x.IsActive).Select(x => x.Id);
            var divisions = db.Divisions.Where(x => x.IsActive && states.Contains(x.StateId)).Select(x => x.Id);
            var districts = db.Districts.Where(x => x.IsActive && divisions.Contains(x.DivisionId)).Select(x => x.Id);
            if (article.DistrictId is Guid primary && !await districts.ContainsAsync(primary, ct))
                return (WorkflowResult.Invalid, null);
            if (await db.NewsArticleDistricts.AnyAsync(x => x.ArticleId == id && !districts.Contains(x.DistrictId), ct))
                return (WorkflowResult.Invalid, null);
        }

        var now = clock.GetUtcNow();
        var previous = article.Status;
        article.Status = next.Value;
        article.UpdatedAt = now;
        article.Version++;
        if (next == NewsStatus.Published) article.PublishedAt = now;
        db.NewsApprovalHistory.Add(new NewsApprovalHistory
        {
            ArticleId = id, ActorId = actorId, FromStatus = previous, ToStatus = next.Value,
            Version = article.Version, Note = note, CreatedAt = now
        });
        try
        {
            // EF Core makes the article update and append-only history insert atomic.
            await db.SaveChangesAsync(ct);
            return (WorkflowResult.Success, new NewsTransitionResponse(id, article.Status.ToString(),
                article.Version, article.UpdatedAt, article.PublishedAt));
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return (WorkflowResult.Conflict, null);
        }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
        {
            db.ChangeTracker.Clear();
            return (WorkflowResult.Conflict, null);
        }
    }

    public async Task<IReadOnlyList<NewsHistoryItem>?> HistoryAsync(Guid id, Guid actorId, CancellationToken ct)
    {
        var actor = await ActorAsync(actorId, ct);
        if (actor is null || !await db.NewsArticles.AnyAsync(x => x.Id == id &&
            (actor.Role == UserRole.SuperAdmin || x.AuthorId == actorId), ct)) return null;
        return await (from h in db.NewsApprovalHistory.AsNoTracking()
                      join u in db.Users.AsNoTracking() on h.ActorId equals u.Id
                      where h.ArticleId == id
                      orderby h.Version descending
                      select new NewsHistoryItem(h.FromStatus.ToString(), h.ToStatus.ToString(), h.ActorId,
                          u.DisplayName, h.Version, h.Note, h.CreatedAt)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<DuplicateCandidate>?> FindDuplicatesAsync(Guid id, Guid actorId, CancellationToken ct)
    {
        var actor = await ActorAsync(actorId, ct);
        if (actor?.Role != UserRole.SuperAdmin) return null;
        var article = await db.NewsArticles.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (article is null) return null;
        var sourceUrls = await db.NewsArticleSources.Where(x => x.ArticleId == id).Select(x => x.Url).ToListAsync(ct);
        var shared = db.NewsArticleSources.Where(x => x.ArticleId != id && sourceUrls.Contains(x.Url)).Select(x => x.ArticleId);
        var sharedRows = await db.NewsArticles.AsNoTracking().Where(x => shared.Contains(x.Id) && x.Status != NewsStatus.Archived)
            .OrderByDescending(x => x.UpdatedAt).Take(50)
            .Select(x => new { x.Id, x.Title, x.Status }).ToListAsync(ct);
        var recentRows = await db.NewsArticles.AsNoTracking().Where(x => x.Id != id && x.Status != NewsStatus.Archived
            && x.CategoryId == article.CategoryId && x.CreatedAt >= clock.GetUtcNow().AddDays(-30))
            .OrderByDescending(x => x.UpdatedAt).Take(500)
            .Select(x => new { x.Id, x.Title, x.Status }).ToListAsync(ct);
        var sharedIds = sharedRows.Select(x => x.Id).ToHashSet();
        return sharedRows.Concat(recentRows).DistinctBy(x => x.Id)
            .Select(x => new DuplicateCandidate(x.Id, x.Title, x.Status.ToString(), Similarity(article.Title, x.Title), sharedIds.Contains(x.Id)))
            .Where(x => x.SharedSource || x.HeadlineSimilarity >= 0.6)
            .OrderByDescending(x => x.SharedSource).ThenByDescending(x => x.HeadlineSimilarity).Take(20).ToList();
    }

    private static double Similarity(string first, string second)
    {
        static HashSet<string> Tokens(string text) => Regex.Matches(text.Normalize(NormalizationForm.FormKC).ToUpperInvariant(),
            @"[\p{L}\p{M}\p{N}]+").Select(x => x.Value).ToHashSet(StringComparer.Ordinal);
        var left = Tokens(first);
        var right = Tokens(second);
        var union = left.Union(right).Count();
        return union == 0 ? 0 : Math.Round((double)left.Intersect(right).Count() / union, 3);
    }
}
