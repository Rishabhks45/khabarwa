using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Khabarwa.Application.Services;
using Khabarwa.Domain.Entities;
using Khabarwa.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Khabarwa.Infrastructure.Auth;

public sealed class PasswordRecoveryService(AppDbContext db, IPasswordHasher<User> passwords, JwtOptions jwt,
    TimeProvider clock, IRecoveryEmailSender emailSender, ILogger<PasswordRecoveryService> logger) : IPasswordRecoveryService
{
    public async Task RequestAsync(string email, CancellationToken ct)
    {
        if (!emailSender.IsConfigured || string.IsNullOrWhiteSpace(jwt.SigningKey)) return;
        var normalized = email.Trim().ToUpperInvariant();
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.NormalizedEmail == normalized && x.IsActive, ct);
        if (user is null) return;
        var token = CreateToken(user);
        try { await emailSender.SendAsync(user.Email, token, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Do not log the token, email address, or transport exception (which may contain personal data).
            logger.LogWarning("Password recovery email delivery failed.");
        }
    }

    public async Task<bool> CompleteAsync(string token, string password, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(jwt.SigningKey) || password.Length is < 14 or > 256) return false;
        var parts = token.Split('.');
        if (parts.Length != 4 || !Guid.TryParseExact(parts[0], "N", out var id)
            || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var expires)
            || expires <= clock.GetUtcNow().ToUnixTimeSeconds() || parts[2].Length != 32 || parts[3].Length != 64)
            return false;
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.IsActive, ct);
        if (user is null) return false;
        var payload = string.Join(".", parts.Take(3));
        var expected = Sign(user, payload);
        byte[] actual;
        try { actual = Convert.FromHexString(parts[3]); } catch (FormatException) { return false; }
        if (!CryptographicOperations.FixedTimeEquals(expected, actual)) return false;
        var originalHash = user.PasswordHash;
        var newHash = passwords.HashPassword(user, password);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Compare-and-swap makes concurrent redemption of the same credential succeed at most once.
        var changed = await db.Users.Where(x => x.Id == id && x.IsActive && x.PasswordHash == originalHash)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.PasswordHash, newHash), ct);
        if (changed != 1) return false;
        var now = clock.GetUtcNow();
        await db.RefreshTokens.Where(x => x.UserId == id && x.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.RevokedAt, (DateTimeOffset?)now), ct);
        await tx.CommitAsync(ct);
        return true;
    }

    private string CreateToken(User user)
    {
        var expires = clock.GetUtcNow().AddMinutes(20).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var payload = user.Id.ToString("N") + "." + expires + "." + Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        return payload + "." + Convert.ToHexString(Sign(user, payload));
    }

    private byte[] Sign(User user, string payload) =>
        HMACSHA256.HashData(jwt.GetSigningKey(), Encoding.UTF8.GetBytes("khabarwa-password-reset-v1:" + payload + ":" + user.PasswordHash));
}
