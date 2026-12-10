using Khabarwa.Domain.Entities;
using Khabarwa.Domain.Enums;
using Khabarwa.Infrastructure.Data;
using Khabarwa.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;

namespace Khabarwa.Tests;

public sealed class AnalyticsTests
{
    [Fact]
    [Trait("Category","PostgreSql")]
    public async Task Reports_reconcile_historical_views_and_use_ist_calendar_boundaries()
    {
        var connection=Environment.GetEnvironmentVariable("KHABARWA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        var database=new NpgsqlConnectionStringBuilder(connection!){Database="analytics_"+Guid.NewGuid().ToString("N")};
        await using var db=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(database.ConnectionString).Options);
        var now=DateTimeOffset.Parse("2026-12-10T19:00:00Z");
        var clock=new TestClock(now);
        var config=new ConfigurationBuilder().AddInMemoryCollection().Build();
        try
        {
            await db.Database.MigrateAsync();
            var user=new User{Email="analytics@example.test",NormalizedEmail="ANALYTICS@EXAMPLE.TEST",DisplayName="Editor",Role=UserRole.SuperAdmin};
            db.Users.Add(user);await db.SaveChangesAsync();
            var category=await db.NewsCategories.FirstAsync();
            var district=await db.Districts.FirstAsync();
            var second=await db.Districts.FirstAsync(x=>x.Id!=district.Id);
            var article=new NewsArticle{AuthorId=user.Id,CategoryId=category.Id,DistrictId=district.Id,Title="Archived story",Slug="archived-story",Fingerprint="archived-story",Status=NewsStatus.Archived,CreatedAt=now.AddDays(-10),PublishedAt=now.AddDays(-5),UpdatedAt=now};
            var other=new NewsArticle{AuthorId=user.Id,CategoryId=category.Id,Title="Other story",Slug="other-story",Fingerprint="other-story",Status=NewsStatus.Published,CreatedAt=now.AddDays(-4),PublishedAt=now.AddDays(-3),UpdatedAt=now};
            db.NewsArticles.AddRange(article,other);
            db.NewsArticleDistricts.Add(new NewsArticleDistrict{ArticleId=article.Id,DistrictId=second.Id});
            db.NewsApprovalHistory.Add(new NewsApprovalHistory{ArticleId=article.Id,ActorId=user.Id,FromStatus=NewsStatus.Approved,ToStatus=NewsStatus.Published,Version=2,CreatedAt=now.AddDays(-5)});
            var today=new DateOnly(2026,12,11);
            db.NewsDailyViews.AddRange(
                new NewsDailyView{ArticleId=article.Id,Day=today,Views=4},
                new NewsDailyView{ArticleId=article.Id,Day=today.AddDays(-6),Views=6},
                new NewsDailyView{ArticleId=article.Id,Day=today.AddDays(-7),Views=100},
                new NewsDailyView{ArticleId=other.Id,Day=today,Views=3},
                new NewsDailyView{ArticleId=other.Id,Day=today.AddDays(1),Views=200});
            await db.SaveChangesAsync();
            var service=new AnalyticsService(db,clock,new AdvertisementService(db,config,clock));
            var report=await service.ReportAsync(7,default);
            Assert.Equal(today,report.Through);
            Assert.Equal(today.AddDays(-6),report.From);
            Assert.Equal(7,report.Daily.Count);
            Assert.Equal(13L,report.Views);
            Assert.Equal(report.Views,report.Daily.Sum(x=>x.Views));
            Assert.Equal(5,report.Daily.Count(x=>x.Views==0));
            Assert.Equal(2,report.ViewedArticles);
            Assert.Equal(1,report.PublishedArticles);
            Assert.Equal(13L,Assert.Single(report.Categories).Views);
            Assert.Equal(13L,report.Districts.Sum(x=>x.Views));
            Assert.Equal(10L,report.Districts.Single(x=>x.Id==district.Id).Views);
            Assert.Equal(3L,report.Districts.Single(x=>x.Id==null).Views);
            Assert.DoesNotContain(report.Districts,x=>x.Id==second.Id);
            Assert.Equal("Archived",report.TopArticles[0].Status);
            Assert.Equal(10L,report.TopArticles[0].Views);
            Assert.Null(report.AdSenseRevenue);
            Assert.False(report.AdSenseConfigured);
            Assert.Equal(113L,(await service.ReportAsync(30,default)).Views);
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(()=>service.ReportAsync(365,default));
        }
        finally{await db.Database.EnsureDeletedAsync();}
    }
    private sealed class TestClock(DateTimeOffset value):TimeProvider
    {
        public override DateTimeOffset GetUtcNow()=>value;
    }
}
