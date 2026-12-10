using Khabarwa.Application.Contracts.News;
using Khabarwa.Domain.Entities;
using Khabarwa.Domain.Enums;
using Khabarwa.Infrastructure.Data;
using Khabarwa.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Khabarwa.Tests;

public sealed class NewsCmsTests
{
    [Fact]
    [Trait("Category", "PostgreSql")]
    public async Task Draft_permissions_duplicate_detection_and_revision_history()
    {
        var connection = Environment.GetEnvironmentVariable("KHABARWA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        var database = new NpgsqlConnectionStringBuilder(connection!) { Database = "news_" + Guid.NewGuid().ToString("N") };
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(database.ConnectionString).Options);
        try
        {
            await db.Database.MigrateAsync();
            Assert.False(db.Database.HasPendingModelChanges());
            var author = new User { Email = "author@example.test", NormalizedEmail = "AUTHOR@EXAMPLE.TEST", DisplayName = "Author", Role = UserRole.BackOfficeUser };
            var other = new User { Email = "other@example.test", NormalizedEmail = "OTHER@EXAMPLE.TEST", DisplayName = "Other", Role = UserRole.BackOfficeUser };
            db.Users.AddRange(author, other);
            await db.SaveChangesAsync();
            var category = await db.NewsCategories.FirstAsync();
            var district = await db.Districts.FirstAsync();
            var second = await db.Districts.FirstAsync(x => x.Id != district.Id);
            var service = new NewsArticleService(db, TimeProvider.System);
            var input = new SaveArticleRequest("जिला समाचार परीक्षण", "district-test", "Test summary", "Test content",
                category.Id, district.Id, "", "", "", false, false, null,
                [new ArticleSourceInput("Test source", "https://example.test/news#section")]);
            input = input with { Tags = ["बिहार", "स्थानीय", "बिहार"], AdditionalDistrictIds = [second.Id] };
            var created = await service.SaveAsync(null, author.Id, false, input, default);
            Assert.Equal(ArticleResult.Success, created.Result);
            var article = Assert.IsType<ArticleDetail>(created.Article);
            Assert.Equal("Draft", article.Status);
            Assert.Equal(2, article.Article.Tags!.Count);
            Assert.Equal(second.Id, Assert.Single(article.Article.AdditionalDistrictIds!));
            var persisted = await service.GetAsync(article.Id, author.Id, false, default);
            Assert.Equal(second.Id, Assert.Single(persisted!.Article.AdditionalDistrictIds!));
            Assert.Equal(1, article.Article.Version);
            Assert.Equal("https://example.test/news", Assert.Single(article.Article.Sources).Url);
            Assert.Null(await service.GetAsync(article.Id, other.Id, false, default));
            Assert.NotNull(await service.GetAsync(article.Id, other.Id, true, default));
            Assert.Equal(ArticleResult.NotFound, (await service.SaveAsync(article.Id, other.Id, false, article.Article, default)).Result);
            Assert.Equal(ArticleResult.Conflict, (await service.SaveAsync(null, other.Id, false, input with { Slug = "another-slug" }, default)).Result);
            var updated = await service.SaveAsync(article.Id, author.Id, false, article.Article with { Content = "Updated text", AdditionalDistrictIds = [] }, default);
            Assert.Equal(ArticleResult.Success, updated.Result);
            Assert.Equal(2, updated.Article!.Article.Version);
            Assert.Empty((await service.GetAsync(article.Id, author.Id, false, default))!.Article.AdditionalDistrictIds!);
            Assert.Equal(ArticleResult.Conflict, (await service.SaveAsync(article.Id, author.Id, false, article.Article, default)).Result);
            Assert.Equal(2, (await service.RevisionsAsync(article.Id, author.Id, false, default))!.Count);
            Assert.Single((await service.ListAsync(author.Id, false, "जिला", "Draft", 1, 20, default)).Items);
            Assert.Empty((await service.ListAsync(other.Id, false, null, null, 1, 20, default)).Items);
            Assert.Equal(ArticleResult.Invalid, (await service.SaveAsync(null, author.Id, false,
                input with { Sources = [new ArticleSourceInput("Invalid", "javascript:alert(1)")] }, default)).Result);
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
