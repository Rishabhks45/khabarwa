using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Khabarwa.Application.Contracts.Social;
using Khabarwa.Application.Services;
using Khabarwa.Domain.Entities;
using Khabarwa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Khabarwa.Infrastructure.Services;
public sealed class SocialPublishingService(AppDbContext db,IPublicNewsService publicNews,SocialTokenProtector tokens,
    MetaPublishingClient meta,IConfiguration configuration,TimeProvider clock) : ISocialPublishingService
{
    private static SocialAccountItem Item(SocialAccount a)=>new(a.Id,a.Platform,a.ExternalId,a.Name,a.IsActive,a.CreatedAt);
    private static SocialPostItem Post(SocialPost p,string platform)=>new(p.Id,p.ArticleId,p.AccountId,platform,p.Status,p.Caption,p.ArticleUrl,p.ImageUrl,p.ContainerId,p.ExternalPostId,p.ErrorCode,p.Attempts,p.UpdatedAt,p.PublishedAt);
    private static bool ValidToken(string token)=>!string.IsNullOrWhiteSpace(token)&&token.Length<=2048&&!token.Any(char.IsWhiteSpace)&&!token.Any(char.IsControl);
    private static Uri? Origin(string? value)=>Uri.TryCreate(value,UriKind.Absolute,out var u)&&u.Scheme=="https"&&u.UserInfo==""&&u.Query==""&&u.Fragment==""&&u.AbsolutePath=="/"?u:null;
    public async Task<IReadOnlyList<SocialAccountItem>> AccountsAsync(CancellationToken ct)=>
        await db.SocialAccounts.AsNoTracking().OrderBy(x=>x.Name).Select(x=>new SocialAccountItem(x.Id,x.Platform,x.ExternalId,x.Name,x.IsActive,x.CreatedAt)).Take(200).ToListAsync(ct);
    public async Task<SocialAccountItem?> AddAccountAsync(SocialAccountRequest request,CancellationToken ct)
    {
        if(request.Platform is not ("Facebook" or "Instagram")||!Regex.IsMatch(request.ExternalId,@"^[0-9]{1,64}$")||string.IsNullOrWhiteSpace(request.Name)||request.Name.Length>120||!ValidToken(request.AccessToken))return null;
        var a=new SocialAccount{Platform=request.Platform,ExternalId=request.ExternalId,Name=request.Name.Trim(),IsActive=true,CreatedAt=clock.GetUtcNow()};
        a.EncryptedToken=tokens.Protect(a.Id,request.AccessToken);
        db.SocialAccounts.Add(a);
        try{await db.SaveChangesAsync(ct);return Item(a);}
        catch(DbUpdateException ex)when(ex.InnerException is PostgresException{SqlState:PostgresErrorCodes.UniqueViolation}){db.ChangeTracker.Clear();return null;}
    }
    public async Task<bool> RotateTokenAsync(Guid id,string token,CancellationToken ct)
    {
        if(!ValidToken(token))return false;
        var encrypted=tokens.Protect(id,token);
        return await db.SocialAccounts.Where(x=>x.Id==id).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.EncryptedToken,encrypted).SetProperty(x=>x.IsActive,true),ct)==1;
    }
    public async Task<bool> DisableAccountAsync(Guid id,CancellationToken ct)=>
        await db.SocialAccounts.Where(x=>x.Id==id).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.IsActive,false),ct)==1;
    public async Task<SocialPostPage> PostsAsync(int page,CancellationToken ct)
    {
        page=Math.Clamp(page,1,100000);
        var query=from p in db.SocialPosts.AsNoTracking() join a in db.SocialAccounts.AsNoTracking() on p.AccountId equals a.Id select new{Post=p,a.Platform};
        var total=await query.CountAsync(ct);
        var rows=await query.OrderByDescending(x=>x.Post.UpdatedAt).ThenBy(x=>x.Post.Id).Skip((page-1)*20).Take(20).ToListAsync(ct);
        return new(rows.Select(x=>Post(x.Post,x.Platform)).ToList(),total,page,20);
    }
    public async Task<(SocialResult Result,SocialPostItem? Post)> CreatePostAsync(Guid actor,SocialPostRequest request,CancellationToken ct)
    {
        var account=await db.SocialAccounts.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==request.AccountId&&x.IsActive,ct);
        var article=await db.NewsArticles.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==request.ArticleId,ct);
        if(account is null||article is null)return(SocialResult.NotFound,null);
        var visible=await publicNews.ArticleAsync(article.Slug,ct);
        if(visible is null)return(SocialResult.Invalid,null);
        var ui=Origin(configuration["Social:PublicUiOrigin"]);
        var api=Origin(configuration["Social:PublicApiOrigin"]);
        if(ui is null|| (account.Platform=="Instagram"&&api is null))return(SocialResult.Unavailable,null);
        var url=new Uri(ui,"news/"+Uri.EscapeDataString(article.Slug)).AbsoluteUri;
        var image="";
        if(account.Platform=="Instagram")
        {
            if(visible.News.FeaturedMediaId is not Guid media)return(SocialResult.Invalid,null);
            image=new Uri(api!,$"api/v1/media/{media}/social.jpg").AbsoluteUri;
        }
        var text=string.IsNullOrWhiteSpace(request.Caption)?(string.IsNullOrWhiteSpace(article.SocialCaption)?article.Title+"\n"+article.Summary:article.SocialCaption):request.Caption.Trim();
        var caption=account.Platform=="Instagram"?text+"\n\n"+url:text;
        if(caption.Length>2200||url.Length>2048||image.Length>2048)return(SocialResult.Invalid,null);
        var now=clock.GetUtcNow();
        var row=new SocialPost{ArticleId=article.Id,AccountId=account.Id,CreatedBy=actor,Status="Ready",Caption=caption,ArticleUrl=url,ImageUrl=image,CreatedAt=now,UpdatedAt=now};
        db.SocialPosts.Add(row);
        try{await db.SaveChangesAsync(ct);return(SocialResult.Success,Post(row,account.Platform));}
        catch(DbUpdateException ex)when(ex.InnerException is PostgresException{SqlState:PostgresErrorCodes.UniqueViolation}){db.ChangeTracker.Clear();return(SocialResult.Conflict,null);}
    }
    public async Task<(SocialResult Result,SocialPostItem? Post)> DeliverAsync(Guid id,CancellationToken ct)
    {
        var row=await db.SocialPosts.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(row is null)return(SocialResult.NotFound,null);
        var account=await db.SocialAccounts.AsNoTracking().SingleAsync(x=>x.Id==row.AccountId,ct);
        if(!account.IsActive||!meta.Configured)return(SocialResult.Unavailable,null);
        if(row.Status is not ("Ready" or "ContainerReady"))return(SocialResult.Conflict,Post(row,account.Platform));
        var slug=await db.NewsArticles.Where(x=>x.Id==row.ArticleId).Select(x=>x.Slug).SingleAsync(ct);
        if(await publicNews.ArticleAsync(slug,ct) is null)return(SocialResult.Invalid,null);
        if(account.Platform=="Instagram"&&row.Status=="ContainerReady"&&!Regex.IsMatch(row.ContainerId,@"^[0-9]+$"))return(SocialResult.Invalid,null);
        var token=tokens.Unprotect(account.Id,account.EncryptedToken);
        var expected=row.Status;
        // Claim once before any remote mutation. A crashed worker remains Sending for reconciliation.
        var changed=await db.SocialPosts.Where(x=>x.Id==id&&x.Status==expected).ExecuteUpdateAsync(s=>s
            .SetProperty(x=>x.Status,"Sending").SetProperty(x=>x.Attempts,x=>x.Attempts+1).SetProperty(x=>x.UpdatedAt,clock.GetUtcNow()),ct);
        if(changed!=1)return(SocialResult.Conflict,null);
        row.Attempts++;row.Status="Unknown";row.ErrorCode="DELIVERY_UNCONFIRMED";
        try
        {
            if(account.Platform=="Instagram"&&expected=="Ready")
            {
                var result=await meta.ContainerAsync(account.ExternalId,token,row.Caption,row.ImageUrl,ct);
                if(result.Ok){row.ContainerId=result.Value;row.Status="ContainerReady";row.ErrorCode="";}
                else row.ErrorCode=result.ErrorCode;
            }
            else if(account.Platform=="Instagram")
            {
                var status=await meta.StatusAsync(row.ContainerId,token,ct);
                if(!status.Ok||status.Value!="FINISHED")
                {
                    row.Status=status.Ok&&status.Value is "ERROR" or "EXPIRED"?"Failed":"ContainerReady";
                    row.ErrorCode=status.Ok?status.Value:status.ErrorCode;
                }
                else Apply(await meta.InstagramAsync(account.ExternalId,token,row.ContainerId,ct));
            }
            else Apply(await meta.FacebookAsync(account.ExternalId,token,row.Caption,row.ArticleUrl,ct));
        }
        catch(Exception ex)when(ex is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException or IOException)
        {row.Status="Unknown";row.ErrorCode="DELIVERY_UNCONFIRMED";}
        row.UpdatedAt=clock.GetUtcNow();
        using var saveTimeout=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await db.SocialPosts.Where(x=>x.Id==id&&x.Status=="Sending").ExecuteUpdateAsync(s=>s
            .SetProperty(x=>x.Status,row.Status).SetProperty(x=>x.ContainerId,row.ContainerId)
            .SetProperty(x=>x.ExternalPostId,row.ExternalPostId).SetProperty(x=>x.ErrorCode,row.ErrorCode)
            .SetProperty(x=>x.UpdatedAt,row.UpdatedAt).SetProperty(x=>x.PublishedAt,row.PublishedAt),saveTimeout.Token);
        return(SocialResult.Success,Post(row,account.Platform));
        void Apply(MetaReply result)
        {
            if(result.Ok){row.Status="Published";row.ExternalPostId=result.Value;row.ErrorCode="";row.PublishedAt=clock.GetUtcNow();}
            else{row.Status="Unknown";row.ErrorCode=result.ErrorCode;}
        }
    }
}
