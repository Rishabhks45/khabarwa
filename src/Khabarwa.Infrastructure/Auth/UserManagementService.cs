using Khabarwa.Application.Contracts.Auth;
using Khabarwa.Application.Services;
using Khabarwa.Domain.Entities;
using Khabarwa.Domain.Enums;
using Khabarwa.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Khabarwa.Infrastructure.Auth;

public sealed class UserManagementService(AppDbContext db, IPasswordHasher<User> passwords, TimeProvider clock)
    : IUserManagementService
{
    public async Task<AuthUser?> GetProfileAsync(Guid id, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.IsActive, ct);
        return user is null ? null : new AuthUser(user.Id, user.Email, user.DisplayName, user.Role.ToString());
    }

    public async Task<AuthUser?> UpdateProfileAsync(Guid id, UpdateProfileRequest request, CancellationToken ct)
    {
        var user = await db.Users.SingleOrDefaultAsync(x => x.Id == id && x.IsActive, ct);
        if (user is null) return null;
        user.DisplayName = request.DisplayName.Trim();
        await db.SaveChangesAsync(ct);
        return new AuthUser(user.Id, user.Email, user.DisplayName, user.Role.ToString());
    }

    public async Task<StaffPage> ListAsync(string? search, int page, int pageSize, CancellationToken ct)
    {
        page = Math.Clamp(page, 1, 100000);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var query = db.Users.AsNoTracking().Where(x => x.Role == UserRole.BackOfficeUser);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToUpperInvariant();
            query = query.Where(x => x.NormalizedEmail.Contains(term) || x.DisplayName.ToUpper().Contains(term));
        }
        var total = await query.CountAsync(ct);
        var items = await query.OrderBy(x => x.Email).ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new StaffUserDto(x.Id, x.Email, x.DisplayName, x.IsActive, x.CreatedAt)).ToListAsync(ct);
        return new StaffPage(items, total, page, pageSize);
    }

    public async Task<(UserManagementResult Result, StaffUserDto? User)> CreateAsync(CreateStaffRequest request, CancellationToken ct)
    {
        var email = request.Email.Trim();
        var normalized = email.ToUpperInvariant();
        if (await db.Users.AnyAsync(x => x.NormalizedEmail == normalized, ct))
            return (UserManagementResult.Conflict, null);
        var user = new User { Email = email, NormalizedEmail = normalized, DisplayName = request.DisplayName.Trim(),
            Role = UserRole.BackOfficeUser, CreatedAt = clock.GetUtcNow() };
        user.PasswordHash = passwords.HashPassword(user, request.Password);
        db.Users.Add(user);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            db.ChangeTracker.Clear();
            return (UserManagementResult.Conflict, null);
        }
        return (UserManagementResult.Success, new StaffUserDto(user.Id, user.Email, user.DisplayName, user.IsActive, user.CreatedAt));
    }

    public async Task<UserManagementResult> UpdateAsync(Guid id, UpdateStaffRequest request, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var user = await StaffAsync(id, ct);
        if (user is null) return UserManagementResult.NotFound;
        user.DisplayName = request.DisplayName.Trim();
        user.IsActive = request.IsActive;
        await db.SaveChangesAsync(ct);
        if (!user.IsActive) await RevokeAsync(id, ct);
        await tx.CommitAsync(ct);
        return UserManagementResult.Success;
    }

    public async Task<UserManagementResult> ResetPasswordAsync(Guid id, ResetStaffPasswordRequest request, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var user = await StaffAsync(id, ct);
        if (user is null) return UserManagementResult.NotFound;
        user.PasswordHash = passwords.HashPassword(user, request.Password);
        await db.SaveChangesAsync(ct);
        await RevokeAsync(id, ct);
        await tx.CommitAsync(ct);
        return UserManagementResult.Success;
    }

    public async Task<UserManagementResult> ChangePasswordAsync(Guid id, ChangePasswordRequest request, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var user = await db.Users.SingleOrDefaultAsync(x => x.Id == id && x.IsActive, ct);
        if (user is null) return UserManagementResult.NotFound;
        if (passwords.VerifyHashedPassword(user, user.PasswordHash, request.CurrentPassword) == PasswordVerificationResult.Failed)
            return UserManagementResult.InvalidCredentials;
        user.PasswordHash = passwords.HashPassword(user, request.NewPassword);
        await db.SaveChangesAsync(ct);
        await RevokeAsync(id, ct);
        await tx.CommitAsync(ct);
        return UserManagementResult.Success;
    }

    private Task<User?> StaffAsync(Guid id, CancellationToken ct) =>
        db.Users.SingleOrDefaultAsync(x => x.Id == id && x.Role == UserRole.BackOfficeUser, ct);

    private Task<int> RevokeAsync(Guid id, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return db.RefreshTokens.Where(x => x.UserId == id && x.RevokedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.RevokedAt, (DateTimeOffset?)now), ct);
    }
}
