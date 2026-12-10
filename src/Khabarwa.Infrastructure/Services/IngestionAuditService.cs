using Khabarwa.Application.Contracts.Integration;
using Khabarwa.Application.Services;
using Khabarwa.Domain.Entities;
using Khabarwa.Domain.Enums;
using Khabarwa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Khabarwa.Infrastructure.Services;
public sealed class IngestionAuditService(AppDbContext db, TimeProvider clock) : IIngestionAuditService
{
    public async Task RecordAsync(Guid keyId, int status, long durationMs, CancellationToken ct)
    {
        db.IngestionLogs.Add(new IngestionLog { ApiKeyId=keyId, StatusCode=status, DurationMs=durationMs, CreatedAt=clock.GetUtcNow() });
        await db.SaveChangesAsync(ct);
    }
    public async Task<IngestionLogPage> ListAsync(int page, int? status, CancellationToken ct)
    {
        page=Math.Clamp(page,1,100000);
        var query=from log in db.IngestionLogs.AsNoTracking()
                  join key in db.IntegrationApiKeys.AsNoTracking() on log.ApiKeyId equals key.Id
                  where status == null || log.StatusCode == status
                  select new IngestionLogItem(log.Id,log.ApiKeyId,key.Name,log.StatusCode,log.DurationMs,log.CreatedAt);
        var total=await query.CountAsync(ct);
        return new(await query.OrderByDescending(x=>x.CreatedAt).ThenBy(x=>x.Id).Skip((page-1)*20).Take(20).ToListAsync(ct),total,page,20);
    }
    public async Task<IntegrationOverview> OverviewAsync(CancellationToken ct)
    {
        var now=clock.GetUtcNow();
        var keys=await (from k in db.IntegrationApiKeys join u in db.Users on k.OwnerId equals u.Id
                       where k.RevokedAt==null && k.ExpiresAt>now && u.IsActive && u.Role==UserRole.BackOfficeUser select k.Id).CountAsync(ct);
        var ai=db.NewsArticles.Where(x=>x.Origin==NewsOrigin.AiIngestion);
        var recent=db.IngestionLogs.Where(x=>x.CreatedAt>=now.AddHours(-24));
        return new(keys,await ai.CountAsync(ct),await ai.CountAsync(x=>x.Status==NewsStatus.PendingApproval || x.Status==NewsStatus.UnderReview,ct),
            await ai.CountAsync(x=>x.Status==NewsStatus.Published,ct),await recent.CountAsync(x=>x.StatusCode>=200 && x.StatusCode<300,ct),
            await recent.CountAsync(x=>x.StatusCode>=400,ct));
    }
}
