using System.Security.Cryptography;
using System.Text;
using Khabarwa.Application.Contracts.Integration;
using Khabarwa.Application.Services;
using Khabarwa.Domain.Entities;
using Khabarwa.Domain.Enums;
using Khabarwa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Khabarwa.Infrastructure.Services;

public sealed class McpKeyService(AppDbContext db, TimeProvider clock) : IMcpKeyService
{
    private static string Hash(string secret) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret))).ToLowerInvariant();

    private static McpKeyPermissions ResolvePermissions(McpKeyAccessMode mode, int? raw) =>
        raw is int value
            ? (McpKeyPermissions)value & McpKeyPermissions.PublishDefault
            : (mode == McpKeyAccessMode.Publish ? McpKeyPermissions.PublishDefault : McpKeyPermissions.DraftDefault);

    private static McpAccessKeyItem ToItem(McpAccessKey key) =>
        new(key.Id, key.Name, key.Prefix, key.IsEnabled, key.AccessMode, key.CreatedAt, key.ExpiresAt, key.RevokedAt,
            ResolvePermissions(key.AccessMode, key.Permissions));

    public async Task<IReadOnlyList<McpAccessKeyItem>> ListAsync(CancellationToken ct) =>
        (await db.McpAccessKeys.AsNoTracking()
            .OrderByDescending(x => x.CreatedAt)
            .Take(500)
            .ToListAsync(ct))
        .Select(ToItem)
        .ToList();

    public async Task<CreatedMcpKey?> CreateAsync(CreateMcpKeyRequest request, CancellationToken ct)
    {
        var trimmedName = request.Name?.Trim();
        if (string.IsNullOrWhiteSpace(trimmedName) || trimmedName.Length > 120 || request.ValidDays is < 1 or > 365 ||
            request.AccessMode is not McpKeyAccessMode accessMode || !Enum.IsDefined(accessMode))
            return null;

        int? storedPermissions = null;
        if (request.Permissions is McpKeyPermissions requestedPerms)
        {
            if (requestedPerms == McpKeyPermissions.None || (requestedPerms & ~McpKeyPermissions.PublishDefault) != 0)
                return null;

            storedPermissions = (int)requestedPerms;
            accessMode = (requestedPerms & McpKeyPermissions.PublishOnlyMask) != 0
                ? McpKeyAccessMode.Publish
                : McpKeyAccessMode.Draft;
        }

        var secret = "khm_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        var now = clock.GetUtcNow();
        var key = new McpAccessKey
        {
            Name = trimmedName,
            KeyHash = Hash(secret),
            Prefix = secret[..12],
            IsEnabled = request.IsEnabled,
            AccessMode = accessMode,
            Permissions = storedPermissions,
            CreatedAt = now,
            ExpiresAt = now.AddDays(request.ValidDays)
        };

        db.McpAccessKeys.Add(key);
        await db.SaveChangesAsync(ct);
        return new CreatedMcpKey(ToItem(key), secret);
    }

    public async Task<McpAccessKeyItem?> UpdateAccessAsync(Guid id, UpdateMcpKeyAccessRequest request, CancellationToken ct)
    {
        if (!Enum.IsDefined(request.AccessMode))
            return null;

        int? storedPermissions = null;
        var mode = request.AccessMode;
        if (request.Permissions is McpKeyPermissions requestedPerms)
        {
            if (requestedPerms == McpKeyPermissions.None || (requestedPerms & ~McpKeyPermissions.PublishDefault) != 0)
                return null;

            storedPermissions = (int)requestedPerms;
            mode = (requestedPerms & McpKeyPermissions.PublishOnlyMask) != 0
                ? McpKeyAccessMode.Publish
                : McpKeyAccessMode.Draft;
        }

        var key = await db.McpAccessKeys.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (key is null)
            return null;

        key.IsEnabled = request.IsEnabled;
        key.AccessMode = mode;
        key.Permissions = storedPermissions;
        await db.SaveChangesAsync(ct);
        return ToItem(key);
    }

    public async Task<bool> RevokeAsync(Guid id, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var changed = await db.McpAccessKeys
            .Where(x => x.Id == id && x.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, (DateTimeOffset?)now), ct);
        return changed == 1 || await db.McpAccessKeys.AnyAsync(x => x.Id == id, ct);
    }

    public async Task<VerifyMcpCallerResponse> VerifyCallerAsync(string callerSecret, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(callerSecret)
            || callerSecret.Length != 68
            || !callerSecret.StartsWith("khm_", StringComparison.Ordinal)
            || !callerSecret[4..].All(Uri.IsHexDigit))
        {
            return new VerifyMcpCallerResponse(false, 401, "Invalid MCP caller key.");
        }

        var hash = Hash(callerSecret);
        var key = await db.McpAccessKeys.AsNoTracking()
            .SingleOrDefaultAsync(x => x.KeyHash == hash, ct);

        if (key is null || !CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(key.KeyHash),
                Encoding.ASCII.GetBytes(hash)))
        {
            return new VerifyMcpCallerResponse(false, 401, "Invalid MCP caller key.");
        }

        return EvaluateKey(key, clock.GetUtcNow());
    }

    public async Task<VerifyMcpCallerResponse> VerifyByIdAsync(Guid id, CancellationToken ct)
    {
        if (id == Guid.Empty)
            return new VerifyMcpCallerResponse(false, 401, "Invalid MCP caller key.");

        var key = await db.McpAccessKeys.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == id, ct);

        return EvaluateKey(key, clock.GetUtcNow());
    }

    private static VerifyMcpCallerResponse EvaluateKey(McpAccessKey? key, DateTimeOffset now)
    {
        if (key is null)
            return new VerifyMcpCallerResponse(false, 401, "Invalid MCP caller key.");

        if (key.RevokedAt is not null || key.ExpiresAt <= now)
            return new VerifyMcpCallerResponse(false, 401, "MCP caller key is revoked or expired.");

        if (!key.IsEnabled)
            return new VerifyMcpCallerResponse(false, 403, "MCP caller key is disabled.");

        if (!Enum.IsDefined(key.AccessMode))
            return new VerifyMcpCallerResponse(false, 403, "Invalid MCP caller key access mode.");

        return new VerifyMcpCallerResponse(true, 200, null, key.Id, key.Name, key.AccessMode, ResolvePermissions(key.AccessMode, key.Permissions));
    }
}
