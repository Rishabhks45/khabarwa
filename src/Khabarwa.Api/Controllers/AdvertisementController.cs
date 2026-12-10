using Khabarwa.Application.Contracts.Advertising;
using Khabarwa.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Khabarwa.Api.Controllers;
[ApiController]
[Authorize(Roles="SuperAdmin")]
[Route("api/v1/admin/advertisements")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class AdvertisementController(IAdvertisementService ads):ControllerBase
{
    [HttpGet("placements")]public Task<IReadOnlyList<AdvertisementPlacementItem>> List(CancellationToken ct)=>ads.ListAsync(ct);
    [HttpGet("settings")]public AdvertisementSettings Settings()=>ads.Settings();
    [HttpPut("placements/{key}")]
    public async Task<IActionResult> Save(string key,SaveAdvertisementRequest request,CancellationToken ct)
    {
        var result=await ads.SaveAsync(key,request,ct);
        return result.Result switch
        {
            AdvertisementResult.Success=>Ok(result.Item),
            AdvertisementResult.NotFound=>NotFound(),
            AdvertisementResult.Conflict=>Conflict(new ProblemDetails{Title="Placement changed. Reload before saving."}),
            _=>BadRequest(new ProblemDetails{Title="Invalid campaign, placement content, date range or ad unit."})
        };
    }
}
[ApiController]
[AllowAnonymous]
[Route("api/v1/advertisements")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class PublicAdvertisementController(IAdvertisementService ads):ControllerBase
{
    [HttpGet("active")]public Task<IReadOnlyList<PublicAdvertisement>> Active(CancellationToken ct)=>ads.ActiveAsync(ct);
}
