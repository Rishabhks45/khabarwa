using Khabarwa.Application.Contracts.Integration;
using Khabarwa.Application.Contracts.Masters;
using Khabarwa.Application.Contracts.News;
using Khabarwa.Application.Contracts.Social;
using Khabarwa.Application.Mcp;

namespace Khabarwa.Mcp.Clients;

public sealed class HttpMcpGateway(KhabarwaIntegrationClient client) : IMcpGateway
{
    private const string HostedOnlyMessage = "Use the hosted /mcp endpoint for full Maker–Checker, media, and publish tools.";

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

    public Task<IReadOnlyList<ResolvedRegionMatch>> ResolveRegionAsync(string query, int limit, CancellationToken ct) =>
        throw new McpUpstreamException(StatusCodes.Status501NotImplemented, HostedOnlyMessage);

    public Task<IReadOnlyList<McpMediaSummary>> SearchMediaAsync(string? query, int limit, CancellationToken ct) =>
        throw new McpUpstreamException(StatusCodes.Status501NotImplemented, HostedOnlyMessage);

    public Task<McpMediaSummary> UploadMediaAsync(UploadMcpMediaRequest request, CancellationToken ct) =>
        throw new McpUpstreamException(StatusCodes.Status501NotImplemented, HostedOnlyMessage);

    public async Task<McpDraftStatusResult?> GetDraftDetailStatusAsync(Guid articleId, CancellationToken ct)
    {
        var status = await GetDraftStatusAsync(articleId, ct);
        return status is null
            ? null
            : new McpDraftStatusResult(status.NewsId, status.Status, status.Slug, status.Version, status.PublicUrl, null, null);
    }

    public Task<IReadOnlyList<McpDraftSummary>> ListMyDraftsAsync(string? status, int limit, CancellationToken ct) =>
        throw new McpUpstreamException(StatusCodes.Status501NotImplemented, HostedOnlyMessage);

    public Task<IngestedNews> UpdateDraftAsync(Guid articleId, SaveArticleRequest article, CancellationToken ct) =>
        throw new McpUpstreamException(StatusCodes.Status501NotImplemented, HostedOnlyMessage);

    public Task<IReadOnlyList<McpRecentArticleSummary>> SearchRecentArticlesAsync(
        string? query,
        Guid? districtId,
        Guid? categoryId,
        int hours,
        int limit,
        CancellationToken ct) =>
        throw new McpUpstreamException(StatusCodes.Status501NotImplemented, HostedOnlyMessage);

    public Task<IReadOnlyList<McpDraftSummary>> ListPendingDraftsAsync(
        Guid? districtId,
        Guid? categoryId,
        int limit,
        CancellationToken ct) =>
        throw new McpUpstreamException(StatusCodes.Status501NotImplemented, HostedOnlyMessage);

    public Task<McpDraftDetail?> GetPendingDraftDetailAsync(Guid articleId, CancellationToken ct) =>
        throw new McpUpstreamException(StatusCodes.Status501NotImplemented, HostedOnlyMessage);

    public Task<McpWorkflowActionResult> PublishVerifiedDraftAsync(
        McpCallerContext caller,
        Guid articleId,
        int version,
        string verificationNote,
        Guid? featuredMediaId,
        ArticleTranslation? english,
        FacebookPostDraftInput? facebookPost,
        CancellationToken ct) =>
        throw new McpUpstreamException(StatusCodes.Status501NotImplemented, HostedOnlyMessage);

    public Task<McpWorkflowActionResult> RejectDraftAsync(
        McpCallerContext caller,
        Guid articleId,
        int version,
        string reason,
        CancellationToken ct) =>
        throw new McpUpstreamException(StatusCodes.Status501NotImplemented, HostedOnlyMessage);

    public Task<McpEnglishTranslationState?> GetEnglishTranslationAsync(McpCallerContext caller, Guid articleId, CancellationToken ct) =>
        throw new McpUpstreamException(StatusCodes.Status501NotImplemented, HostedOnlyMessage);

    public Task<McpEnglishTranslationState> SaveEnglishTranslationAsync(
        McpCallerContext caller,
        Guid articleId,
        SaveTranslationRequest request,
        CancellationToken ct) =>
        throw new McpUpstreamException(StatusCodes.Status501NotImplemented, HostedOnlyMessage);

    public Task<IReadOnlyList<McpSocialAccountSummary>> ListSocialAccountsAsync(CancellationToken ct) =>
        throw new McpUpstreamException(StatusCodes.Status501NotImplemented, HostedOnlyMessage);

    public Task<McpSocialPostSummary> SaveFacebookPostDraftAsync(
        McpCallerContext caller,
        Guid articleId,
        FacebookPostDraftInput input,
        CancellationToken ct) =>
        throw new McpUpstreamException(StatusCodes.Status501NotImplemented, HostedOnlyMessage);

    public Task<IReadOnlyList<McpSocialPostSummary>> ListSocialPostsAsync(
        Guid? articleId,
        string? status,
        int limit,
        CancellationToken ct) =>
        throw new McpUpstreamException(StatusCodes.Status501NotImplemented, HostedOnlyMessage);

    public Task<McpSocialPostSummary> PublishSocialPostAsync(
        McpCallerContext caller,
        Guid socialPostId,
        CancellationToken ct) =>
        throw new McpUpstreamException(StatusCodes.Status501NotImplemented, HostedOnlyMessage);

    public Task<BulkNewsWorkflowResult> BulkPublishDraftsAsync(
        McpCallerContext caller,
        bool publish,
        IReadOnlyList<Guid>? articleIds,
        Guid? districtId,
        Guid? categoryId,
        string note,
        int limit,
        CancellationToken ct) =>
        throw new McpUpstreamException(StatusCodes.Status501NotImplemented, HostedOnlyMessage);

    public Task<BulkSocialResult> PrepareAllFacebookPostsAsync(
        McpCallerContext caller,
        Guid? accountId,
        bool linkInComment,
        int limit,
        CancellationToken ct) =>
        throw new McpUpstreamException(StatusCodes.Status501NotImplemented, HostedOnlyMessage);

    public Task<BulkSocialResult> PublishAllSocialPostsAsync(
        McpCallerContext caller,
        IReadOnlyList<Guid>? socialPostIds,
        string? platform,
        int limit,
        CancellationToken ct) =>
        throw new McpUpstreamException(StatusCodes.Status501NotImplemented, HostedOnlyMessage);

    private static T Unwrap<T>(ApiCallResult<T> result, string fallbackError)
    {
        if (result.IsSuccess && result.Data is not null)
            return result.Data;

        throw new McpUpstreamException(result.StatusCode, result.ErrorMessage ?? fallbackError);
    }
}
