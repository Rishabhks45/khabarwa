using Khabarwa.Application.Contracts.Media;
using Khabarwa.Application.Contracts.News;
using Khabarwa.Domain.Entities;
using Khabarwa.Domain.Enums;
using Khabarwa.Infrastructure.Data;
using Khabarwa.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SkiaSharp;
using Xunit;

namespace Khabarwa.Tests;

public sealed class MediaTests
{
    [Fact]
    [Trait("Category", "PostgreSql")]
    public async Task Media_is_decoded_private_and_can_be_attached_to_owned_draft()
    {
        var connection = Environment.GetEnvironmentVariable("KHABARWA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        var database = new NpgsqlConnectionStringBuilder(connection!) { Database = "media_" + Guid.NewGuid().ToString("N") };
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(database.ConnectionString).Options);
        try
        {
            await db.Database.MigrateAsync();
            Assert.False(db.Database.HasPendingModelChanges());
            var owner = new User { Email="media@example.test", NormalizedEmail="MEDIA@EXAMPLE.TEST", DisplayName="Owner", Role=UserRole.BackOfficeUser };
            var other = new User { Email="other@example.test", NormalizedEmail="OTHER@EXAMPLE.TEST", DisplayName="Other", Role=UserRole.BackOfficeUser };
            db.Users.AddRange(owner,other); await db.SaveChangesAsync();
            var service = new MediaService(db,TimeProvider.System);
            Assert.Null(await service.UploadAsync(owner.Id,new("bad.jpg","Alt","","Owned",[1,2,3]),default));
            using var bitmap = new SKBitmap(32,32);
            bitmap.Erase(SKColors.Blue);
            using var image=SKImage.FromBitmap(bitmap);
            using var png=image.Encode(SKEncodedImageFormat.Png,100);
            var item=Assert.IsType<MediaItem>(await service.UploadAsync(owner.Id,new("sample.png","Alt","Photographer","Owned",png.ToArray()),default));
            Assert.Equal("image/webp",item.ContentType);
            Assert.Equal(32,item.Width);
            Assert.Null(await service.GetContentAsync(item.Id,other.Id,false,default));
            Assert.NotNull(await service.GetContentAsync(item.Id,other.Id,true,default));
            Assert.Single((await service.ListAsync(owner.Id,false,null,1,20,default)).Items);
            Assert.Empty((await service.ListAsync(other.Id,false,null,1,20,default)).Items);
            var category=await db.NewsCategories.FirstAsync();
            var news=new NewsArticleService(db,TimeProvider.System);
            var request=new SaveArticleRequest("Media test","media-test","Summary","Content",category.Id,null,"","","",false,false,null,[], FeaturedMediaId:item.Id);
            Assert.Equal(ArticleResult.Invalid,(await news.SaveAsync(null,other.Id,false,request,default)).Result);
            var saved=await news.SaveAsync(null,owner.Id,false,request,default);
            Assert.Equal(ArticleResult.Success,saved.Result);
            Assert.Equal(item.Id,saved.Article!.Article.FeaturedMediaId);
            Assert.Equal(MediaDeleteResult.Referenced,await service.DeleteUnusedAsync(item.Id,owner.Id,false,default));
            Assert.Empty((await service.ListAsync(owner.Id,false,null,1,20,default,true)).Items);
            Assert.Null(await service.CropAsync(item.Id,other.Id,false,new(0,0,16,16),default));
            Assert.Null(await service.CropAsync(item.Id,owner.Id,false,new(30,30,16,16),default));
            var crop=Assert.IsType<MediaItem>(await service.CropAsync(item.Id,owner.Id,false,new(0,0,16,12),default));
            Assert.Equal(16,crop.Width);Assert.Equal(12,crop.Height);
            Assert.NotEqual(item.Id,crop.Id);
            Assert.Equal(32,(await service.ListAsync(owner.Id,false,null,1,20,default)).Items.Single(x=>x.Id==item.Id).Width);
            Assert.NotNull(await service.ThumbnailAsync(crop.Id,owner.Id,false,default));
            Assert.Null(await service.ThumbnailAsync(crop.Id,other.Id,false,default));
            Assert.Single((await service.ListAsync(owner.Id,false,null,1,20,default,true)).Items);
            Assert.Equal(MediaDeleteResult.Deleted,await service.DeleteUnusedAsync(crop.Id,owner.Id,false,default));
            Assert.Null(await service.GetContentAsync(crop.Id,owner.Id,false,default));
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
