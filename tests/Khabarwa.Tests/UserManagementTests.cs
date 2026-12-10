using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Khabarwa.Application.Contracts.Auth;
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

public sealed class UserManagementTests
{
    [Fact]
    [Trait("Category", "PostgreSql")]
    public async Task Staff_endpoints_enforce_roles_and_password_reset_revokes_old_access()
    {
        var baseConnection = Environment.GetEnvironmentVariable("KHABARWA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(baseConnection));
        var database = new NpgsqlConnectionStringBuilder(baseConnection!) { Database = "staff_" + Guid.NewGuid().ToString("N") };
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
            Assert.True(await AdminBootstrap.CreateAsync(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<IConfiguration>()));
            using var client = app.CreateClient();
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/admin/users")).StatusCode);
            var admin = await LoginAsync(client, "admin@example.test", "Admin-password-123!");
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin.AccessToken);
            var create = await client.PostAsJsonAsync("/api/v1/admin/users",
                new CreateStaffRequest("staff@example.test", "Staff", "Staff-password-123!"));
            Assert.Equal(HttpStatusCode.Created, create.StatusCode);
            var user = Assert.IsType<StaffUserDto>(await create.Content.ReadFromJsonAsync<StaffUserDto>());
            Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/v1/admin/users",
                new CreateStaffRequest("STAFF@example.test", "Duplicate", "Staff-password-123!"))).StatusCode);
            var staff = await LoginAsync(client, "staff@example.test", "Staff-password-123!");
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", staff.AccessToken);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/users")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/auth/me")).StatusCode);
            var updatedProfile = await client.PutAsJsonAsync("/api/v1/account/profile", new UpdateProfileRequest("Updated Staff"));
            Assert.Equal(HttpStatusCode.OK, updatedProfile.StatusCode);
            Assert.Equal("Updated Staff", (await updatedProfile.Content.ReadFromJsonAsync<AuthUser>())?.DisplayName);
            Assert.Equal("Updated Staff", (await client.GetFromJsonAsync<AuthUser>("/api/v1/auth/me"))?.DisplayName);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin.AccessToken);
            Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync($"/api/v1/admin/users/{user.Id}/reset-password",
                new ResetStaffPasswordRequest("Changed-password-123!"))).StatusCode);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", staff.AccessToken);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/auth/me")).StatusCode);
            client.DefaultRequestHeaders.Authorization = null;
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(staff.RefreshToken))).StatusCode);
            var updated = await LoginAsync(client, "staff@example.test", "Changed-password-123!");
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin.AccessToken);
            Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync($"/api/v1/admin/users/{user.Id}",
                new UpdateStaffRequest("Staff", false))).StatusCode);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", updated.AccessToken);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/auth/me")).StatusCode);
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }

    private static async Task<AuthResponse> LoginAsync(HttpClient client, string email, string password)
    {
        client.DefaultRequestHeaders.Authorization = null;
        using var response = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, password));
        response.EnsureSuccessStatusCode();
        return Assert.IsType<AuthResponse>(await response.Content.ReadFromJsonAsync<AuthResponse>());
    }
}
