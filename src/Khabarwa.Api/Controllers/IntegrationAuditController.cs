using Khabarwa.Application.Contracts.Integration;
using Khabarwa.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Khabarwa.Api.Controllers;
[ApiController]
[Authorize(Roles="SuperAdmin")]
[Route("api/v1/admin/integration")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class IntegrationAuditController(IIngestionAuditService audit) : ControllerBase
{
    [HttpGet("overview")]
    public Task<IntegrationOverview> Overview(CancellationToken ct)=>audit.OverviewAsync(ct);
    [HttpGet("logs")]
    public Task<IngestionLogPage> Logs([FromQuery]int page=1,[FromQuery]int? status=null,CancellationToken ct=default)=>audit.ListAsync(page,status,ct);
}
