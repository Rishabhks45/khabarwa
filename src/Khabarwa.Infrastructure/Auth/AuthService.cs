using Khabarwa.Application.Contracts.Auth;
using Khabarwa.Application.Services;
using Khabarwa.Domain.Entities;
using Khabarwa.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Khabarwa.Infrastructure.Auth;

public sealed class AuthService(AppDbContext db, IPasswordHasher<User> passwords, TokenService tokens,
    JwtOptions options, TimeProvider clock) : IAuthService
{
    public async Task<AuthResponse?> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var email = request.Email.Trim().ToUpperInvariant();
        var user = await db.Users.SingleOrDefaultAsync(x => x.NormalizedEmail == email, ct);
        if (user is null || !user.IsActive) return null;
        var verification = passwords.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (verification == PasswordVerificationResult.Failed) return null;
        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
            user.PasswordHash = passwords.HashPassword(user, request.Password);
        var response = Issue(user, Guid.NewGuid(), clock.GetUtcNow().AddDays(options.RefreshTokenDays));
        await db.SaveChangesAsync(ct);
        return response;
    }

    public async Task<AuthResponse?> RefreshAsync(string refreshToken, CancellationToken ct)
    {
        var hash = TokenService.HashRefreshToken(refreshToken);
        var current = await db.RefreshTokens.Include(x => x.User).SingleOrDefaultAsync(x => x.TokenHash == hash, ct);
        var now = clock.GetUtcNow();
        if (current is null || current.ExpiresAt <= now || !current.User.IsActive) return null;
        if (current.RevokedAt is not null)
        {
            await RevokeFamilyAsync(current.FamilyId, now, ct);
            return null;
        }
        current.RevokedAt = now;
        var response = Issue(current.User, current.FamilyId, current.ExpiresAt);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            await RevokeFamilyAsync(current.FamilyId, now, ct);
            return null;
        }
        return response;
    }

    public async Task LogoutAsync(string refreshToken, CancellationToken ct)
    {
        var hash = TokenService.HashRefreshToken(refreshToken);
        var current = await db.RefreshTokens.AsNoTracking().SingleOrDefaultAsync(x => x.TokenHash == hash, ct);
        if (current is not null) await RevokeFamilyAsync(current.FamilyId, clock.GetUtcNow(), ct);
    }

    private Task<int> RevokeFamilyAsync(Guid familyId, DateTimeOffset now, CancellationToken ct) =>
        db.RefreshTokens.Where(x => x.FamilyId == familyId && x.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.RevokedAt, (DateTimeOffset?)now), ct);

    private AuthResponse Issue(User user, Guid familyId, DateTimeOffset familyExpiry)
    {
        var raw = TokenService.NewRefreshToken();
        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id, FamilyId = familyId, TokenHash = TokenService.HashRefreshToken(raw),
            ExpiresAt = familyExpiry
        });
        var access = tokens.CreateAccessToken(user);
        return new AuthResponse(access.Token, raw, access.ExpiresAt,
            new AuthUser(user.Id, user.Email, user.DisplayName, user.Role.ToString()));
    }
}
