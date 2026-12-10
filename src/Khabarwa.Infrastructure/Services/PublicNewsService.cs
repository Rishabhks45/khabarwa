using Khabarwa.Application.Contracts.News;
using Khabarwa.Application.Contracts.Media;
using Khabarwa.Application.Services;
using Khabarwa.Domain.Entities;
using Khabarwa.Domain.Enums;
using Khabarwa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Khabarwa.Infrastructure.Services;

public sealed class PublicNewsService(AppDbContext db, TimeProvider clock, MediaVariantCache? variants = null) : IPublicNewsService
{
    private IQueryable<NewsArticle> Published()
    {
        var states = db.States.Where(x => x.IsActive).Select(x => x.Id);
        var divisions = db.Divisions.Where(x => x.IsActive && states.Contains(x.StateId)).Select(x => x.Id);
        var districts = db.Districts.Where(x => x.IsActive && divisions.Contains(x.DivisionId)).Select(x => x.Id);
        var categories = db.NewsCategories.Where(x => x.IsActive).Select(x => x.Id);
        var now = clock.GetUtcNow();
        return db.NewsArticles.AsNoTracking().Where(x => x.Status == NewsStatus.Published && x.PublishedAt != null
            && x.PublishedAt <= now && categories.Contains(x.CategoryId)
            && (x.DistrictId == null || districts.Contains(x.DistrictId.Value))
            && (x.SubdivisionId == null || db.Subdivisions.Any(s=>s.Id==x.SubdivisionId && s.DistrictId==x.DistrictId && s.IsActive))
            && (x.BlockId == null || db.Blocks.Any(b=>b.Id==x.BlockId && b.SubdivisionId==x.SubdivisionId && b.IsActive))
            && !db.NewsArticleDistricts.Any(link => link.ArticleId == x.Id && !districts.Contains(link.DistrictId)));
    }
    private IQueryable<PublicNewsItem> Cards(IQueryable<NewsArticle> query) =>
        from article in query
        join category in db.NewsCategories on article.CategoryId equals category.Id
        join district in db.Districts on article.DistrictId equals (Guid?)district.Id into districtRows
        from district in districtRows.DefaultIfEmpty()
        join media in db.MediaFiles on article.FeaturedMediaId equals (Guid?)media.Id into mediaRows
        from media in mediaRows.DefaultIfEmpty()
        select new PublicNewsItem(article.Slug, article.Title, article.Summary, category.NameHindi, category.Slug,
            district == null ? null : district.NameHindi, district == null ? null : district.Slug,
            article.FeaturedMediaId, media == null ? null : media.AltText, article.PublishedAt!.Value,
            article.IsBreakingNews, article.IsFeatured);

