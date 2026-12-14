using Khabarwa.Application.Contracts.Integration;
using Khabarwa.Application.Contracts.Masters;
using Khabarwa.Application.Contracts.News;

namespace Khabarwa.Application.Mcp;

public sealed class McpUpstreamException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

public interface IMcpGateway
{
    Task<VerifyMcpCallerResponse> VerifyCallerAsync(string rawSecret, CancellationToken ct);
    Task<IReadOnlyList<RegionItem>> GetDistrictsAsync(Guid? divisionId, CancellationToken ct);
    Task<IReadOnlyList<RegionItem>> GetRegionsByLevelAsync(string level, Guid? parentId, CancellationToken ct);
    Task<IReadOnlyList<CategoryItem>> GetCategoriesAsync(CancellationToken ct);
    Task<DuplicateCheckResponse> CheckDuplicateAsync(DuplicateCheckRequest request, CancellationToken ct);
    Task<(IngestedNews News, bool Replayed)> SubmitDraftAsync(string idempotencyKey, SaveArticleRequest article, CancellationToken ct);
    Task<IngestedNews?> GetDraftStatusAsync(Guid articleId, CancellationToken ct);
}
