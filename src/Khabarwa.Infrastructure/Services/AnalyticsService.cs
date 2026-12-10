using Khabarwa.Application.Contracts.Analytics;
using Khabarwa.Application.Services;
using Khabarwa.Domain.Enums;
using Khabarwa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Khabarwa.Infrastructure.Services;

public sealed class AnalyticsService(AppDbContext db,TimeProvider clock,IAdvertisementService ads):IAnalyticsService
{
    private static readonly TimeSpan Ist=TimeSpan.FromMinutes(330);
    public async Task<AnalyticsReport> ReportAsync(int days,CancellationToken ct)
    {
        if(days is not (7 or 30 or 90))throw new ArgumentOutOfRangeException(nameof(days));
        var now=clock.GetUtcNow();
        var through=DateOnly.FromDateTime(now.ToOffset(Ist).DateTime);
        var from=through.AddDays(1-days);
        var start=new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue),Ist).ToUniversalTime();
        // A consistent snapshot across the report, with all timestamps bounded at generation time.
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead,ct);
        var daily=db.NewsDailyViews.AsNoTracking().Where(x=>x.Day>=from&&x.Day<=through);
        var perDay=await daily.GroupBy(x=>x.Day).Select(g=>new {Day=g.Key,Views=g.Sum(x=>x.Views)}).ToDictionaryAsync(x=>x.Day,x=>x.Views,ct);
        var series=Enumerable.Range(0,days).Select(i=>from.AddDays(i)).Select(day=>new DailyViews(day,perDay.GetValueOrDefault(day))).ToList();
        var byArticle=from v in daily group v by v.ArticleId into g select new {Id=g.Key,Views=g.Sum(x=>x.Views)};
        var viewed=from v in byArticle join a in db.NewsArticles.AsNoTracking() on v.Id equals a.Id
                   where v.Views>0 select new {a.Id,a.Title,a.Slug,a.Status,a.CategoryId,a.DistrictId,v.Views};
        var viewedCount=await viewed.CountAsync(ct);
        var top=await viewed.OrderByDescending(x=>x.Views).ThenBy(x=>x.Id).Take(20).ToListAsync(ct);
        var categoryRows=await (from v in viewed join c in db.NewsCategories.AsNoTracking() on v.CategoryId equals c.Id
                                group v by new {c.Id,c.NameHindi} into g
                                select new {g.Key.Id,g.Key.NameHindi,Views=g.Sum(x=>x.Views),Articles=g.Count()})
                                .OrderByDescending(x=>x.Views).ThenBy(x=>x.Id).ToListAsync(ct);
        var districtRows=await (from v in viewed join d in db.Districts.AsNoTracking() on v.DistrictId equals (Guid?)d.Id into matches
                                from d in matches.DefaultIfEmpty()
                                group v by new {v.DistrictId,Name=d==null?"Unassigned":d.NameHindi} into g
                                select new {g.Key.DistrictId,g.Key.Name,Views=g.Sum(x=>x.Views),Articles=g.Count()})
                                .OrderByDescending(x=>x.Views).ThenBy(x=>x.DistrictId).ToListAsync(ct);
        var published=await db.NewsApprovalHistory.AsNoTracking().Where(x=>x.ToStatus==NewsStatus.Published&&x.CreatedAt>=start&&x.CreatedAt<=now)
            .Select(x=>x.ArticleId).Distinct().CountAsync(ct);
        var ai=await db.IngestionReceipts.AsNoTracking().CountAsync(x=>x.CreatedAt>=start&&x.CreatedAt<=now,ct);
        var ingestion=db.IngestionLogs.AsNoTracking().Where(x=>x.CreatedAt>=start&&x.CreatedAt<=now);
        var successes=await ingestion.CountAsync(x=>x.StatusCode>=200&&x.StatusCode<300,ct);
        var failures=await ingestion.CountAsync(x=>x.StatusCode>=400,ct);
        var social=await db.SocialPosts.AsNoTracking().CountAsync(x=>x.PublishedAt>=start&&x.PublishedAt<=now,ct);
        var settings=ads.Settings();
        await tx.CommitAsync(ct);
        return new AnalyticsReport(from,through,series.Sum(x=>x.Views),viewedCount,published,ai,successes,failures,social,series,
            categoryRows.Select(x=>new GroupViews(x.Id,x.NameHindi,x.Views,x.Articles)).ToList(),
            districtRows.Select(x=>new GroupViews(x.DistrictId,x.Name,x.Views,x.Articles)).ToList(),
            top.Select(x=>new TopArticle(x.Id,x.Title,x.Slug,x.Status.ToString(),x.Views)).ToList(),
            settings.AdSenseConfigured,settings.AdSenseEnabled,null);
    }
}
