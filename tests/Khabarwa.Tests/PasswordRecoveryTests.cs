using System.Net.Mime;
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
    public void Reset_email_template_renders_html_and_plain_text_with_encoded_link()
    {
        const string link = "https://www.khabarwa.live/reset-password#token=abc%2B123&x=<test>";
        using var message = SmtpRecoveryEmailSender.BuildResetMessage("noreply@khabarwa.live", "editor@khabarwa.live", link);

        Assert.Equal("Reset your Khabarwa password", message.Subject);
        Assert.Contains("noreply@khabarwa.live", message.From!.Address);
        Assert.Equal(2, message.AlternateViews.Count);
        Assert.Contains(message.AlternateViews, v => v.ContentType.MediaType == MediaTypeNames.Text.Plain);
        Assert.Contains(message.AlternateViews, v => v.ContentType.MediaType == MediaTypeNames.Text.Html);

        var (_, html) = SmtpRecoveryEmailSender.BuildResetTemplate(link);
        Assert.Contains("Reset Password", html);
        Assert.Contains("20 minutes", html);
        Assert.Contains("https://www.khabarwa.live/reset-password#token=abc%2B123&amp;x=&lt;test&gt;", html);
        Assert.DoesNotContain("<test>", html);
    }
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
    [Fact]
    public void Reset_email_template_builds_branded_html_and_plain_text_views_safely()
    {
        var link = "https://www.khabarwa.live/reset-password#token=abc%2B123&x=<script>";
        using var message = SmtpRecoveryEmailSender.BuildResetMessage("sender@example.test", "staff@example.test", link);

        Assert.Equal("sender@example.test", message.From?.Address);
        Assert.Contains("Khabarwa", message.From?.DisplayName);
        Assert.Equal("Reset your Khabarwa password", message.Subject);
        Assert.Equal(2, message.AlternateViews.Count);
        Assert.Equal("text/plain", message.AlternateViews[0].ContentType.MediaType);
        Assert.Equal("text/html", message.AlternateViews[1].ContentType.MediaType);

        var (plain, html) = SmtpRecoveryEmailSender.BuildResetTemplate(link);
        Assert.Contains(link, plain);
        Assert.Contains("20 minutes", plain);
        Assert.DoesNotContain("<script>", html);
        Assert.Contains("&lt;script&gt;", html);
        Assert.Contains("Reset Password", html);
        Assert.Contains("खबरवा", html);
    }

    private sealed class CaptureEmail : IRecoveryEmailSender
    {
        public bool IsConfigured => true;
        public string? Token { get; private set; }
        public Task SendAsync(string email, string token, CancellationToken ct) { Token = token; return Task.CompletedTask; }
    }
}
