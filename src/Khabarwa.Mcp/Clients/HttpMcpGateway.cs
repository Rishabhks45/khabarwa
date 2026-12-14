using Khabarwa.Application.Contracts.Integration;
using Khabarwa.Application.Contracts.Masters;
using Khabarwa.Application.Contracts.News;
using Khabarwa.Application.Mcp;

namespace Khabarwa.Mcp.Clients;

public sealed class HttpMcpGateway(KhabarwaIntegrationClient client) : IMcpGateway
{
    public async Task<VerifyMcpCallerResponse> VerifyCallerAsync(string rawSecret, CancellationToken ct) =>
        Unwrap(await client.VerifyMcpCallerAsync(rawSecret, ct), "Failed to verify MCP caller key.");

    public async Task<IReadOnlyList<RegionItem>> GetDistrictsAsync(Guid? divisionId, CancellationToken ct) =>
        Unwrap(await client.GetDistrictsAsync(divisionId, ct), "Failed to fetch districts.");

    public async Task<IReadOnlyList<RegionItem>> GetRegionsByLevelAsync(string level, Guid? parentId, CancellationToken ct) =>
        Unwrap(await client.GetRegionsByLevelAsync(level, parentId, ct), $"Failed to fetch {level} regions.");

    public async Task<IReadOnlyList<CategoryItem>> GetCategoriesAsync(CancellationToken ct) =>
        Unwrap(await client.GetCategoriesAsync(ct), "Failed to fetch categories.");

    public async Task<DuplicateCheckResponse> CheckDuplicateAsync(DuplicateCheckRequest request, CancellationToken ct) =>
        Unwrap(await client.CheckDuplicateAsync(request, ct), "Failed to check duplicate news.");

    public async Task<(IngestedNews News, bool Replayed)> SubmitDraftAsync(
        string idempotencyKey,
        SaveArticleRequest article,
        CancellationToken ct)
    {
        var result = await client.SubmitDraftAsync(idempotencyKey, new IngestNewsRequest(article), ct);
        var news = Unwrap(result, "Failed to submit news draft.");
        return (news, result.Replayed);
    }

    public async Task<IngestedNews?> GetDraftStatusAsync(Guid articleId, CancellationToken ct)
    {
        var result = await client.GetDraftStatusAsync(articleId, ct);
        if (result.StatusCode == StatusCodes.Status404NotFound)
            return null;

        return Unwrap(result, "Failed to fetch draft status.");
    }

    private static T Unwrap<T>(ApiCallResult<T> result, string fallbackError)
    {
        if (result.IsSuccess && result.Data is not null)
            return result.Data;

        throw new McpUpstreamException(result.StatusCode, result.ErrorMessage ?? fallbackError);
    }
}
