using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Khabarwa.Application.Contracts.Social;
using Khabarwa.Application.Services;
using Khabarwa.Domain.Entities;
using Khabarwa.Domain.Enums;
using Khabarwa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Khabarwa.Infrastructure.Services;
public sealed class SocialPublishingService(AppDbContext db,IPublicNewsService publicNews,SocialTokenProtector tokens,
    MetaPublishingClient meta,IConfiguration configuration,TimeProvider clock,SocialDeliveryQueueSignal? queueSignal=null) : ISocialPublishingService
{
    private static SocialAccountItem Item(SocialAccount a)=>new(a.Id,a.Platform,a.ExternalId,a.Name,a.IsActive,a.CreatedAt);
    private static SocialPostItem Post(SocialPost p,string platform)=>new(p.Id,p.ArticleId,p.AccountId,platform,p.Status,p.Caption,p.ArticleUrl,p.ImageUrl,p.ContainerId,p.ExternalPostId,p.ErrorCode,p.Attempts,p.UpdatedAt,p.PublishedAt,p.LinkInComment,p.CommentId);
    private static bool ValidToken(string token)=>!string.IsNullOrWhiteSpace(token)&&token.Length<=2048&&!token.Any(char.IsWhiteSpace)&&!token.Any(char.IsControl);
    private static Uri? Origin(string? value)=>Uri.TryCreate(value,UriKind.Absolute,out var u)&&u.Scheme=="https"&&u.UserInfo==""&&u.Query==""&&u.Fragment==""&&u.AbsolutePath=="/"?u:null;
    internal static Uri? ResolveUiOrigin(IConfiguration configuration)=>Origin(configuration["Social:PublicUiOrigin"])??Origin(configuration["Seo:PublicOrigin"]);
    internal static Uri? ResolveApiOrigin(IConfiguration configuration)=>Origin(configuration["Social:PublicApiOrigin"]);
    internal const string FacebookCommentCta="👇 पूरी खबर और विस्तृत जानकारी के लिए कमेंट में दिए गए लिंक पर जाएं।";
    internal static string FormatLinkComment(string articleUrl)=>$"पूरी खबर पढ़ें:\n{articleUrl}";
    public static string BuildCaption(NewsArticle article,string platform,string? customCaption,string articleUrl,bool linkInComment)
    {
        if(platform=="Instagram")
        {
            var igBase=string.IsNullOrWhiteSpace(customCaption)
                ?(string.IsNullOrWhiteSpace(article.SocialCaption)?article.Title+"\n"+article.Summary:article.SocialCaption.Trim())
                :customCaption.Trim();
            return igBase+"\n\n"+articleUrl;
        }
        var hook=!string.IsNullOrWhiteSpace(customCaption)
            ?customCaption.Trim()
            :(!string.IsNullOrWhiteSpace(article.SocialCaption)
                ?article.SocialCaption.Trim()
                :(linkInComment?$"{article.Title.Trim()}…":$"{article.Title.Trim()}\n{article.Summary.Trim()}"));
        if(!linkInComment)return hook;
        if(hook.Contains("कमेंट",StringComparison.Ordinal)||hook.Contains("comment",StringComparison.OrdinalIgnoreCase))return hook;
        var withCta=$"{hook}\n\n{FacebookCommentCta}";
        return withCta.Length<=2200?withCta:hook;
    }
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
    public Task<SocialPostPage> PostsAsync(int page,CancellationToken ct)=>PostsAsync(page,null,null,null,null,ct);
    public async Task<SocialPostPage> PostsAsync(int page,string? search,string? status,Guid? accountId,string? sort,CancellationToken ct)
    {
        page=Math.Clamp(page,1,100000);
        var query=from p in db.SocialPosts.AsNoTracking()
                  join a in db.SocialAccounts.AsNoTracking() on p.AccountId equals a.Id
                  join n in db.NewsArticles.AsNoTracking() on p.ArticleId equals n.Id
                  select new{Post=p,a.Platform,AccountName=a.Name,ArticleTitle=n.Title,ArticleSlug=n.Slug};
        if(accountId is Guid acc && acc!=Guid.Empty)
            query=query.Where(x=>x.Post.AccountId==acc);
        var normalizedStatus=status?.Trim();
        if(!string.IsNullOrEmpty(normalizedStatus))
        {
            if(string.Equals(normalizedStatus,"NeedsAttention",StringComparison.OrdinalIgnoreCase))
                query=query.Where(x=>x.Post.Status=="Unknown"||x.Post.Status=="Sending"||x.Post.Status=="Failed");
            else
                query=query.Where(x=>x.Post.Status==normalizedStatus);
        }
        var term=search?.Trim();
        if(!string.IsNullOrEmpty(term))
        {
            var escaped=term.Replace("\\","\\\\").Replace("%","\\%").Replace("_","\\_");
            var pattern=$"%{escaped}%";
            query=query.Where(x=>
                EF.Functions.ILike(x.Post.Caption,pattern,"\\")
                ||EF.Functions.ILike(x.Post.ArticleUrl,pattern,"\\")
                ||EF.Functions.ILike(x.Post.ErrorCode,pattern,"\\")
                ||EF.Functions.ILike(x.AccountName,pattern,"\\")
                ||EF.Functions.ILike(x.ArticleTitle,pattern,"\\")
                ||EF.Functions.ILike(x.ArticleSlug,pattern,"\\"));
        }
        var ordered=sort?.Trim().ToLowerInvariant() switch
        {
            "oldest"=>query.OrderBy(x=>x.Post.UpdatedAt).ThenBy(x=>x.Post.Id),
            "ready_first"=>query.OrderBy(x=>x.Post.Status=="Sending"||x.Post.Status=="Queued"?0:x.Post.Status=="Ready"||x.Post.Status=="ContainerReady"?1:x.Post.Status=="Draft"?2:3)
                .ThenByDescending(x=>x.Post.UpdatedAt).ThenBy(x=>x.Post.Id),
            "errors_first"=>query.OrderBy(x=>x.Post.Status=="Unknown"||x.Post.Status=="Sending"||x.Post.Status=="Failed"||x.Post.ErrorCode!=""?0:1)
                .ThenByDescending(x=>x.Post.UpdatedAt).ThenBy(x=>x.Post.Id),
            "attempts_desc"=>query.OrderByDescending(x=>x.Post.Attempts).ThenByDescending(x=>x.Post.UpdatedAt).ThenBy(x=>x.Post.Id),
            "attempts_asc"=>query.OrderBy(x=>x.Post.Attempts).ThenByDescending(x=>x.Post.UpdatedAt).ThenBy(x=>x.Post.Id),
            "status"=>query.OrderBy(x=>x.Post.Status).ThenByDescending(x=>x.Post.UpdatedAt).ThenBy(x=>x.Post.Id),
            "status_desc"=>query.OrderByDescending(x=>x.Post.Status).ThenByDescending(x=>x.Post.UpdatedAt).ThenBy(x=>x.Post.Id),
            "destination"=>query.OrderBy(x=>x.AccountName).ThenByDescending(x=>x.Post.UpdatedAt).ThenBy(x=>x.Post.Id),
            "destination_desc"=>query.OrderByDescending(x=>x.AccountName).ThenByDescending(x=>x.Post.UpdatedAt).ThenBy(x=>x.Post.Id),
            "caption"=>query.OrderBy(x=>x.Post.Caption).ThenByDescending(x=>x.Post.UpdatedAt).ThenBy(x=>x.Post.Id),
            "caption_desc"=>query.OrderByDescending(x=>x.Post.Caption).ThenByDescending(x=>x.Post.UpdatedAt).ThenBy(x=>x.Post.Id),
            _=>query.OrderByDescending(x=>x.Post.UpdatedAt).ThenBy(x=>x.Post.Id)
        };
        var total=await query.CountAsync(ct);
        var publishedCount=await query.CountAsync(x=>x.Post.Status=="Published",ct);
        var needsAttentionCount=await query.CountAsync(x=>x.Post.Status=="Unknown"||x.Post.Status=="Sending"||x.Post.Status=="Failed",ct);
        var rows=await ordered.Skip((page-1)*20).Take(20).ToListAsync(ct);
        return new(rows.Select(x=>Post(x.Post,x.Platform)).ToList(),total,page,20,publishedCount,needsAttentionCount);
    }
    public async Task<(SocialResult Result,SocialPostItem? Post)> CreatePostAsync(Guid actor,SocialPostRequest request,CancellationToken ct)
    {
        var account=await db.SocialAccounts.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==request.AccountId&&x.IsActive,ct);
        var article=await db.NewsArticles.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==request.ArticleId,ct);
        if(account is null||article is null)return(SocialResult.NotFound,null);
        var visible=await publicNews.ArticleAsync(article.Slug,ct);
        if(visible is null)return(SocialResult.Invalid,null);
        var ui=ResolveUiOrigin(configuration);
        var api=ResolveApiOrigin(configuration);
        if(ui is null|| (account.Platform=="Instagram"&&api is null))return(SocialResult.Unavailable,null);
        var url=new Uri(ui,"news/"+Uri.EscapeDataString(article.Slug)).AbsoluteUri;
        var image="";
        if(account.Platform=="Instagram")
        {
            if(visible.News.FeaturedMediaId is not Guid media)return(SocialResult.Invalid,null);
            image=new Uri(api!,$"api/v1/media/{media}/social.jpg").AbsoluteUri;
        }
        else if(article.FeaturedMediaId is Guid fbMedia && api is not null)
        {
            image=new Uri(api,$"api/v1/media/{fbMedia}/social.jpg").AbsoluteUri;
        }
        var linkInComment=account.Platform=="Facebook"&&request.LinkInComment;
        var caption=BuildCaption(article,account.Platform,request.Caption,url,linkInComment);
        if(caption.Length>2200||url.Length>2048||image.Length>2048)return(SocialResult.Invalid,null);
        var now=clock.GetUtcNow();
        var row=new SocialPost{ArticleId=article.Id,AccountId=account.Id,CreatedBy=actor,Status="Ready",Caption=caption,ArticleUrl=url,ImageUrl=image,LinkInComment=linkInComment,CreatedAt=now,UpdatedAt=now};
        db.SocialPosts.Add(row);
        try{await db.SaveChangesAsync(ct);return(SocialResult.Success,Post(row,account.Platform));}
        catch(DbUpdateException ex)when(ex.InnerException is PostgresException{SqlState:PostgresErrorCodes.UniqueViolation}){db.ChangeTracker.Clear();return(SocialResult.Conflict,null);}
    }
    public async Task<(SocialResult Result,BulkSocialResult? Bulk)> PrepareAllAsync(Guid actor,BulkPrepareSocialRequest request,CancellationToken ct)
    {
        var account=await db.SocialAccounts.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==request.AccountId&&x.IsActive,ct);
        if(account is null)return(SocialResult.NotFound,null);
        var ui=ResolveUiOrigin(configuration);
        var api=ResolveApiOrigin(configuration);
        if(ui is null||(account.Platform=="Instagram"&&api is null))return(SocialResult.Unavailable,null);
        var limit=Math.Clamp(request.Limit,1,50);
        var articleIds=await db.NewsArticles.AsNoTracking()
            .Where(x=>x.Status==NewsStatus.Published&&x.PublishedAt!=null&&!db.SocialPosts.Any(p=>p.ArticleId==x.Id&&p.AccountId==account.Id))
            .OrderByDescending(x=>x.PublishedAt).ThenBy(x=>x.Id)
            .Take(limit).Select(x=>x.Id).ToListAsync(ct);
        var items=new List<BulkSocialItemResult>(articleIds.Count);
        foreach(var id in articleIds)
        {
            var (res,post)=await CreatePostAsync(actor,new(id,account.Id,null,request.LinkInComment),ct);
            items.Add(res==SocialResult.Success&&post is not null
                ?new(post.Id,id,post.Status,true)
                :new(Guid.Empty,id,"Skipped",false,res.ToString()));
        }
        var succeeded=items.Count(x=>x.Succeeded);
        return(SocialResult.Success,new(items.Count,succeeded,items.Count-succeeded,items));
    }
    public async Task<(SocialResult Result,BulkSocialResult? Bulk)> DeliverAllReadyAsync(BulkDeliverSocialRequest request,CancellationToken ct)
    {
        var limit=Math.Clamp(request.Limit,1,50);
        List<(Guid Id,Guid ArticleId)> targets;
        if(request.Ids is {Count:>0} ids)
        {
            var distinctIds=ids.Where(x=>x!=Guid.Empty).Distinct().Take(limit).ToList();
            targets=(await db.SocialPosts.AsNoTracking().Where(x=>distinctIds.Contains(x.Id))
                .Select(x=>new{x.Id,x.ArticleId}).ToListAsync(ct)).Select(x=>(x.Id,x.ArticleId)).ToList();
        }
        else
        {
            var query=from p in db.SocialPosts.AsNoTracking()
                      join a in db.SocialAccounts.AsNoTracking() on p.AccountId equals a.Id
                      where (p.Status=="Ready"||p.Status=="ContainerReady")&&a.IsActive
                      select new{p.Id,p.ArticleId,p.UpdatedAt,a.Platform};
            if(!string.IsNullOrWhiteSpace(request.Platform))
                query=query.Where(x=>x.Platform==request.Platform);
            targets=(await query.OrderBy(x=>x.UpdatedAt).ThenBy(x=>x.Id).Take(limit)
                .Select(x=>new{x.Id,x.ArticleId}).ToListAsync(ct)).Select(x=>(x.Id,x.ArticleId)).ToList();
        }
        var items=new List<BulkSocialItemResult>(targets.Count);
        foreach(var target in targets)
        {
            var (res,post)=await DeliverAsync(target.Id,ct);
            var ok=res==SocialResult.Success&&post is not null&&post.Status is "Published" or "ContainerReady";
            items.Add(new(target.Id,target.ArticleId,post?.Status??res.ToString(),ok,ok?null:(string.IsNullOrEmpty(post?.ErrorCode)?res.ToString():post!.ErrorCode)));
        }
        var succeeded=items.Count(x=>x.Succeeded);
        return(SocialResult.Success,new(items.Count,succeeded,items.Count-succeeded,items));
    }
    public async Task<(SocialResult Result,SocialPostItem? Post)> DeliverAsync(Guid id,CancellationToken ct)
    {
        var row=await db.SocialPosts.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id,ct);
        if(row is null)return(SocialResult.NotFound,null);
        var account=await db.SocialAccounts.AsNoTracking().SingleAsync(x=>x.Id==row.AccountId,ct);
        if(!account.IsActive||!meta.Configured)return(SocialResult.Unavailable,null);
        if(row.Status is not ("Ready" or "ContainerReady" or "Queued"))return(SocialResult.Conflict,Post(row,account.Platform));
        var slug=await db.NewsArticles.Where(x=>x.Id==row.ArticleId).Select(x=>x.Slug).SingleAsync(ct);
        if(await publicNews.ArticleAsync(slug,ct) is null)return(SocialResult.Invalid,null);
        var hasInstagramContainer=!string.IsNullOrEmpty(row.ContainerId);
        if(account.Platform=="Instagram"&&(row.Status=="ContainerReady"||(row.Status=="Queued"&&hasInstagramContainer))&&!Regex.IsMatch(row.ContainerId,@"^[0-9]+$"))return(SocialResult.Invalid,null);
        var token=tokens.Unprotect(account.Id,account.EncryptedToken);
        var expected=row.Status;
        // Claim once before any remote mutation. A crashed worker remains Sending for reconciliation.
        var changed=await db.SocialPosts.Where(x=>x.Id==id&&x.Status==expected).ExecuteUpdateAsync(s=>s
            .SetProperty(x=>x.Status,"Sending").SetProperty(x=>x.Attempts,x=>x.Attempts+1).SetProperty(x=>x.UpdatedAt,clock.GetUtcNow()),ct);
        if(changed!=1)return(SocialResult.Conflict,null);
        row.Attempts++;row.Status="Unknown";row.ErrorCode="DELIVERY_UNCONFIRMED";
        try
        {
            if(account.Platform=="Instagram"&&(expected=="Ready"||(expected=="Queued"&&!hasInstagramContainer)))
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
            else if(!row.LinkInComment)
            {
                Apply(await meta.FacebookAsync(account.ExternalId,token,row.Caption,row.ArticleUrl,ct));
            }
            else
            {
                var fbReply=!string.IsNullOrWhiteSpace(row.ImageUrl)
                    ?await meta.FacebookPhotoAsync(account.ExternalId,token,row.Caption,row.ImageUrl,ct)
                    :await meta.FacebookTextAsync(account.ExternalId,token,row.Caption,ct);
                Apply(fbReply);
                if(fbReply.Ok&&!string.IsNullOrWhiteSpace(row.ArticleUrl))
                {
                    try
                    {
                        var commentReply=await meta.FacebookCommentAsync(fbReply.Value,token,FormatLinkComment(row.ArticleUrl),ct);
                        if(commentReply.Ok)row.CommentId=commentReply.Value;
                        else row.ErrorCode=$"COMMENT_{commentReply.ErrorCode}";
                    }
                    catch(Exception ex)when(ex is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException or IOException)
                    {
                        row.ErrorCode="COMMENT_DELIVERY_UNCONFIRMED";
                    }
                }
            }
        }
        catch(Exception ex)when(ex is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException or IOException)
        {row.Status="Unknown";row.ErrorCode="DELIVERY_UNCONFIRMED";}
        row.UpdatedAt=clock.GetUtcNow();
        using var saveTimeout=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await db.SocialPosts.Where(x=>x.Id==id&&x.Status=="Sending").ExecuteUpdateAsync(s=>s
            .SetProperty(x=>x.Status,row.Status).SetProperty(x=>x.ContainerId,row.ContainerId)
            .SetProperty(x=>x.ExternalPostId,row.ExternalPostId).SetProperty(x=>x.CommentId,row.CommentId)
            .SetProperty(x=>x.ErrorCode,row.ErrorCode).SetProperty(x=>x.UpdatedAt,row.UpdatedAt)
            .SetProperty(x=>x.PublishedAt,row.PublishedAt),saveTimeout.Token);
        return(SocialResult.Success,Post(row,account.Platform));
        void Apply(MetaReply result)
        {
            if(result.Ok){row.Status="Published";row.ExternalPostId=result.Value;row.ErrorCode="";row.PublishedAt=clock.GetUtcNow();}
            else{row.Status="Unknown";row.ErrorCode=result.ErrorCode;}
        }
    }
    public async Task<QueueSocialResult> EnqueueDeliveryAsync(BulkDeliverSocialRequest request,CancellationToken ct)
    {
        var limit=Math.Clamp(request.Limit,1,50);
        List<Guid> targetIds;
        if(request.Ids is {Count:>0} ids)
        {
            var distinctIds=ids.Where(x=>x!=Guid.Empty).Distinct().Take(limit).ToList();
            targetIds=await (from p in db.SocialPosts.AsNoTracking()
                             join a in db.SocialAccounts.AsNoTracking() on p.AccountId equals a.Id
                             where distinctIds.Contains(p.Id)&&(p.Status=="Ready"||p.Status=="ContainerReady")&&a.IsActive
                             select p.Id).ToListAsync(ct);
        }
        else
        {
            var query=from p in db.SocialPosts.AsNoTracking()
                      join a in db.SocialAccounts.AsNoTracking() on p.AccountId equals a.Id
                      where (p.Status=="Ready"||p.Status=="ContainerReady")&&a.IsActive
                      select new{p.Id,p.UpdatedAt,a.Platform};
            if(!string.IsNullOrWhiteSpace(request.Platform))
                query=query.Where(x=>x.Platform==request.Platform);
            targetIds=await query.OrderBy(x=>x.UpdatedAt).ThenBy(x=>x.Id).Take(limit).Select(x=>x.Id).ToListAsync(ct);
        }
        var now=clock.GetUtcNow();
        var queued=targetIds.Count==0
            ?0
            :await db.SocialPosts.Where(x=>targetIds.Contains(x.Id)&&(x.Status=="Ready"||x.Status=="ContainerReady"))
                .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,"Queued").SetProperty(x=>x.ErrorCode,"").SetProperty(x=>x.UpdatedAt,now),ct);
        if(queued>0)queueSignal?.Notify();
        var active=await db.SocialPosts.CountAsync(x=>x.Status=="Queued"||x.Status=="Sending",ct);
        return new(queued,0,active);
    }
    public async Task<QueueSocialResult> CancelQueuedAsync(CancellationToken ct)
    {
        var now=clock.GetUtcNow();
        var revertedReady=await db.SocialPosts.Where(x=>x.Status=="Queued"&&x.ContainerId=="")
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,"Ready").SetProperty(x=>x.UpdatedAt,now),ct);
        var revertedContainers=await db.SocialPosts.Where(x=>x.Status=="Queued"&&x.ContainerId!="")
            .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,"ContainerReady").SetProperty(x=>x.UpdatedAt,now),ct);
        var active=await db.SocialPosts.CountAsync(x=>x.Status=="Queued"||x.Status=="Sending",ct);
        return new(0,revertedReady+revertedContainers,active);
    }
    public async Task<SocialQueueStepOutcome> ProcessNextQueuedAsync(CancellationToken ct)
    {
        var next=await db.SocialPosts.AsNoTracking()
            .Where(x=>x.Status=="Queued")
            .OrderBy(x=>x.UpdatedAt).ThenBy(x=>x.Id)
            .Select(x=>new{x.Id,x.AccountId,x.ContainerId})
            .FirstOrDefaultAsync(ct);
        if(next is null)return SocialQueueStepOutcome.Idle;
        var (res,post)=await DeliverAsync(next.Id,ct);
        if(res==SocialResult.Conflict)return SocialQueueStepOutcome.Processed;
        if(res==SocialResult.Unavailable||(post is not null&&post.ErrorCode is "META_190" or "META_200" or "META_368" or "META_4" or "META_17" or "META_32" or "META_613" or "HTTP_429"))
        {
            var now=clock.GetUtcNow();
            await db.SocialPosts.Where(x=>x.AccountId==next.AccountId&&x.Status=="Queued"&&x.ContainerId=="")
                .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,"Ready").SetProperty(x=>x.UpdatedAt,now),ct);
            await db.SocialPosts.Where(x=>x.AccountId==next.AccountId&&x.Status=="Queued"&&x.ContainerId!="")
                .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,"ContainerReady").SetProperty(x=>x.UpdatedAt,now),ct);
            if(res==SocialResult.Unavailable)
                await db.SocialPosts.Where(x=>x.Id==next.Id&&x.Status=="Queued")
                    .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,string.IsNullOrEmpty(next.ContainerId)?"Ready":"ContainerReady").SetProperty(x=>x.UpdatedAt,now),ct);
            return SocialQueueStepOutcome.PausedOnAccountError;
        }
        if(res is SocialResult.Invalid or SocialResult.NotFound)
        {
            await db.SocialPosts.Where(x=>x.Id==next.Id&&x.Status=="Queued")
                .ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Status,"Failed").SetProperty(x=>x.ErrorCode,res.ToString()).SetProperty(x=>x.UpdatedAt,clock.GetUtcNow()),ct);
        }
        return SocialQueueStepOutcome.Processed;
    }
}
