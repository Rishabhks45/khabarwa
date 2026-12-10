using Khabarwa.Application.Interfaces;
using Khabarwa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Khabarwa.Infrastructure.Services;

internal sealed class DatabaseReadiness(AppDbContext db, IConfiguration configuration) : IDatabaseReadiness
{
    public async Task<bool> CanConnectAsync(CancellationToken cancellationToken)
    {
        if(string.IsNullOrWhiteSpace(configuration.GetConnectionString("DefaultConnection")))return false;
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            if(!await db.Database.CanConnectAsync(timeout.Token))return false;
            return !(await db.Database.GetPendingMigrationsAsync(timeout.Token)).Any();
        }
        catch(OperationCanceledException)when(cancellationToken.IsCancellationRequested){throw;}
        catch(Exception ex)when(ex is OperationCanceledException or System.Data.Common.DbException or InvalidOperationException or TimeoutException){return false;}
    }
}
