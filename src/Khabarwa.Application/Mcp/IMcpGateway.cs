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

    Task<IReadOnlyList<ResolvedRegionMatch>> ResolveRegionAsync(string query, int limit, CancellationToken ct);
    Task<IReadOnlyList<McpMediaSummary>> SearchMediaAsync(string? query, int limit, CancellationToken ct);
    Task<McpMediaSummary> UploadMediaAsync(UploadMcpMediaRequest request, CancellationToken ct);
    Task<McpDraftStatusResult?> GetDraftDetailStatusAsync(Guid articleId, CancellationToken ct);
    Task<IReadOnlyList<McpDraftSummary>> ListMyDraftsAsync(string? status, int limit, CancellationToken ct);
    Task<IngestedNews> UpdateDraftAsync(Guid articleId, SaveArticleRequest article, CancellationToken ct);
    Task<IReadOnlyList<McpRecentArticleSummary>> SearchRecentArticlesAsync(string? query, Guid? districtId, Guid? categoryId, int hours, int limit, CancellationToken ct);
    Task<IReadOnlyList<McpDraftSummary>> ListPendingDraftsAsync(Guid? districtId, Guid? categoryId, int limit, CancellationToken ct);
    Task<McpDraftDetail?> GetPendingDraftDetailAsync(Guid articleId, CancellationToken ct);
    Task<McpWorkflowActionResult> PublishVerifiedDraftAsync(McpCallerContext caller, Guid articleId, int version, string verificationNote, Guid? featuredMediaId, CancellationToken ct);
    Task<McpWorkflowActionResult> RejectDraftAsync(McpCallerContext caller, Guid articleId, int version, string reason, CancellationToken ct);
}