    public Task<int> SitemapCountAsync(CancellationToken ct)=>Published().CountAsync(ct);
    public async Task<IReadOnlyList<SitemapArticle>> SitemapAsync(bool newsOnly,int offset,int limit,CancellationToken ct)
    {
        var query=Published();
        if(newsOnly){var cutoff=clock.GetUtcNow().AddDays(-2);query=query.Where(x=>x.PublishedAt>=cutoff);}
        return await query.OrderByDescending(x=>x.PublishedAt).ThenBy(x=>x.Id)
            .Skip(Math.Max(0,offset)).Take(Math.Clamp(limit,1,1000))
            .Select(x=>new SitemapArticle(x.Slug,x.Title,x.PublishedAt!.Value,x.UpdatedAt)).ToListAsync(ct);
    }
    public async Task<PublicHome> HomeAsync(CancellationToken ct)
    {
        var query=Published();
        var featured=await Cards(query.Where(x=>x.IsFeatured).OrderByDescending(x=>x.PublishedAt).ThenBy(x=>x.Id).Take(5)).ToListAsync(ct);
        var breaking=await Cards(query.Where(x=>x.IsBreakingNews).OrderByDescending(x=>x.PublishedAt).ThenBy(x=>x.Id).Take(8)).ToListAsync(ct);
        var latest=await Cards(query.OrderByDescending(x=>x.PublishedAt).ThenBy(x=>x.Id).Take(24)).ToListAsync(ct);
        return new PublicHome(featured,breaking,latest,(await TrendingCoreAsync(1,8,false,ct)).Items);
    }
    public async Task<PublicNewsPage> ListAsync(string? categorySlug,string? districtSlug,string? search,bool breaking,int page,int pageSize,CancellationToken ct)
    {
        page=Math.Clamp(page,1,100000); pageSize=Math.Clamp(pageSize,1,50);
        var query=Published();
        if(!string.IsNullOrWhiteSpace(categorySlug))
            query=query.Where(x=>db.NewsCategories.Any(c=>c.Id==x.CategoryId && c.Slug==categorySlug));
        if(!string.IsNullOrWhiteSpace(districtSlug))
            query=query.Where(x=>db.Districts.Any(d=>d.IsActive && d.Slug==districtSlug &&
                (d.Id==x.DistrictId || db.NewsArticleDistricts.Any(link=>link.ArticleId==x.Id && link.DistrictId==d.Id))));
        if(!string.IsNullOrWhiteSpace(search))
        {
            var term=search.Trim();
            if(term.Length>200)return new PublicNewsPage([],0,page,pageSize);
            query=query.Where(x=>x.Title.Contains(term)||x.Summary.Contains(term)||x.Tags.Contains(term));
        }
        if(breaking)query=query.Where(x=>x.IsBreakingNews);
        var total=await query.CountAsync(ct);
        if(total==0||(long)(page-1)*pageSize>=total)return new PublicNewsPage([],total,page,pageSize);
        var rows=await Cards(query.OrderByDescending(x=>x.PublishedAt).ThenBy(x=>x.Id).Skip((page-1)*pageSize).Take(pageSize)).ToListAsync(ct);
        return new PublicNewsPage(rows,total,page,pageSize);
    }
    public async Task<PublicNewsPage> LocalAsync(Guid id,bool block,int page,int pageSize,CancellationToken ct)
    {
        page=Math.Clamp(page,1,100000);pageSize=Math.Clamp(pageSize,1,50);
        var query=Published().Where(x=>block?x.BlockId==id:x.SubdivisionId==id);
        var total=await query.CountAsync(ct);
        if(total==0||(long)(page-1)*pageSize>=total)return new PublicNewsPage([],total,page,pageSize);
        var cards=await Cards(query.OrderByDescending(x=>x.PublishedAt).ThenBy(x=>x.Id).Skip((page-1)*pageSize).Take(pageSize)).ToListAsync(ct);
        return new PublicNewsPage(cards,total,page,pageSize);
    }
    public async Task<PublicNewsPage> StateAsync(string slug,int page,int pageSize,CancellationToken ct)
    {
        page=Math.Clamp(page,1,100000);pageSize=Math.Clamp(pageSize,1,50);
        var stateIds=db.States.Where(x=>x.IsActive && x.Slug==slug).Select(x=>x.Id);
        var divisionIds=db.Divisions.Where(x=>x.IsActive && stateIds.Contains(x.StateId)).Select(x=>x.Id);
        var districts=db.Districts.Where(x=>x.IsActive && divisionIds.Contains(x.DivisionId)).Select(x=>x.Id);
        var query=Published().Where(x=>(x.DistrictId.HasValue && districts.Contains(x.DistrictId.Value))
            || db.NewsArticleDistricts.Any(link=>link.ArticleId==x.Id && districts.Contains(link.DistrictId)));
        var total=await query.CountAsync(ct);
        if(total==0||(long)(page-1)*pageSize>=total)return new PublicNewsPage([],total,page,pageSize);
        var cards=await Cards(query.OrderByDescending(x=>x.PublishedAt).ThenBy(x=>x.Id).Skip((page-1)*pageSize).Take(pageSize)).ToListAsync(ct);
        return new PublicNewsPage(cards,total,page,pageSize);
    }

