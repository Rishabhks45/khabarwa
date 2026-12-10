using System.Net;
using System.Net.Http.Json;
using Khabarwa.Application.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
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
    [InlineData("http://localhost:5101", true)]
    [InlineData("https://untrusted.example", false)]
    public async Task Cors_allows_only_configured_web_origins(string origin, bool allowed)
    {
        await using var app = CreateApp(null);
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
        await using var app = CreateApp(connection);
        using var client = app.CreateClient();
        using var response = await client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("ready", (await response.Content.ReadFromJsonAsync<HealthResponse>())?.Status);
    }

    private static void RequireTestPostgres(string? connection)
    {
        if (string.IsNullOrWhiteSpace(connection))
            throw new InvalidOperationException("Set KHABARWA_TEST_POSTGRES to run the PostgreSQL integration test.");
    }

    private static WebApplicationFactory<Program> CreateApp(string? connection, string environment = "Testing") =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseEnvironment(environment).ConfigureAppConfiguration(config =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = connection ?? "",
                    ["Cors:AllowedOrigins:0"] = "http://localhost:5101"
                })));
}
