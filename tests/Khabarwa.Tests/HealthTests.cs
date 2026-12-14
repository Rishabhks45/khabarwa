using System.Net;
using System.Net.Http.Json;
using Khabarwa.Application.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Khabarwa.Infrastructure.Data;
using Npgsql;
using Xunit;

namespace Khabarwa.Tests;

public sealed class HealthTests
{
    [Fact]
    public async Task Liveness_does_not_require_a_database()
    {
        await using var app = CreateApp(null);
        using var client = app.CreateClient();
        using var response = await client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("live", (await response.Content.ReadFromJsonAsync<HealthResponse>())?.Status);
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task Readiness_is_unavailable_without_database_configuration()
    {
        await using var app = CreateApp(null);
        using var client = app.CreateClient();
        using var response = await client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("not-ready", (await response.Content.ReadFromJsonAsync<HealthResponse>())?.Status);
    }

    [Theory]
    [InlineData("http://localhost:5101")]
    [InlineData("https://broad-hat-8d41.iamrishabhsharma0301.workers.dev")]
    public async Task Cors_allows_all_origins_by_default(string origin)
    {
        await using var app = CreateApp(null);
        using var client = app.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Options, "/health/live");
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", "GET");
        using var response = await client.SendAsync(request);

        Assert.True(response.Headers.TryGetValues("Access-Control-Allow-Origin", out var values));
        Assert.Equal("*", Assert.Single(values!));
    }

    [Theory]
    [InlineData("http://localhost:5101", true)]
    [InlineData("https://untrusted.example", false)]
    public async Task Cors_allows_only_configured_web_origins_when_restricted(string origin, bool allowed)
    {
        await using var app = CreateApp(null, restrictCors: true);
        using var client = app.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Options, "/health/live");
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", "GET");
        using var response = await client.SendAsync(request);

        Assert.Equal(allowed, response.Headers.TryGetValues("Access-Control-Allow-Origin", out var values));
        if (allowed)
            Assert.Equal(origin, Assert.Single(values!));
    }

    [Fact]
    public async Task OpenApi_matches_the_development_health_routes()
    {
        await using var app = CreateApp(null, "Development");
        using var client = app.CreateClient();
        using var response = await client.GetAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var doc = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(doc.RootElement.GetProperty("paths").TryGetProperty("/health/ready", out _));
    }

    [Trait("Category", "PostgreSql")]
    [Fact]
    public async Task Readiness_is_successful_with_reachable_postgres()
    {
        var connection = Environment.GetEnvironmentVariable("KHABARWA_TEST_POSTGRES");
        RequireTestPostgres(connection);
        var database=new NpgsqlConnectionStringBuilder(connection!){Database="readiness_"+Guid.NewGuid().ToString("N")};
        await using var app=CreateApp(database.ConnectionString);
        await using var scope=app.Services.CreateAsyncScope();
        var db=scope.ServiceProvider.GetRequiredService<AppDbContext>();
        try
        {
            await db.Database.EnsureCreatedAsync();
            using var client=app.CreateClient();
            using var pending=await client.GetAsync("/health/ready");
            Assert.Equal(HttpStatusCode.ServiceUnavailable,pending.StatusCode);
            await db.Database.EnsureDeletedAsync();
            await db.Database.MigrateAsync();
            using var response=await client.GetAsync("/health/ready");
            Assert.Equal(HttpStatusCode.OK,response.StatusCode);
            Assert.Equal("ready",(await response.Content.ReadFromJsonAsync<HealthResponse>())?.Status);
        }
        finally{await db.Database.EnsureDeletedAsync();}
    }

    [Theory]
    [InlineData("/health/live",false)]
    [InlineData("/api/v1/admin/users",true)]
    [InlineData("/api/v1/integration/regions",true)]
    [InlineData("/api/v1/grievances/availability",true)]
    public async Task Security_headers_cover_public_and_private_responses(string path,bool privateRoute)
    {
        await using var app=CreateApp(null);
        using var client=app.CreateClient();
        using var response=await client.GetAsync(path);
        Assert.Matches("^[a-f0-9]{32}$",Assert.Single(response.Headers.GetValues("X-Request-Id")));
        Assert.Equal("nosniff",Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("DENY",Assert.Single(response.Headers.GetValues("X-Frame-Options")));
        Assert.Contains("frame-ancestors 'none'",Assert.Single(response.Headers.GetValues("Content-Security-Policy")));
        if(privateRoute)
        {
            Assert.True(response.Headers.CacheControl?.NoStore);
            Assert.Equal("no-referrer",Assert.Single(response.Headers.GetValues("Referrer-Policy")));
            Assert.Equal("noindex, nofollow",Assert.Single(response.Headers.GetValues("X-Robots-Tag")));
        }
    }

    [Fact]
    public void Production_rejects_missing_database()
    {
        using var app=CreateApp(null,"Production");
        var error=Assert.ThrowsAny<Exception>(()=>app.CreateClient());
        Assert.Contains("Production requires ConnectionStrings:DefaultConnection",error.ToString());
    }

    [Fact]
    public void Production_rejects_missing_signing_key()
    {
        using var app=CreateApp("Host=localhost;Database=test;Username=test;Password=test","Production");
        var error=Assert.ThrowsAny<Exception>(()=>app.CreateClient());
        Assert.Contains("Production requires a valid JWT configuration",error.ToString());
    }

    private static void RequireTestPostgres(string? connection)
    {
        if (string.IsNullOrWhiteSpace(connection))
            throw new InvalidOperationException("Set KHABARWA_TEST_POSTGRES to run the PostgreSQL integration test.");
    }

    private static WebApplicationFactory<Program> CreateApp(string? connection, string environment = "Testing", bool restrictCors = false) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseEnvironment(environment).ConfigureAppConfiguration(config =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = connection ?? "",
                    ["Cors:AllowedOrigins:0"] = "http://localhost:5101",
                    ["Cors:RestrictToConfiguredOrigins"] = restrictCors ? "true" : "false"
                })));
}
