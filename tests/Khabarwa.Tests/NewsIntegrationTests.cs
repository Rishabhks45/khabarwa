using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Khabarwa.Application.Contracts.Auth;
using Khabarwa.Application.Contracts.Integration;
using Khabarwa.Application.Contracts.Masters;
using Khabarwa.Application.Contracts.News;
using Khabarwa.Domain.Enums;
using Khabarwa.Infrastructure.Auth;
using Khabarwa.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Khabarwa.Tests;

public sealed class NewsIntegrationTests
{
    [Fact]
    [Trait("Category", "PostgreSql")]
    public async Task Integration_credentials_are_scoped_revocable_and_ingestion_is_idempotent()
    {
        var connection = Environment.GetEnvironmentVariable("KHABARWA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        var database = new NpgsqlConnectionStringBuilder(connection!) { Database = "integration_" + Guid.NewGuid().ToString("N") };
        var config = new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = database.ConnectionString,
            ["Jwt:SigningKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            ["BootstrapAdmin:Email"] = "admin@example.test",
            ["BootstrapAdmin:DisplayName"] = "Administrator",
            ["BootstrapAdmin:Password"] = "Admin-password-123!"
        };
        await using var app = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseEnvironment("Testing").ConfigureAppConfiguration(c => c.AddInMemoryCollection(config)));
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        try
        {
            await db.Database.MigrateAsync();
            Assert.False(db.Database.HasPendingModelChanges());
            Assert.True(await AdminBootstrap.CreateAsync(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<IConfiguration>()));
            using var admin = app.CreateClient();
            using var integration = app.CreateClient();
            using var other = app.CreateClient();
            var login = await admin.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest("admin@example.test", "Admin-password-123!"));
            login.EnsureSuccessStatusCode();
            var session = Assert.IsType<AuthResponse>(await login.Content.ReadFromJsonAsync<AuthResponse>());
            admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
            Assert.Equal(HttpStatusCode.Unauthorized, (await integration.GetAsync("/api/v1/integration/regions")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await admin.GetAsync("/api/v1/integration/regions")).StatusCode);
            var staffResponse = await admin.PostAsJsonAsync("/api/v1/admin/users", new CreateStaffRequest("integration@example.test", "Integration", "Staff-password-123!"));
            Assert.Equal(HttpStatusCode.Created, staffResponse.StatusCode);
            var staff = Assert.IsType<StaffUserDto>(await staffResponse.Content.ReadFromJsonAsync<StaffUserDto>());
            var keyResponse = await admin.PostAsJsonAsync("/api/v1/admin/integration/keys", new CreateIntegrationKeyRequest("Scheduler", staff.Id));
            Assert.Equal(HttpStatusCode.Created, keyResponse.StatusCode);
            var key = Assert.IsType<CreatedIntegrationKey>(await keyResponse.Content.ReadFromJsonAsync<CreatedIntegrationKey>());
            var secondResponse = await admin.PostAsJsonAsync("/api/v1/admin/integration/keys", new CreateIntegrationKeyRequest("Other", staff.Id));
            var second = Assert.IsType<CreatedIntegrationKey>(await secondResponse.Content.ReadFromJsonAsync<CreatedIntegrationKey>());
            integration.DefaultRequestHeaders.Add("X-API-Key", key.Secret);
            other.DefaultRequestHeaders.Add("X-API-Key", second.Secret);
            Assert.Equal(HttpStatusCode.OK, (await integration.GetAsync("/api/v1/integration/regions")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await integration.GetAsync("/api/v1/integration/categories")).StatusCode);
            var states=await integration.GetFromJsonAsync<List<RegionItem>>("/api/v1/integration/regions/State");
            var bihar=Assert.Single(states!,x=>x.Slug=="bihar");
            var divisions=await integration.GetFromJsonAsync<List<RegionItem>>($"/api/v1/integration/regions/Division?parentId={bihar.Id}");
            Assert.Equal(9,divisions!.Count);
            Assert.All(divisions,x=>Assert.Equal(bihar.Id,x.ParentId));
            var districts=await integration.GetFromJsonAsync<List<RegionItem>>($"/api/v1/integration/regions/District?parentId={divisions[0].Id}");
            Assert.NotEmpty(districts!);
            Assert.All(districts!,x=>Assert.Equal(divisions[0].Id,x.ParentId));
            Assert.Equal(HttpStatusCode.BadRequest,(await integration.GetAsync("/api/v1/integration/regions/Subdivision")).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest,(await integration.GetAsync("/api/v1/integration/regions/123")).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest,(await integration.GetAsync($"/api/v1/integration/regions/State?parentId={bihar.Id}")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized,(await admin.GetAsync("/api/v1/integration/regions/State")).StatusCode);
            var subdivisionResponse=await admin.PostAsJsonAsync("/api/v1/admin/masters/regions/Subdivision",new RegionRequest(districts![0].Id,"Test subdivision","परीक्षण अनुमंडल","test-subdivision",true));
            subdivisionResponse.EnsureSuccessStatusCode();
            var subdivisions=await integration.GetFromJsonAsync<List<RegionItem>>($"/api/v1/integration/regions/Subdivision?parentId={districts[0].Id}");
            var subdivision=Assert.Single(subdivisions!,x=>x.Slug=="test-subdivision");
            var blockResponse=await admin.PostAsJsonAsync("/api/v1/admin/masters/regions/Block",new RegionRequest(subdivision.Id,"Test block","परीक्षण प्रखंड","test-block",true));
            blockResponse.EnsureSuccessStatusCode();
            var blocks=await integration.GetFromJsonAsync<List<RegionItem>>($"/api/v1/integration/regions/Block?parentId={subdivision.Id}");
            Assert.Single(blocks!,x=>x.Slug=="test-block");
            var disable=await admin.PutAsJsonAsync($"/api/v1/admin/masters/regions/Subdivision/{subdivision.Id}",new RegionRequest(districts[0].Id,subdivision.Name,subdivision.NameHindi,subdivision.Slug,false));
            disable.EnsureSuccessStatusCode();
            Assert.Empty((await integration.GetFromJsonAsync<List<RegionItem>>($"/api/v1/integration/regions/Block?parentId={subdivision.Id}"))!);
            Assert.Equal(HttpStatusCode.Unauthorized, (await integration.GetAsync("/api/v1/admin/news")).StatusCode);
            var category = await db.NewsCategories.FirstAsync();
            var request = new IngestNewsRequest(new SaveArticleRequest("पटना समाचार परीक्षण", "integration-patna-test", "Summary", "Content",
                category.Id, null, "", "", "", false, false, null, [new ArticleSourceInput("Official", "https://example.test/news")]));
            Assert.Equal(HttpStatusCode.BadRequest, (await integration.PostAsJsonAsync("/api/v1/integration/news/ingest", request)).StatusCode);
            integration.DefaultRequestHeaders.Add("Idempotency-Key", "patna-test-1");
            var created = await integration.PostAsJsonAsync("/api/v1/integration/news/ingest", request);
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            var article = Assert.IsType<IngestedNews>(await created.Content.ReadFromJsonAsync<IngestedNews>());
            Assert.Equal("PendingApproval", article.Status);
            Assert.Null(article.PublicUrl);
            var replay = await integration.PostAsJsonAsync("/api/v1/integration/news/ingest", request);
            Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
            Assert.Equal(article.NewsId, (await replay.Content.ReadFromJsonAsync<IngestedNews>())!.NewsId);
            var changed = request with { Article = request.Article with { Content = "Different content" } };
            Assert.Equal(HttpStatusCode.Conflict, (await integration.PostAsJsonAsync("/api/v1/integration/news/ingest", changed)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/v1/integration/news/{article.NewsId}/status")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await integration.PostAsJsonAsync($"/api/v1/admin/news/{article.NewsId}/publish", new NewsTransitionRequest(article.Version))).StatusCode);
            var duplicate = await integration.PostAsJsonAsync("/api/v1/integration/news/check-duplicate",
                new DuplicateCheckRequest(request.Article.Title, category.Id, null, request.Article.Slug, request.Article.Sources));
            var check = Assert.IsType<DuplicateCheckResponse>(await duplicate.Content.ReadFromJsonAsync<DuplicateCheckResponse>());
            Assert.True(check.ExactHeadline && check.ExistingSlug && check.SharedSource);
            Assert.Equal(1, await db.NewsArticles.CountAsync());
            Assert.Equal(1, await db.IngestionReceipts.CountAsync());
            var audit=await admin.GetFromJsonAsync<IngestionLogPage>("/api/v1/admin/integration/logs");
            Assert.NotNull(audit);
            Assert.Contains(audit.Items,x=>x.StatusCode==201);
            Assert.Contains(audit.Items,x=>x.StatusCode==200);
            Assert.Contains(audit.Items,x=>x.StatusCode==409);
            Assert.Contains(audit.Items,x=>x.StatusCode==400);
            Assert.Equal(HttpStatusCode.Unauthorized,(await integration.GetAsync("/api/v1/admin/integration/logs")).StatusCode);
            Assert.Equal(1, await db.NewsApprovalHistory.CountAsync());
            Assert.Equal(NewsOrigin.AiIngestion, (await db.NewsArticles.AsNoTracking().SingleAsync()).Origin);
            Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsync($"/api/v1/admin/integration/keys/{key.Key.Id}/revoke", null)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await integration.GetAsync("/api/v1/integration/news/recent")).StatusCode);
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
