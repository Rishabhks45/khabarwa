using Khabarwa.Application.Interfaces;
using Khabarwa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Khabarwa.Infrastructure.Services;

internal sealed class DatabaseReadiness(AppDbContext db, IConfiguration configuration) : IDatabaseReadiness
{
    public async Task<bool> CanConnectAsync(CancellationToken cancellationToken) =>
        !string.IsNullOrWhiteSpace(configuration.GetConnectionString("DefaultConnection"))
        && await db.Database.CanConnectAsync(cancellationToken);
}
