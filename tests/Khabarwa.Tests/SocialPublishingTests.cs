using System.Net;
using System.Security.Cryptography;
using Khabarwa.Application.Contracts.Social;
using Khabarwa.Domain.Entities;
using Khabarwa.Domain.Enums;
using Khabarwa.Infrastructure.Data;
using Khabarwa.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using SkiaSharp;
using Xunit;

namespace Khabarwa.Tests;
public sealed class SocialPublishingTests
{
    [Fact]
    public void Encryption_roundtrip_and_account_binding()
    {
        var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{["Social:EncryptionKey"]=Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))}).Build();
        var protector=new SocialTokenProtector(config);
        var id=Guid.NewGuid();
        var cipher=protector.Protect(id,"test-secret-token");
        Assert.DoesNotContain("test-secret-token",cipher);
        Assert.Equal("test-secret-token",protector.Unprotect(id,cipher));
        Assert.NotEqual(cipher,protector.Protect(id,"test-secret-token"));
        Assert.ThrowsAny<CryptographicException>(()=>protector.Unprotect(Guid.NewGuid(),cipher));
    }

    [Fact]
    public void Facebook_link_in_comment_caption_uses_teaser_hook_with_comment_cta()
    {
        var article = new NewsArticle
        {
            Title = "बिहारशरीफ सदर अस्पताल में विशेष अभ्यास",
            Summary = "सदर अस्पताल में प्रसव और नवजात की आपात देखभाल का प्रशिक्षण पूरा हुआ।"
        };

        var teaser = SocialPublishingService.BuildCaption(
            article, "Facebook", customCaption: null, "https://www.khabarwa.live/news/test", linkInComment: true);

        Assert.Contains("बिहारशरीफ सदर अस्पताल में विशेष अभ्यास", teaser);
        Assert.Contains("कमेंट में दिए गए लिंक पर जाएं", teaser);
        Assert.DoesNotContain(article.Summary, teaser);
        Assert.DoesNotContain("https://www.khabarwa.live/news/test", teaser);
    }

    [Fact]
    public async Task Queue_signal_coalesces_notifications_and_wakes_waiter()
    {
        var signal = new SocialDeliveryQueueSignal();
        signal.Notify();
        signal.Notify();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        await signal.WaitAsync(TimeSpan.FromSeconds(1), cts.Token);
    }

    [Fact]
    [Trait("Category","PostgreSql")]
    public async Task Published_articles_support_guarded_social_delivery()
    {
        var connection=Environment.GetEnvironmentVariable("KHABARWA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        var database=new NpgsqlConnectionStringBuilder(connection!){Database="social_"+Guid.NewGuid().ToString("N")};
        await using var db=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(database.ConnectionString).Options);
        var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{
            ["Social:EncryptionKey"]=Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            ["Social:GraphVersion"]="v27.0",["Social:PublicUiOrigin"]="https://news.example.test/",
            ["Social:PublicApiOrigin"]="https://api.example.test/"}).Build();
        try
        {
            await db.Database.MigrateAsync();
            Assert.False(db.Database.HasPendingModelChanges());
            var user=new User{Email="social@example.test",NormalizedEmail="SOCIAL@EXAMPLE.TEST",DisplayName="Editor",Role=UserRole.SuperAdmin};
            db.Users.Add(user);await db.SaveChangesAsync();
            var category=await db.NewsCategories.FirstAsync();
            using var bitmap=new SKBitmap(120,60);bitmap.Erase(SKColors.Blue);
            using var image=SKImage.FromBitmap(bitmap);using var encoded=image.Encode(SKEncodedImageFormat.Webp,82);
            var media=new MediaFile{OwnerId=user.Id,OriginalName="image.webp",AltText="Image",RightsNote="Owned",Content=encoded.ToArray(),Width=120,Height=60,CreatedAt=DateTimeOffset.UtcNow};
            db.MediaFiles.Add(media);await db.SaveChangesAsync();
            var article=new NewsArticle{AuthorId=user.Id,CategoryId=category.Id,Title="Test article",Slug="social-test",Summary="Summary",Content="Body",Fingerprint="social-test",Status=NewsStatus.Draft,CreatedAt=DateTimeOffset.UtcNow,UpdatedAt=DateTimeOffset.UtcNow,FeaturedMediaId=media.Id};
            db.NewsArticles.Add(article);await db.SaveChangesAsync();
            var handler=new MetaHandler();
            using var http=new HttpClient(handler){BaseAddress=new Uri("https://graph.facebook.com/")};
            var publicNews=new PublicNewsService(db,TimeProvider.System);
            var service=new SocialPublishingService(db,publicNews,new SocialTokenProtector(config),new MetaPublishingClient(http,config),config,TimeProvider.System);
            var fb=Assert.IsType<SocialAccountItem>(await service.AddAccountAsync(new("Facebook","123","Page","test-token"),default));
            var fbClassic=Assert.IsType<SocialAccountItem>(await service.AddAccountAsync(new("Facebook","321","ClassicPage","test-token"),default));
            var ig=Assert.IsType<SocialAccountItem>(await service.AddAccountAsync(new("Instagram","456","Account","test-token"),default));
            Assert.Null(await publicNews.SocialImageAsync(media.Id,default));
            Assert.Equal(SocialResult.Invalid,(await service.CreatePostAsync(user.Id,new(article.Id,fb.Id),default)).Result);
            article.Status=NewsStatus.Published;article.PublishedAt=DateTimeOffset.UtcNow;await db.SaveChangesAsync();
            var jpeg=await publicNews.SocialImageAsync(media.Id,default);
            Assert.NotNull(jpeg);Assert.Equal("image/jpeg",jpeg.ContentType);
            using var decoded=SKBitmap.Decode(jpeg.Bytes);Assert.Equal(1080,decoded.Width);Assert.Equal(1080,decoded.Height);
            var created=await service.CreatePostAsync(user.Id,new(article.Id,fb.Id),default);
            Assert.Equal(SocialResult.Success,created.Result);
            Assert.True(created.Post!.LinkInComment);
            Assert.Contains("कमेंट में दिए गए लिंक पर जाएं",created.Post.Caption);
            Assert.DoesNotContain(article.Summary,created.Post.Caption);
            Assert.Equal(SocialResult.Conflict,(await service.CreatePostAsync(user.Id,new(article.Id,fb.Id),default)).Result);
            var posted=await service.DeliverAsync(created.Post.Id,default);
            Assert.Equal("Published",posted.Post!.Status);
            Assert.Equal("123_99",posted.Post.ExternalPostId);
            Assert.Equal("123_99_1",posted.Post.CommentId);
            Assert.Contains("https://news.example.test/news/social-test",handler.LastCommentMessage);
            Assert.Equal(SocialResult.Conflict,(await service.DeliverAsync(created.Post.Id,default)).Result);
            var classicCreated=await service.CreatePostAsync(user.Id,new(article.Id,fbClassic.Id,LinkInComment:false),default);
            var classicPosted=await service.DeliverAsync(classicCreated.Post!.Id,default);
            Assert.Equal("Published",classicPosted.Post!.Status);
            Assert.Equal("321_99",classicPosted.Post.ExternalPostId);
            Assert.Equal("",classicPosted.Post.CommentId);
            var instagram=await service.CreatePostAsync(user.Id,new(article.Id,ig.Id),default);
            var container=await service.DeliverAsync(instagram.Post!.Id,default);
            Assert.Equal("ContainerReady",container.Post!.Status);
            var published=await service.DeliverAsync(instagram.Post.Id,default);
            Assert.Equal("Published",published.Post!.Status);
            Assert.Equal(6,handler.Calls);
            Assert.Equal(3,(await service.PostsAsync(1,default)).Total);
            Assert.Equal(1,(await service.PostsAsync(1,"social-test","Published",fb.Id,"newest",default)).Total);
            var allPublished=await service.PostsAsync(1,null,"Published",null,"oldest",default);
            Assert.Equal(3,allPublished.Total);
            Assert.All(allPublished.Items, item=>Assert.Equal("Published",item.Status));
            Assert.Equal(new[]{created.Post.Id,classicCreated.Post.Id,instagram.Post.Id}.OrderBy(id=>id),allPublished.Items.Select(item=>item.Id).OrderBy(id=>id));
            Assert.Equal(3,(await service.PostsAsync(1,null,null,null,"ready_first",default)).Total);
            var secondArticle=new NewsArticle{AuthorId=user.Id,CategoryId=category.Id,Title="Second queued post",Slug="social-queued-test",Summary="Summary 2",Content="Body 2",Fingerprint="social-queued-test",Status=NewsStatus.Published,PublishedAt=DateTimeOffset.UtcNow,CreatedAt=DateTimeOffset.UtcNow,UpdatedAt=DateTimeOffset.UtcNow,FeaturedMediaId=media.Id};
            db.NewsArticles.Add(secondArticle);await db.SaveChangesAsync();
            var queuedDraft=await service.CreatePostAsync(user.Id,new(secondArticle.Id,fb.Id),default);
            var enqueued=await service.EnqueueDeliveryAsync(new([queuedDraft.Post!.Id]),default);
            Assert.Equal(1,enqueued.Queued);
            Assert.Equal(SocialQueueStepOutcome.Processed,await service.ProcessNextQueuedAsync(default));
            Assert.Equal(SocialQueueStepOutcome.Idle,await service.ProcessNextQueuedAsync(default));
            Assert.Equal("Published",(await service.PostsAsync(1,"social-queued-test",null,fb.Id,null,default)).Items.Single().Status);
        }
        finally{await db.Database.EnsureDeletedAsync();}
    }
    private sealed class MetaHandler:HttpMessageHandler
    {
        public int Calls{get;private set;}
        public string LastCommentMessage{get;private set;}="";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {
            Calls++;
            Assert.Equal("Bearer",request.Headers.Authorization?.Scheme);
            Assert.Equal("test-token",request.Headers.Authorization?.Parameter);
            var body=request.Content is null?"":await request.Content.ReadAsStringAsync(ct);
            var path=request.RequestUri!.AbsolutePath;
            if(path=="/v27.0/123_99/comments")
                LastCommentMessage=System.Net.WebUtility.UrlDecode(body.Replace("message=","",StringComparison.Ordinal));
            var result=path switch{
                "/v27.0/123/photos"=>"{\"id\":\"photo_1\",\"post_id\":\"123_99\"}",
                "/v27.0/123_99/comments"=>"{\"id\":\"123_99_1\"}",
                "/v27.0/321/feed"=>"{\"id\":\"321_99\"}",
                "/v27.0/456/media"=>"{\"id\":\"789\"}",
                "/v27.0/789"=>"{\"status_code\":\"FINISHED\"}",
                "/v27.0/456/media_publish"=>"{\"id\":\"999\"}",
                _=>throw new InvalidOperationException(path)};
            return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(result)};
        }
    }
}
