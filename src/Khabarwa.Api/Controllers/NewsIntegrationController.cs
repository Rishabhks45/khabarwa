using Khabarwa.Api.Auth;
using Khabarwa.Application.Contracts.Integration;
using Khabarwa.Application.Contracts.Masters;
using Khabarwa.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Khabarwa.Api.Controllers;

[ApiController]
[Authorize(AuthenticationSchemes = IntegrationKeyHandler.SchemeName)]
[EnableRateLimiting("integration")]
[Route("api/v1/integration")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class NewsIntegrationController(INewsIntegrationService news, IMasterDataService masters) : ControllerBase
{
    private IntegrationIdentity Identity => new(Guid.Parse(User.FindFirst("integration_key_id")!.Value), Guid.Parse(User.FindFirst("integration_owner_id")!.Value));

    [HttpGet("regions")]
    public Task<IReadOnlyList<RegionItem>> Regions([FromQuery] Guid? divisionId, CancellationToken ct) =>
        masters.RegionsAsync(RegionLevel.District, divisionId, false, ct);
    // Existing /regions remains backward compatible. Child discovery requires a parent
    // to prevent unbounded lower-level queries and ambiguous geographical matching.
    [HttpGet("regions/{level}")]
    public async Task<IActionResult> RegionHierarchy(string level,[FromQuery] Guid? parentId,CancellationToken ct)
    {
        RegionLevel? regionLevel=level.ToLowerInvariant() switch
        {
            "state"=>RegionLevel.State,"division"=>RegionLevel.Division,"district"=>RegionLevel.District,
            "subdivision"=>RegionLevel.Subdivision,"block"=>RegionLevel.Block,_=>null
        };
        if(regionLevel is null||parentId==Guid.Empty||
            (regionLevel==RegionLevel.State&&parentId.HasValue)||
            (regionLevel!=RegionLevel.State&&!parentId.HasValue))
            return BadRequest(new ProblemDetails{Title="Select a valid region level and its parent ID."});
        return Ok(await masters.RegionsAsync(regionLevel.Value,parentId,false,ct));
    }

    [HttpGet("categories")]
    public Task<IReadOnlyList<CategoryItem>> Categories(CancellationToken ct) => masters.CategoriesAsync(false, ct);

    [HttpPost("news/check-duplicate")]
    public async Task<IActionResult> Check(DuplicateCheckRequest request, CancellationToken ct)
    {
        var result = await news.CheckDuplicatesAsync(request, ct);
        return result is null ? BadRequest() : Ok(result);
    }
    [HttpPost("news/ingest")]
    [TypeFilter(typeof(IngestionAuditFilter))]
    [RequestSizeLimit(512 * 1024)]
    public async Task<IActionResult> Ingest([FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, IngestNewsRequest request, CancellationToken ct)
    {
        if (!Request.Headers.TryGetValue("Idempotency-Key", out var values) || values.Count != 1 || string.IsNullOrWhiteSpace(idempotencyKey))
            return BadRequest(new ProblemDetails { Title = "Idempotency-Key is required." });
        var result = await news.IngestAsync(Identity, idempotencyKey, request, ct);
        return result.Result switch
        {
            IngestionResult.Created => StatusCode(201, result.News),
            IngestionResult.Replayed => Ok(result.News),
            IngestionResult.Conflict => Conflict(new ProblemDetails { Title = "Duplicate article or idempotency key reused with different data." }),
            IngestionResult.Forbidden => Forbid(IntegrationKeyHandler.SchemeName),
            _ => BadRequest(new ProblemDetails { Title = "Invalid article, source or classification." })
        };
    }
    [HttpGet("news/{id:guid}/status")]
    public async Task<IActionResult> Status(Guid id, CancellationToken ct)
    {
        var result = await news.StatusAsync(Identity, id, ct);
        return result is null ? NotFound() : Ok(result);
    }
    [HttpGet("news/recent")]
    public Task<IReadOnlyList<IngestedNews>> Recent(CancellationToken ct) => news.RecentAsync(Identity, ct);
}
