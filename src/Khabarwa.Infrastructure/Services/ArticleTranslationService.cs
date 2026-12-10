using Khabarwa.Application.Contracts.News;
using Khabarwa.Application.Services;
using Khabarwa.Domain.Enums;
using Khabarwa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
namespace Khabarwa.Infrastructure.Services;
public sealed class ArticleTranslationService(AppDbContext db,IPublicNewsService news,TimeProvider clock):IArticleTranslationService
{
    public async Task<TranslationEditor?> GetAsync(Guid id,CancellationToken ct)
    {
        var a=await db.NewsArticles.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id&&x.Status==NewsStatus.Published,ct);
        if(a is null)return null;
        var en=a.EnglishTitle is not null&&a.EnglishSummary is not null&&a.EnglishContent is not null?new ArticleTranslation(a.EnglishTitle,a.EnglishSummary,a.EnglishContent):null;
        return new(a.Title,a.Summary,a.Content,en,a.Version,a.EnglishSourceVersion==a.Version);
    }
    private static bool Valid(string? value,int max)=>!string.IsNullOrWhiteSpace(value)&&value.Length<=max&&!value.Contains('\0');
    public async Task<TranslationResult> SaveAsync(Guid id,SaveTranslationRequest request,CancellationToken ct)
    {
        if(request.Version<1||request.Version==int.MaxValue||!Valid(request.Title,300)||!Valid(request.Summary,1200)||!Valid(request.Content,50000))return TranslationResult.Invalid;
        var a=await db.NewsArticles.SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(a is null)return TranslationResult.NotFound;
        if(a.Version!=request.Version)return TranslationResult.Conflict;
        if(a.Status!=NewsStatus.Published||await news.ArticleAsync(a.Slug,ct) is null)return TranslationResult.Invalid;
        a.EnglishTitle=request.Title.Trim();a.EnglishSummary=request.Summary.Trim();a.EnglishContent=request.Content.Trim();
        a.Version++;a.EnglishSourceVersion=a.Version;a.UpdatedAt=clock.GetUtcNow();
        try{await db.SaveChangesAsync(ct);return TranslationResult.Success;}
        catch(DbUpdateConcurrencyException){db.ChangeTracker.Clear();return TranslationResult.Conflict;}
    }
}
