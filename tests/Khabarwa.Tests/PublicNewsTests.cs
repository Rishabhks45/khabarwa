using Khabarwa.Domain.Entities;
using Khabarwa.Domain.Enums;
using Khabarwa.Infrastructure.Data;
using Khabarwa.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Khabarwa.Tests;

public sealed class PublicNewsTests
{
    [Fact]
    [Trait("Category","PostgreSql")]
    public async Task Public_queries_exclude_drafts_and_archived_articles()
    {
        var connection=Environment.GetEnvironmentVariable("KHABARWA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        var database=new NpgsqlConnectionStringBuilder(connection!){Database="public_"+Guid.NewGuid().ToString("N")};
        await using var db=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(database.ConnectionString).Options);
        try
        {
            await db.Database.MigrateAsync();
            Assert.False(db.Database.HasPendingModelChanges());
            var user=new User{Email="public@example.test",NormalizedEmail="PUBLIC@EXAMPLE.TEST",DisplayName="Writer",Role=UserRole.BackOfficeUser};
            db.Users.Add(user);await db.SaveChangesAsync();
            var category=await db.NewsCategories.FirstAsync();
            var district=await db.Districts.FirstAsync();
            var division=await db.Divisions.SingleAsync(x=>x.Id==district.DivisionId);
            var state=await db.States.SingleAsync(x=>x.Id==division.StateId);
            var subdivision=new Subdivision{DistrictId=district.Id,Name="Test subdivision",NameHindi="परीक्षण अनुमंडल",Slug="test-subdivision"};
            var block=new Block{SubdivisionId=subdivision.Id,Name="Test block",NameHindi="परीक्षण प्रखंड",Slug="test-block"};
            db.Subdivisions.Add(subdivision);db.Blocks.Add(block);await db.SaveChangesAsync();
            var now=DateTimeOffset.UtcNow;
            var article=new NewsArticle{AuthorId=user.Id,CategoryId=category.Id,DistrictId=district.Id,SubdivisionId=subdivision.Id,BlockId=block.Id,Title="Test article",Slug="public-test",Summary="Summary",Content="Content",Fingerprint="public-test",Status=NewsStatus.Draft,CreatedAt=now,UpdatedAt=now};
            db.NewsArticles.Add(article);await db.SaveChangesAsync();
            using var variants=new MediaVariantCache();
            var service=new PublicNewsService(db,TimeProvider.System,variants);
            Assert.Null(await service.ArticleAsync(article.Slug,default));
            Assert.Empty((await service.HomeAsync(default)).Latest);
            Assert.Empty((await service.ListAsync(null,null,null,false,2,20,default)).Items);
            article.Status=NewsStatus.Published;article.PublishedAt=now;
            await db.SaveChangesAsync();
            Assert.NotNull(await service.ArticleAsync(article.Slug,default));
            Assert.Single((await service.HomeAsync(default)).Latest);
            Assert.Equal(1,await service.SitemapCountAsync(default));
            Assert.Single(await service.SitemapAsync(true,0,1000,default));
            Assert.Single(await service.SitemapAsync(false,0,1000,default));
            Assert.Empty((await service.TrendingAsync(1,20,default)).Items);
            Assert.True(await service.RecordViewAsync(article.Slug,default));
            Assert.True(await service.RecordViewAsync(article.Slug,default));
            Assert.Equal(2L,await db.NewsDailyViews.Select(x=>x.Views).SingleAsync());
            Assert.Single((await service.TrendingAsync(1,20,default)).Items);
            Assert.Single((await service.StateAsync(state.Slug,1,20,default)).Items);
            Assert.Single((await service.LocalAsync(subdivision.Id,false,1,20,default)).Items);
            Assert.Single((await service.LocalAsync(block.Id,true,1,20,default)).Items);
            block.IsActive=false;await db.SaveChangesAsync();
            Assert.Empty((await service.LocalAsync(block.Id,true,1,20,default)).Items);
            Assert.Null(await service.ArticleAsync(article.Slug,default));
            block.IsActive=true;await db.SaveChangesAsync();
            Assert.Empty((await service.StateAsync("unknown-state",1,20,default)).Items);
            article.Status=NewsStatus.Archived;await db.SaveChangesAsync();
            Assert.False(await service.RecordViewAsync(article.Slug,default));
            Assert.Empty((await service.TrendingAsync(1,20,default)).Items);
            Assert.Equal(0,await service.SitemapCountAsync(default));
            Assert.Empty(await service.SitemapAsync(true,0,1000,default));
            Assert.Null(await service.ArticleAsync(article.Slug,default));
            Assert.Empty((await service.HomeAsync(default)).Latest);
        }
        finally{await db.Database.EnsureDeletedAsync();}
    }
}
