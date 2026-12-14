using Khabarwa.Application.Contracts.Integration;
using Khabarwa.Application.Contracts.Masters;
using Khabarwa.Application.Contracts.News;
using Khabarwa.Application.Mcp;
using Khabarwa.Application.Services;
using Microsoft.Extensions.Configuration;

namespace Khabarwa.Infrastructure.Services;

public sealed class InProcessMcpGateway(
    IMcpKeyService mcpKeys,
    IIntegrationKeyService integrationKeys,
    IMasterDataService masters,
    INewsIntegrationService news,
    IConfiguration configuration) : IMcpGateway
{
    private string? GetIntegrationApiKey() => configuration["KhabarwaMcp:IntegrationApiKey"]?.Trim();

    private async Task<IntegrationIdentity> AuthenticateIntegrationAsync(CancellationToken ct)
    {
        var secret = GetIntegrationApiKey();
        if (!string.IsNullOrWhiteSpace(secret))
        {
            return await integrationKeys.AuthenticateAsync(secret, ct)
                ?? throw new McpUpstreamException(403, "KhabarwaMcp:IntegrationApiKey is not authorized.");
        }

        return await integrationKeys.ResolveDefaultActiveAsync(ct)
            ?? throw new McpUpstreamException(403, "No active IntegrationApiKey with an active BackOfficeUser exists in database. Create one in /admin/integration.");
    }

    public async Task<VerifyMcpCallerResponse> VerifyCallerAsync(string rawSecret, CancellationToken ct)
    {
        var trimmed = rawSecret?.Trim() ?? "";
        try
        {
            return await mcpKeys.VerifyCallerAsync(trimmed, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new McpUpstreamException(500, SecretScrubber.ScrubException(ex, GetIntegrationApiKey(), trimmed));
        }
    }

    public Task<IReadOnlyList<RegionItem>> GetDistrictsAsync(Guid? divisionId, CancellationToken ct) =>
        masters.RegionsAsync(RegionLevel.District, divisionId, false, ct);

    public Task<IReadOnlyList<RegionItem>> GetRegionsByLevelAsync(string level, Guid? parentId, CancellationToken ct)
    {
        RegionLevel? regionLevel = level.ToLowerInvariant() switch
        {
            "state" => RegionLevel.State,
            "division" => RegionLevel.Division,
            "district" => RegionLevel.District,
            "subdivision" => RegionLevel.Subdivision,
            "block" => RegionLevel.Block,
            _ => null
        };

        if (regionLevel is null || parentId == Guid.Empty ||
            (regionLevel == RegionLevel.State && parentId.HasValue) ||
            (regionLevel != RegionLevel.State && !parentId.HasValue))
        {
            throw new McpUpstreamException(400, "Select a valid region level and its parent ID.");
        }

        return masters.RegionsAsync(regionLevel.Value, parentId, false, ct);
    }

    public Task<IReadOnlyList<CategoryItem>> GetCategoriesAsync(CancellationToken ct) =>
        masters.CategoriesAsync(false, ct);

    public async Task<DuplicateCheckResponse> CheckDuplicateAsync(DuplicateCheckRequest request, CancellationToken ct)
    {
        var result = await news.CheckDuplicatesAsync(request, ct);
        return result ?? throw new McpUpstreamException(400, "Invalid duplicate check request.");
    }

    public async Task<(IngestedNews News, bool Replayed)> SubmitDraftAsync(
        string idempotencyKey,
        SaveArticleRequest article,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            throw new McpUpstreamException(400, "Idempotency-Key is required.");

        try
        {
            var identity = await AuthenticateIntegrationAsync(ct);
            var (result, ingested) = await news.IngestAsync(identity, idempotencyKey, new IngestNewsRequest(article), ct);
            return result switch
            {
                IngestionResult.Created when ingested is not null => (ingested, false),
                IngestionResult.Replayed when ingested is not null => (ingested, true),
                IngestionResult.Conflict => throw new McpUpstreamException(409, "Duplicate article or idempotency key reused with different data."),
                IngestionResult.Forbidden => throw new McpUpstreamException(403, "Integration key is not authorized for draft ingestion."),
                _ => throw new McpUpstreamException(400, "Invalid article, source or classification.")
            };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (McpUpstreamException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new McpUpstreamException(500, SecretScrubber.ScrubException(ex, GetIntegrationApiKey()));
        }
    }

    public async Task<IngestedNews?> GetDraftStatusAsync(Guid articleId, CancellationToken ct)
    {
        try
        {
            var identity = await AuthenticateIntegrationAsync(ct);
            return await news.StatusAsync(identity, articleId, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (McpUpstreamException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new McpUpstreamException(500, SecretScrubber.ScrubException(ex, GetIntegrationApiKey()));
        }
    }
}
