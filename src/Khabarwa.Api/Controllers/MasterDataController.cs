using Khabarwa.Application.Contracts.Masters;
using Khabarwa.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Khabarwa.Api.Controllers;

[ApiController]
[Route("api/v1/masters")]
[AllowAnonymous]
public sealed class MasterDataController(IMasterDataService masters) : ControllerBase
{
    [HttpGet("regions/{level}")]
    public async Task<ActionResult<IReadOnlyList<RegionItem>>> Regions(RegionLevel level, [FromQuery] Guid? parentId, CancellationToken ct)
    {
        if (!Enum.IsDefined(level)) return BadRequest();
        return Ok(await masters.RegionsAsync(level, parentId, false, ct));
    }

    [HttpGet("categories")]
    public Task<IReadOnlyList<CategoryItem>> Categories(CancellationToken ct) => masters.CategoriesAsync(false, ct);
}

[ApiController]
[Authorize(Roles = "SuperAdmin")]
[Route("api/v1/admin/masters")]
public sealed class AdminMasterDataController(IMasterDataService masters) : ControllerBase
{
    [HttpGet("regions/{level}")]
    public async Task<ActionResult<IReadOnlyList<RegionItem>>> Regions(RegionLevel level, [FromQuery] Guid? parentId, CancellationToken ct)
    {
        if (!Enum.IsDefined(level)) return BadRequest();
        return Ok(await masters.RegionsAsync(level, parentId, true, ct));
    }

    [HttpPost("regions/{level}")]
    public Task<IActionResult> CreateRegion(RegionLevel level, RegionRequest request, CancellationToken ct) => SaveRegion(level, null, request, ct);

    [HttpPut("regions/{level}/{id:guid}")]
    public Task<IActionResult> UpdateRegion(RegionLevel level, Guid id, RegionRequest request, CancellationToken ct) => SaveRegion(level, id, request, ct);

    [HttpGet("categories")]
    public Task<IReadOnlyList<CategoryItem>> Categories(CancellationToken ct) => masters.CategoriesAsync(true, ct);

    [HttpPost("categories")]
    public Task<IActionResult> CreateCategory(CategoryRequest request, CancellationToken ct) => SaveCategory(null, request, ct);

    [HttpPut("categories/{id:guid}")]
    public Task<IActionResult> UpdateCategory(Guid id, CategoryRequest request, CancellationToken ct) => SaveCategory(id, request, ct);

    private async Task<IActionResult> SaveRegion(RegionLevel level, Guid? id, RegionRequest request, CancellationToken ct)
    {
        if (!Enum.IsDefined(level)) return BadRequest();
        var result = await masters.SaveRegionAsync(level, id, request, ct);
        return Respond(result.Result, result.Item, id.HasValue);
    }
    private async Task<IActionResult> SaveCategory(Guid? id, CategoryRequest request, CancellationToken ct)
    {
        var result = await masters.SaveCategoryAsync(id, request, ct);
        return Respond(result.Result, result.Item, id.HasValue);
    }
    private IActionResult Respond(MasterResult result, object? item, bool update) => result switch
    {
        MasterResult.Success => StatusCode(update ? 200 : 201, item),
        MasterResult.NotFound => NotFound(),
        MasterResult.Conflict => Conflict(new ProblemDetails { Title = "Slug already exists in this scope." }),
        _ => BadRequest(new ProblemDetails { Title = "Invalid parent or parent change." })
    };
}
