using System.Security.Cryptography;
using Khabarwa.Application.Services;
using Khabarwa.Domain.Entities;
using Khabarwa.Domain.Enums;
using Khabarwa.Infrastructure.Auth;
using Khabarwa.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;

namespace Khabarwa.Tests;

public sealed class PasswordRecoveryTests
{
    [Fact]
    [Trait("Category", "PostgreSql")]
    public async Task Reset_token_is_single_use_and_invalidates_old_password()
    {
        var connection = Environment.GetEnvironmentVariable("KHABARWA_TEST_POSTGRES");
        Assert.False(string.IsNullOrWhiteSpace(connection));
        var database = new NpgsqlConnectionStringBuilder(connection!) { Database = "recovery_" + Guid.NewGuid().ToString("N") };
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(database.ConnectionString).Options);
        var passwords = new PasswordHasher<User>();
        var jwt = new JwtOptions { SigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) };
        var email = new CaptureEmail();
        var service = new PasswordRecoveryService(db, passwords, jwt, TimeProvider.System, email, NullLogger<PasswordRecoveryService>.Instance);
        try
        {
            await db.Database.MigrateAsync();
            var user = new User { Email = "staff@example.test", NormalizedEmail = "STAFF@EXAMPLE.TEST",
                DisplayName = "Staff", Role = UserRole.BackOfficeUser };
            user.PasswordHash = passwords.HashPassword(user, "Original-password-123!");
            db.Users.Add(user);
            await db.SaveChangesAsync();
            await service.RequestAsync("missing@example.test", default);
            Assert.Null(email.Token);
            await service.RequestAsync(user.Email, default);
            Assert.NotNull(email.Token);
            Assert.False(await service.CompleteAsync(email.Token + "0", "Replacement-password-123!", default));
            Assert.True(await service.CompleteAsync(email.Token!, "Replacement-password-123!", default));
            Assert.False(await service.CompleteAsync(email.Token!, "Another-password-123!", default));
            var updated = await db.Users.AsNoTracking().SingleAsync();
            Assert.Equal(PasswordVerificationResult.Success, passwords.VerifyHashedPassword(updated, updated.PasswordHash, "Replacement-password-123!"));
        }
        finally { await db.Database.EnsureDeletedAsync(); }
    }
    private sealed class CaptureEmail : IRecoveryEmailSender
    {
        public bool IsConfigured => true;
        public string? Token { get; private set; }
        public Task SendAsync(string email, string token, CancellationToken ct) { Token = token; return Task.CompletedTask; }
    }
}
