using Khabarwa.Application.Contracts.Settings;
using Khabarwa.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Khabarwa.Api.Controllers;
[ApiController]
[AllowAnonymous]
[Route("api/v1/grievances")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class PublicGrievanceController(IGrievanceService service):ControllerBase
{
    [HttpGet("availability")]
    public async Task<IActionResult> Availability(CancellationToken ct)=>Ok(new {enabled=await service.EnabledAsync(ct)});
    [HttpPost]
    [RequestSizeLimit(32768)]
    [EnableRateLimiting("grievance-submit")]
    public async Task<IActionResult> Submit(SubmitGrievanceRequest request,CancellationToken ct)
    {
        var result=await service.SubmitAsync(request,ct);
        return result.Result switch{GrievanceResult.Success=>StatusCode(201,result.Receipt),GrievanceResult.Disabled=>StatusCode(503),_=>BadRequest()};
    }
    [HttpPost("track")]
    [RequestSizeLimit(4096)]
    [EnableRateLimiting("grievance-track")]
    public async Task<IActionResult> Track(TrackGrievanceRequest request,CancellationToken ct)
    {
        var result=await service.TrackAsync(request.Reference,ct);
        return result is null?NotFound():Ok(result);
    }
}
[ApiController]
[Authorize(Roles="SuperAdmin")]
[Route("api/v1/admin/grievances")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class GrievanceController(IGrievanceService service):ControllerBase
{
    private Guid Actor=>Guid.Parse(User.FindFirst("sub")!.Value);
    [HttpGet]public Task<GrievancePage> List([FromQuery]int page=1,[FromQuery]string? status=null,CancellationToken ct=default)=>service.ListAsync(page,status,ct);
    [HttpGet("{id:guid}/history")]public Task<IReadOnlyList<GrievanceEventItem>> History(Guid id,CancellationToken ct)=>service.HistoryAsync(id,ct);
    [HttpPost("{id:guid}/resolve")]
    public async Task<IActionResult> Resolve(Guid id,ResolveGrievanceRequest request,CancellationToken ct)=>Respond(await service.ResolveAsync(id,Actor,request,ct));
    [HttpPost("articles/{id:guid}/corrections")]
    public async Task<IActionResult> Correct(Guid id,AddCorrectionRequest request,CancellationToken ct)=>Respond(await service.CorrectAsync(id,Actor,request,ct));
    private IActionResult Respond(GrievanceResult result)=>result switch
    {
        GrievanceResult.Success=>NoContent(),GrievanceResult.Conflict=>Conflict(),GrievanceResult.NotFound=>NotFound(),GrievanceResult.Forbidden=>Forbid(),_=>BadRequest()
    };
}
