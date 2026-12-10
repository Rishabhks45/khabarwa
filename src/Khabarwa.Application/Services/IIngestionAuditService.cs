using Khabarwa.Application.Contracts.Integration;
namespace Khabarwa.Application.Services;
public interface IIngestionAuditService
{
    Task RecordAsync(Guid keyId, int status, long durationMs, CancellationToken ct);
    Task<IngestionLogPage> ListAsync(int page, int? status, CancellationToken ct);
    Task<IntegrationOverview> OverviewAsync(CancellationToken ct);
}
