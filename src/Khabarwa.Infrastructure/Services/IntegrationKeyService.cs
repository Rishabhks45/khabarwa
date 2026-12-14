using System.Security.Cryptography;
using System.Text;
using Khabarwa.Application.Contracts.Integration;
using Khabarwa.Application.Services;
using Khabarwa.Domain.Entities;
using Khabarwa.Domain.Enums;
using Khabarwa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Khabarwa.Infrastructure.Services;

public sealed class IntegrationKeyService(AppDbContext db, TimeProvider clock) : IIntegrationKeyService
{
    private static string Hash(string secret) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
    public async Task<IntegrationIdentity?> AuthenticateAsync(string secret, CancellationToken ct)
    {
        if (secret.Length != 68 || !secret.StartsWith("khb_", StringComparison.Ordinal) || !secret[4..].All(Uri.IsHexDigit)) return null;
        var hash = Hash(secret);
        var now = clock.GetUtcNow();
        return await (from k in db.IntegrationApiKeys.AsNoTracking()
                      join u in db.Users.AsNoTracking() on k.OwnerId equals u.Id
                      where k.KeyHash == hash && k.RevokedAt == null && k.ExpiresAt > now
                        && u.IsActive && u.Role == UserRole.BackOfficeUser
                      select new IntegrationIdentity(k.Id, k.OwnerId)).SingleOrDefaultAsync(ct);
    }
    public async Task<IntegrationIdentity?> ResolveDefaultActiveAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return await (from k in db.IntegrationApiKeys.AsNoTracking()
                      join u in db.Users.AsNoTracking() on k.OwnerId equals u.Id
                      where k.RevokedAt == null && k.ExpiresAt > now
                        && u.IsActive && u.Role == UserRole.BackOfficeUser
                      orderby k.CreatedAt descending, k.Id
                      select new IntegrationIdentity(k.Id, k.OwnerId)).FirstOrDefaultAsync(ct);
    }
    public async Task<CreatedIntegrationKey?> CreateAsync(CreateIntegrationKeyRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Length > 120 || request.ValidDays is < 1 or > 365
            || !await db.Users.AnyAsync(x => x.Id == request.OwnerId && x.IsActive && x.Role == UserRole.BackOfficeUser, ct)) return null;
        var secret = "khb_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var now = clock.GetUtcNow();
        var key = new IntegrationApiKey { OwnerId = request.OwnerId, Name = request.Name.Trim(), KeyHash = Hash(secret),
            Prefix = secret[..12], CreatedAt = now, ExpiresAt = now.AddDays(request.ValidDays) };
        db.IntegrationApiKeys.Add(key);
        await db.SaveChangesAsync(ct);
        return new CreatedIntegrationKey(new(key.Id, key.OwnerId, key.Name, key.Prefix, key.CreatedAt, key.ExpiresAt, key.RevokedAt), secret);
    }
    public async Task<IReadOnlyList<IntegrationKeyItem>> ListAsync(CancellationToken ct) =>
        await db.IntegrationApiKeys.AsNoTracking().OrderByDescending(x => x.CreatedAt).Take(500)
            .Select(x => new IntegrationKeyItem(x.Id, x.OwnerId, x.Name, x.Prefix, x.CreatedAt, x.ExpiresAt, x.RevokedAt)).ToListAsync(ct);
    public async Task<bool> RevokeAsync(Guid id, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var changed = await db.IntegrationApiKeys.Where(x => x.Id == id && x.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, (DateTimeOffset?)now), ct);
        return changed == 1 || await db.IntegrationApiKeys.AnyAsync(x => x.Id == id, ct);
    }
}
