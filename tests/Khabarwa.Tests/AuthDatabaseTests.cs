using System.Security.Cryptography;
using Khabarwa.Application.Contracts.Auth;
using Khabarwa.Application.Services;
using Khabarwa.Domain.Entities;
using Khabarwa.Domain.Enums;
using Khabarwa.Infrastructure;
using Khabarwa.Infrastructure.Auth;
using Khabarwa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Khabarwa.Tests;

public sealed class AuthDatabaseTests
{
    [Fact]
    [Trait("Category", "PostgreSql")]
    public async Task Migration_bootstrap_login_rotation_and_logout()
    {
        var baseConnection = Environment.GetEnvironmentVariable("KHABARWA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(baseConnection));
        var database = new NpgsqlConnectionStringBuilder(baseConnection!) { Database = "auth_" + Guid.NewGuid().ToString("N") };
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = database.ConnectionString,
            ["BootstrapAdmin:Email"] = "admin@example.test",
            ["BootstrapAdmin:DisplayName"] = "Test administrator",
            ["BootstrapAdmin:Password"] = "Test-password-123!"
        }).Build();
        var services = new ServiceCollection().AddSingleton<IConfiguration>(config)
            .AddSingleton(new JwtOptions { SigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) })
            .AddInfrastructure();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        try
        {
            await db.Database.MigrateAsync();
            Assert.False(db.Database.HasPendingModelChanges());
            Assert.True(await AdminBootstrap.CreateAsync(scope.ServiceProvider, config));
            Assert.False(await AdminBootstrap.CreateAsync(scope.ServiceProvider, config));
            var user = await db.Users.SingleAsync();
            Assert.Equal(UserRole.SuperAdmin, user.Role);
            Assert.NotEqual(config["BootstrapAdmin:Password"], user.PasswordHash);
            var auth = scope.ServiceProvider.GetRequiredService<IAuthService>();
            Assert.Null(await auth.LoginAsync(new LoginRequest("admin@example.test", "wrong"), default));
            var session = Assert.IsType<AuthResponse>(await auth.LoginAsync(new LoginRequest("ADMIN@example.test", config["BootstrapAdmin:Password"]!), default));
            Assert.Equal("SuperAdmin", session.User.Role);
            Assert.True(await db.RefreshTokens.AnyAsync(x => x.TokenHash == TokenService.HashRefreshToken(session.RefreshToken)));
            var next = Assert.IsType<AuthResponse>(await auth.RefreshAsync(session.RefreshToken, default));
            Assert.NotEqual(session.RefreshToken, next.RefreshToken);
            await auth.LogoutAsync(next.RefreshToken, default);
            db.ChangeTracker.Clear();
            Assert.Null(await auth.RefreshAsync(next.RefreshToken, default));
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
}
