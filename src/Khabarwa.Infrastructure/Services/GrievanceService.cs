using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using Khabarwa.Application.Contracts.Settings;
using Khabarwa.Application.Services;
using Khabarwa.Domain.Entities;
using Khabarwa.Domain.Enums;
using Khabarwa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Khabarwa.Infrastructure.Services;
public sealed class GrievanceService(AppDbContext db,ISiteSettingsService settings,IPublicNewsService news,IConfiguration config,TimeProvider clock):IGrievanceService
{
    private static string Hash(string reference)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(reference)));
    private static bool Text(string? value,int min,int max)=>value is not null&&value.Trim().Length>=min&&value.Length<=max&&!value.Contains('\0');
    public async Task<bool> EnabledAsync(CancellationToken ct)
    {
        if(!bool.TryParse(config["Grievances:Enabled"],out var enabled)||!enabled)return false;
        var site=await settings.PublicAsync(ct);
        return site.Profile.GrievanceEmail.Length>0&&site.PublishedPolicyKeys.Contains("privacy-policy")&&site.PublishedPolicyKeys.Contains("grievance-policy");
    }
    public async Task<(GrievanceResult Result,GrievanceReceipt? Receipt)> SubmitAsync(SubmitGrievanceRequest request,CancellationToken ct)
    {
        if(!await EnabledAsync(ct))return(GrievanceResult.Disabled,null);
        if(request.Kind is not ("Correction" or "Grievance")||!Text(request.Message,20,4000)||!Text(request.Email,3,254)
           ||!MailAddress.TryCreate(request.Email,out var email)||email.Address!=request.Email||request.Email.Any(char.IsControl)
           ||request.ArticleSlug?.Length>200)return(GrievanceResult.Invalid,null);
        Guid? articleId=null;
        if(!string.IsNullOrWhiteSpace(request.ArticleSlug))
        {
            if(await news.ArticleAsync(request.ArticleSlug,ct) is null)return(GrievanceResult.Invalid,null);
            articleId=await db.NewsArticles.Where(x=>x.Slug==request.ArticleSlug).Select(x=>(Guid?)x.Id).SingleOrDefaultAsync(ct);
            if(articleId is null)return(GrievanceResult.Invalid,null);
        }
        if(request.Kind=="Correction"&&articleId is null)return(GrievanceResult.Invalid,null);
        var reference="khb_"+Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var now=clock.GetUtcNow();
        var row=new Grievance{ArticleId=articleId,ReferenceHash=Hash(reference),Email=email.Address,Kind=request.Kind,
            Message=request.Message.Trim(),Status="Submitted",CreatedAt=now,UpdatedAt=now,Version=1};
        db.Grievances.Add(row);await db.SaveChangesAsync(ct);
        return(GrievanceResult.Success,new GrievanceReceipt(reference,row.Status,now));
    }
    public async Task<PublicGrievanceStatus?> TrackAsync(string reference,CancellationToken ct)
    {
        if(reference is null||reference.Length!=68||!reference.StartsWith("khb_",StringComparison.Ordinal)||!reference[4..].All(Uri.IsHexDigit))return null;
        var hash=Hash("khb_"+reference[4..].ToUpperInvariant());
        return await db.Grievances.AsNoTracking().Where(x=>x.ReferenceHash==hash)
            .Select(x=>new PublicGrievanceStatus(x.Status,x.CreatedAt,x.UpdatedAt)).SingleOrDefaultAsync(ct);
    }
    public async Task<GrievancePage> ListAsync(int page,string? status,CancellationToken ct)
    {
        page=Math.Clamp(page,1,100000);
        var query=from g in db.Grievances.AsNoTracking()
                  join a in db.NewsArticles.AsNoTracking() on g.ArticleId equals (Guid?)a.Id into articles
                  from a in articles.DefaultIfEmpty()
                  where status==null||g.Status==status
                  select new {Row=g,Title=a==null?null:a.Title};
        var total=await query.CountAsync(ct);
        var items=await query.OrderByDescending(x=>x.Row.CreatedAt).ThenBy(x=>x.Row.Id).Skip((page-1)*20).Take(20)
            .Select(x=>new GrievanceItem(x.Row.Id,x.Row.ArticleId,x.Title,x.Row.Email,x.Row.Kind,x.Row.Message,x.Row.Status,x.Row.Resolution,x.Row.CreatedAt,x.Row.UpdatedAt,x.Row.Version)).ToListAsync(ct);
        return new(items,total,page,20);
    }
    public async Task<IReadOnlyList<GrievanceEventItem>> HistoryAsync(Guid id,CancellationToken ct)=>
        await db.GrievanceEvents.AsNoTracking().Where(x=>x.GrievanceId==id).OrderBy(x=>x.CreatedAt).ThenBy(x=>x.Id)
            .Select(x=>new GrievanceEventItem(x.Status,x.Note,x.CreatedAt)).ToListAsync(ct);
    private Task<bool> AdminAsync(Guid actor,CancellationToken ct)=>db.Users.AnyAsync(x=>x.Id==actor&&x.IsActive&&x.Role==UserRole.SuperAdmin,ct);
    public async Task<GrievanceResult> ResolveAsync(Guid id,Guid actor,ResolveGrievanceRequest request,CancellationToken ct)
    {
        if(!await AdminAsync(actor,ct))return GrievanceResult.Forbidden;
        if(!Text(request.Note,1,2000)||request.Version<1||request.Version==int.MaxValue)return GrievanceResult.Invalid;
        var row=await db.Grievances.SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(row is null)return GrievanceResult.NotFound;
        if(row.Version!=request.Version)return GrievanceResult.Conflict;
        if(!((row.Status=="Submitted"&&request.Status=="InReview")||(row.Status=="InReview"&&request.Status is "Resolved" or "Rejected")))return GrievanceResult.Invalid;
        row.Status=request.Status;row.Resolution=request.Note.Trim();row.Version++;row.UpdatedAt=clock.GetUtcNow();
        db.GrievanceEvents.Add(new GrievanceEvent{GrievanceId=id,ActorId=actor,Status=row.Status,Note=row.Resolution,CreatedAt=row.UpdatedAt});
        return await SaveAsync(ct);
    }
    public async Task<GrievanceResult> CorrectAsync(Guid id,Guid actor,AddCorrectionRequest request,CancellationToken ct)
    {
        if(!await AdminAsync(actor,ct))return GrievanceResult.Forbidden;
        if(!Text(request.Notice,10,2000)||request.Version<1||request.Version==int.MaxValue)return GrievanceResult.Invalid;
        var article=await db.NewsArticles.SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(article is null)return GrievanceResult.NotFound;
        if(article.Version!=request.Version)return GrievanceResult.Conflict;
        if(article.Status!=NewsStatus.Published||await news.ArticleAsync(article.Slug,ct) is null)return GrievanceResult.Invalid;
        article.Version++;article.UpdatedAt=clock.GetUtcNow();
        db.ArticleCorrections.Add(new ArticleCorrection{ArticleId=id,ActorId=actor,Notice=request.Notice.Trim(),CreatedAt=article.UpdatedAt});
        return await SaveAsync(ct);
    }
    private async Task<GrievanceResult> SaveAsync(CancellationToken ct)
    {
        try{await db.SaveChangesAsync(ct);return GrievanceResult.Success;}
        catch(DbUpdateConcurrencyException){db.ChangeTracker.Clear();return GrievanceResult.Conflict;}
    }
}
