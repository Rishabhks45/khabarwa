using Khabarwa.Application.Contracts.Integration;

namespace Khabarwa.Application.Services;

public interface INewsIntegrationService
{
    Task<(IngestionResult Result, IngestedNews? News)> IngestAsync(IntegrationIdentity identity, string idempotencyKey, IngestNewsRequest request, CancellationToken ct);
    Task<IngestedNews?> StatusAsync(IntegrationIdentity identity, Guid id, CancellationToken ct);
    Task<IReadOnlyList<IngestedNews>> RecentAsync(IntegrationIdentity identity, CancellationToken ct);
    Task<DuplicateCheckResponse?> CheckDuplicatesAsync(DuplicateCheckRequest request, CancellationToken ct);
}
