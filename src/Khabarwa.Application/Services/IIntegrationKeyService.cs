using Khabarwa.Application.Contracts.Integration;

namespace Khabarwa.Application.Services;

public interface IIntegrationKeyService
{
    Task<IntegrationIdentity?> AuthenticateAsync(string secret, CancellationToken ct);
    Task<IntegrationIdentity?> ResolveDefaultActiveAsync(CancellationToken ct);
    Task<CreatedIntegrationKey?> CreateAsync(CreateIntegrationKeyRequest request, CancellationToken ct);
    Task<IReadOnlyList<IntegrationKeyItem>> ListAsync(CancellationToken ct);
    Task<bool> RevokeAsync(Guid id, CancellationToken ct);
}
