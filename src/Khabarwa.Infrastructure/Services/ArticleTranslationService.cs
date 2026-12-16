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
        return new(a.Title,a.Summary,a.Content,ArticleTranslationHelper.Read(a),a.Version,ArticleTranslationHelper.IsCurrent(a));
    }
    public async Task<TranslationResult> SaveAsync(Guid id,SaveTranslationRequest request,CancellationToken ct)
    {
        var translation=new ArticleTranslation(request.Title,request.Summary,request.Content);
        if(request.Version<1||request.Version==int.MaxValue||!ArticleTranslationHelper.IsValid(translation))return TranslationResult.Invalid;
        var a=await db.NewsArticles.SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(a is null)return TranslationResult.NotFound;
        if(a.Version!=request.Version)return TranslationResult.Conflict;
        if(a.Status!=NewsStatus.Published||await news.ArticleAsync(a.Slug,ct) is null)return TranslationResult.Invalid;
        a.Version++;
        ArticleTranslationHelper.Apply(a,translation);
        a.UpdatedAt=clock.GetUtcNow();
        try{await db.SaveChangesAsync(ct);return TranslationResult.Success;}
        catch(DbUpdateConcurrencyException){db.ChangeTracker.Clear();return TranslationResult.Conflict;}
    }
}
