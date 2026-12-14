using Khabarwa.Application.Contracts.Integration;

namespace Khabarwa.Application.Services;

public interface IMcpKeyService
{
    Task<IReadOnlyList<McpAccessKeyItem>> ListAsync(CancellationToken ct);
    Task<CreatedMcpKey?> CreateAsync(CreateMcpKeyRequest request, CancellationToken ct);
    Task<McpAccessKeyItem?> UpdateAccessAsync(Guid id, UpdateMcpKeyAccessRequest request, CancellationToken ct);
    Task<bool> RevokeAsync(Guid id, CancellationToken ct);
    Task<VerifyMcpCallerResponse> VerifyCallerAsync(string callerSecret, CancellationToken ct);
    Task<VerifyMcpCallerResponse> VerifyByIdAsync(Guid id, CancellationToken ct);
}
