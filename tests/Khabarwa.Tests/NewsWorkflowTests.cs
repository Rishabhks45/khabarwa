using Khabarwa.Application.Contracts.News;
using Khabarwa.Domain.Entities;
using Khabarwa.Domain.Enums;
using Khabarwa.Infrastructure.Data;
using Khabarwa.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Khabarwa.Tests;

public sealed class NewsWorkflowTests
{
    [Fact]
    [Trait("Category", "PostgreSql")]
    public async Task Workflow_enforces_roles_versions_source_requirements_and_history()
    {
        var connection = Environment.GetEnvironmentVariable("KHABARWA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        var database = new NpgsqlConnectionStringBuilder(connection!) { Database = "workflow_" + Guid.NewGuid().ToString("N") };
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(database.ConnectionString).Options);
        try
        {
            await db.Database.MigrateAsync();
            Assert.False(db.Database.HasPendingModelChanges());
            var owner = new User { Email="writer@example.test", NormalizedEmail="WRITER@EXAMPLE.TEST", DisplayName="Writer", Role=UserRole.BackOfficeUser };
            var other = new User { Email="other@example.test", NormalizedEmail="OTHER@EXAMPLE.TEST", DisplayName="Other", Role=UserRole.BackOfficeUser };
            var admin = new User { Email="editor@example.test", NormalizedEmail="EDITOR@EXAMPLE.TEST", DisplayName="Editor", Role=UserRole.SuperAdmin };
            db.Users.AddRange(owner, other, admin);
            await db.SaveChangesAsync();
            var category = await db.NewsCategories.FirstAsync();
            var news = new NewsArticleService(db, TimeProvider.System);
            var workflow = new NewsWorkflowService(db, TimeProvider.System);
            var draftRequest = new SaveArticleRequest("पटना में नई सड़क का निर्माण", "patna-road", "Summary", "Content",
                category.Id, null, "", "", "", false, false, null, []);
            var draft = await news.SaveAsync(null, owner.Id, false, draftRequest, default);
            Assert.Equal(ArticleResult.Success, draft.Result);
            var id = draft.Article!.Id;
            var version = draft.Article.Article.Version;
            Assert.Equal(WorkflowResult.Invalid, (await workflow.TransitionAsync(id, owner.Id, NewsAction.Submit, new(version), default)).Result);
            var revised = await news.SaveAsync(id, owner.Id, false, draft.Article.Article with
            {
                Sources = [new ArticleSourceInput("Official", "https://example.test/news")]
            }, default);
            Assert.Equal(ArticleResult.Success, revised.Result);
            version = revised.Article!.Article.Version;
            var related = await news.SaveAsync(null, other.Id, false, draftRequest with
            {
                Title = "पटना में नई सड़क का निर्माण शुरू", Slug = "patna-road-update",
                Sources = [new ArticleSourceInput("Official", "https://example.test/news")]
            }, default);
            Assert.Equal(ArticleResult.Success, related.Result);
            Assert.Null(await workflow.FindDuplicatesAsync(id, owner.Id, default));
            Assert.Contains((await workflow.FindDuplicatesAsync(id, admin.Id, default))!, x => x.Id == related.Article!.Id && x.SharedSource);
            Assert.Equal(WorkflowResult.NotFound, (await workflow.TransitionAsync(id, other.Id, NewsAction.Submit, new(version), default)).Result);
            Assert.Equal(WorkflowResult.Forbidden, (await workflow.TransitionAsync(id, owner.Id, NewsAction.Publish, new(version), default)).Result);
            Assert.Equal(WorkflowResult.InvalidState, (await workflow.TransitionAsync(id, admin.Id, NewsAction.Publish, new(version), default)).Result);
            var submitted = await workflow.TransitionAsync(id, owner.Id, NewsAction.Submit, new(version), default);
            Assert.Equal("PendingApproval", submitted.Article!.Status);
            Assert.Equal(WorkflowResult.Conflict, (await workflow.TransitionAsync(id, admin.Id, NewsAction.Approve, new(version), default)).Result);
            version = submitted.Article.Version;
            var reviewing = await workflow.TransitionAsync(id, admin.Id, NewsAction.Review, new(version), default);
            Assert.Equal("UnderReview", reviewing.Article!.Status);
            version = reviewing.Article.Version;
            Assert.Equal(WorkflowResult.Invalid, (await workflow.TransitionAsync(id, admin.Id, NewsAction.Reject, new(version), default)).Result);
            var rejected = await workflow.TransitionAsync(id, admin.Id, NewsAction.Reject, new(version, "Verify source"), default);
            Assert.Equal("Rejected", rejected.Article!.Status);
            var resubmitted = await workflow.TransitionAsync(id, owner.Id, NewsAction.Submit, new(rejected.Article.Version), default);
            Assert.Equal("PendingApproval", resubmitted.Article!.Status);
            var approved = await workflow.TransitionAsync(id, admin.Id, NewsAction.Approve, new(resubmitted.Article.Version), default);
            Assert.Equal("Approved", approved.Article!.Status);
            var published = await workflow.TransitionAsync(id, admin.Id, NewsAction.Publish, new(approved.Article.Version), default);
            Assert.Equal("Published", published.Article!.Status);
            Assert.NotNull(published.Article.PublishedAt);
            var archived = await workflow.TransitionAsync(id, admin.Id, NewsAction.Archive, new(published.Article.Version, "Retired"), default);
            Assert.Equal("Archived", archived.Article!.Status);
            var history = await workflow.HistoryAsync(id, owner.Id, default);
            Assert.Equal(7, history!.Count);
            Assert.Equal("Archived", history[0].ToStatus);
            Assert.Null(await workflow.HistoryAsync(id, other.Id, default));
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
