using Khabarwa.Application.Contracts.Settings;
using Khabarwa.Domain.Entities;
using Khabarwa.Domain.Enums;
using Khabarwa.Infrastructure.Data;
using Khabarwa.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;

namespace Khabarwa.Tests;
public sealed class GrievanceTests
{
    [Fact]
    [Trait("Category","PostgreSql")]
    public async Task Grievances_are_private_versioned_and_corrections_are_public_only_on_visible_articles()
    {
        var connection=Environment.GetEnvironmentVariable("KHABARWA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        var database=new NpgsqlConnectionStringBuilder(connection!){Database="grievance_"+Guid.NewGuid().ToString("N")};
        await using var db=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(database.ConnectionString).Options);
        var config=new ConfigurationBuilder().AddInMemoryCollection().Build();
        var clock=TimeProvider.System;
        try
        {
            await db.Database.MigrateAsync();
            Assert.False(db.Database.HasPendingModelChanges());
            var admin=new User{Email="admin@example.test",NormalizedEmail="ADMIN@EXAMPLE.TEST",DisplayName="Admin",Role=UserRole.SuperAdmin,IsActive=true};
            var staff=new User{Email="staff@example.test",NormalizedEmail="STAFF@EXAMPLE.TEST",DisplayName="Staff",Role=UserRole.BackOfficeUser,IsActive=true};
            db.Users.AddRange(admin,staff);await db.SaveChangesAsync();
            var category=await db.NewsCategories.FirstAsync();
            var now=clock.GetUtcNow();
            var article=new NewsArticle{AuthorId=staff.Id,CategoryId=category.Id,Title="Test story",Slug="grievance-story",Fingerprint="grievance-story",Content="Original article",Status=NewsStatus.Published,PublishedAt=now,CreatedAt=now,UpdatedAt=now};
            db.NewsArticles.Add(article);await db.SaveChangesAsync();
            var settings=new SiteSettingsService(db,clock);
            var news=new PublicNewsService(db,clock);
            var service=new GrievanceService(db,settings,news,config,clock);
            var request=new SubmitGrievanceRequest("reader@example.test","Correction","The article contains an incorrect detail.",article.Slug);
            Assert.Equal(GrievanceResult.Disabled,(await service.SubmitAsync(request,default)).Result);
            config["Grievances:Enabled"]="true";
            Assert.False(await service.EnabledAsync(default));
            Assert.Equal(SettingsResult.Success,(await settings.SaveProfileAsync(SiteProfile.Default with {GrievanceEmail="editor@example.test"},default)).Result);
            Assert.Equal(SettingsResult.Success,(await settings.SavePolicyAsync("privacy-policy",new("Privacy","Reviewed test policy",true,0),default)).Result);
            Assert.Equal(SettingsResult.Success,(await settings.SavePolicyAsync("grievance-policy",new("Grievance","Reviewed test policy",true,0),default)).Result);
            Assert.True(await service.EnabledAsync(default));
            Assert.Equal(GrievanceResult.Invalid,(await service.SubmitAsync(request with {ArticleSlug=null},default)).Result);
            var submitted=await service.SubmitAsync(request,default);
            Assert.Equal(GrievanceResult.Success,submitted.Result);
            var receipt=submitted.Receipt!;
            Assert.Equal(68,receipt.Reference.Length);
            var stored=await db.Grievances.SingleAsync();
            Assert.NotEqual(receipt.Reference,stored.ReferenceHash);
            Assert.Equal("Submitted",(await service.TrackAsync(receipt.Reference,default))!.Status);
            Assert.Null(await service.TrackAsync("khb_"+new string('0',64),default));
            Assert.Equal(GrievanceResult.Forbidden,await service.ResolveAsync(stored.Id,staff.Id,new("InReview","Review started",1),default));
            Assert.Equal(GrievanceResult.Invalid,await service.ResolveAsync(stored.Id,admin.Id,new("Resolved","Resolution",1),default));
            Assert.Equal(GrievanceResult.Success,await service.ResolveAsync(stored.Id,admin.Id,new("InReview","Review started",1),default));
            Assert.Equal(GrievanceResult.Conflict,await service.ResolveAsync(stored.Id,admin.Id,new("Resolved","Resolution",1),default));
            Assert.Equal(GrievanceResult.Success,await service.ResolveAsync(stored.Id,admin.Id,new("Resolved","Resolution",2),default));
            Assert.Equal("Resolved",(await service.TrackAsync(receipt.Reference,default))!.Status);
            Assert.Equal(2,(await service.HistoryAsync(stored.Id,default)).Count);
            Assert.Single((await service.ListAsync(1,"Resolved",default)).Items);
            Assert.Equal(GrievanceResult.Forbidden,await service.CorrectAsync(article.Id,staff.Id,new("Corrected detail.",1),default));
            Assert.Equal(GrievanceResult.Success,await service.CorrectAsync(article.Id,admin.Id,new("Corrected detail.",1),default));
            Assert.Equal(GrievanceResult.Conflict,await service.CorrectAsync(article.Id,admin.Id,new("Another correction.",1),default));
            var publicArticle=await news.ArticleAsync(article.Slug,default);
            Assert.Equal("Original article",publicArticle!.Content);
            Assert.Equal("Corrected detail.",Assert.Single(publicArticle.Corrections!).Notice);
            article.Status=NewsStatus.Archived;await db.SaveChangesAsync();
            Assert.Null(await news.ArticleAsync(article.Slug,default));
        }
        finally{await db.Database.EnsureDeletedAsync();}
    }
}