    public Task<PublicNewsPage> TrendingAsync(int page,int pageSize,CancellationToken ct)=>TrendingCoreAsync(page,pageSize,true,ct);
    private async Task<PublicNewsPage> TrendingCoreAsync(int page,int pageSize,bool count,CancellationToken ct)
    {
        page=Math.Clamp(page,1,100000);pageSize=Math.Clamp(pageSize,1,50);
        var day=DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(TimeSpan.FromMinutes(330)).DateTime);
        var first=day.AddDays(-6);
        var counts=from v in db.NewsDailyViews.AsNoTracking()
                   where v.Day>=first && v.Day<=day
                   group v by v.ArticleId into g
                   select new {ArticleId=g.Key,Views=g.Sum(x=>x.Views)};
        var ranked=from a in Published() join v in counts on a.Id equals v.ArticleId
                   where v.Views>0
                   select new {a.Id,a.Slug,a.PublishedAt,v.Views};
        var total=count?await ranked.CountAsync(ct):0;
        if(count&&total==0)return new PublicNewsPage([],0,page,pageSize);
        var slugs=await ranked.OrderByDescending(x=>x.Views).ThenByDescending(x=>x.PublishedAt)
            .ThenBy(x=>x.Id).Skip((page-1)*pageSize).Take(pageSize).Select(x=>x.Slug).ToListAsync(ct);
        if(slugs.Count==0)return new PublicNewsPage([],total,page,pageSize);
        var cards=await Cards(Published().Where(x=>slugs.Contains(x.Slug))).ToListAsync(ct);
        var bySlug=cards.ToDictionary(x=>x.Slug);
        return new PublicNewsPage(slugs.Where(bySlug.ContainsKey).Select(x=>bySlug[x]).ToList(),count?total:cards.Count,page,pageSize);
    }
    public async Task<bool> RecordViewAsync(string slug,CancellationToken ct)
    {
        var id=await Published().Where(x=>x.Slug==slug).Select(x=>(Guid?)x.Id).SingleOrDefaultAsync(ct);
        if(id is null)return false;
        var day=DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(TimeSpan.FromMinutes(330)).DateTime);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "NewsDailyViews" ("ArticleId","Day","Views") VALUES ({id.Value},{day},1)
            ON CONFLICT ("ArticleId","Day") DO UPDATE SET "Views"="NewsDailyViews"."Views"+1
            """,ct);
        return true;
    }

    public async Task<PublicArticle?> ArticleAsync(string slug,CancellationToken ct)
    {
        var query=Published().Where(x=>x.Slug==slug);
        var article=await query.SingleOrDefaultAsync(ct);
        if(article is null)return null;
        var card=await Cards(query).SingleOrDefaultAsync(ct);
        if(card is null)return null;
        var sources=await db.NewsArticleSources.AsNoTracking().Where(x=>x.ArticleId==article.Id)
            .OrderBy(x=>x.Url).Select(x=>new ArticleSourceInput(x.Name,x.Url)).ToListAsync(ct);
        var credit=await db.MediaFiles.Where(x=>x.Id==article.FeaturedMediaId).Select(x=>x.Credit).SingleOrDefaultAsync(ct);
        var related=await Cards(Published().Where(x=>x.Id!=article.Id && x.CategoryId==article.CategoryId)
            .OrderByDescending(x=>x.PublishedAt).ThenBy(x=>x.Id).Take(6)).ToListAsync(ct);
        var corrections=await db.ArticleCorrections.AsNoTracking().Where(x=>x.ArticleId==article.Id)
            .OrderByDescending(x=>x.CreatedAt).ThenBy(x=>x.Id).Select(x=>new PublicCorrection(x.Notice,x.CreatedAt)).ToListAsync(ct);
        var english=article.EnglishSourceVersion==article.Version && !string.IsNullOrWhiteSpace(article.EnglishTitle)
            && !string.IsNullOrWhiteSpace(article.EnglishSummary) && !string.IsNullOrWhiteSpace(article.EnglishContent)
            ?new ArticleTranslation(article.EnglishTitle,article.EnglishSummary,article.EnglishContent):null;
        return new PublicArticle(card,article.Content,article.SeoTitle,article.SeoDescription,article.EventAt,article.UpdatedAt,
            credit,article.Tags,sources,related,corrections,english);
    }
    public Task<MediaContent?> SocialImageAsync(Guid id,CancellationToken ct)=>VariantAsync(id,true,ct);
    public Task<MediaContent?> ThumbnailAsync(Guid id,CancellationToken ct)=>VariantAsync(id,false,ct);
    private async Task<MediaContent?> VariantAsync(Guid id,bool social,CancellationToken ct)
    {
        // Media rows are immutable: cropping creates a separate ID. Never cache visibility.
        if(variants?.Get(id,social) is { } cached)
        {
            var visible=await db.MediaFiles.AnyAsync(x=>x.Id==id&&Published().Any(a=>a.FeaturedMediaId==x.Id),ct);
            return visible?cached:null;
        }
        var original=await MediaAsync(id,ct);
        if(original is null)return null;
        var result=social?await MediaService.CreateSocialImageAsync(original,ct):await MediaService.CreateThumbnailAsync(original,ct);
        if(result is not null)variants?.Set(id,social,result);
        return result;
    }
    public Task<MediaContent?> MediaAsync(Guid id,CancellationToken ct)=>
        db.MediaFiles.AsNoTracking().Where(x=>x.Id==id && Published().Any(a=>a.FeaturedMediaId==x.Id))
            .Select(x=>new MediaContent(x.Content,x.ContentType)).SingleOrDefaultAsync(ct);
}
