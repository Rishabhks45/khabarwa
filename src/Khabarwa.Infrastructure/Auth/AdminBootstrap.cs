using System.ComponentModel.DataAnnotations;
using Khabarwa.Domain.Entities;
using Khabarwa.Domain.Enums;
using Khabarwa.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Khabarwa.Infrastructure.Auth;

public static class AdminBootstrap
{
    public static async Task<bool> CreateAsync(IServiceProvider services, IConfiguration configuration,
        CancellationToken ct = default)
    {
        var db = services.GetRequiredService<AppDbContext>();
        var passwords = services.GetRequiredService<IPasswordHasher<User>>();
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        if (await db.Users.AnyAsync(x => x.Role == UserRole.SuperAdmin, ct))
            return false;

        var email = configuration["BootstrapAdmin:Email"]?.Trim();
        var name = configuration["BootstrapAdmin:DisplayName"]?.Trim();
        var password = configuration["BootstrapAdmin:Password"];
        if (string.IsNullOrWhiteSpace(email) || email.Length > 254 || !new EmailAddressAttribute().IsValid(email)
            || string.IsNullOrWhiteSpace(name) || name.Length > 120
            || string.IsNullOrWhiteSpace(password) || password.Length is < 14 or > 256)
            throw new InvalidOperationException("Valid bootstrap email, display name and a 14-256 character password are required.");
        var user = new User { Email = email, NormalizedEmail = email.ToUpperInvariant(),
            DisplayName = name, Role = UserRole.SuperAdmin };
        user.PasswordHash = passwords.HashPassword(user, password);
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }
}
