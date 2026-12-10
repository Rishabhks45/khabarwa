using Khabarwa.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Khabarwa.Api.Controllers;
[ApiController]
[Authorize(Roles="SuperAdmin")]
[Route("api/v1/admin/analytics")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class AnalyticsController(IAnalyticsService analytics):ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Report([FromQuery]int days=30,CancellationToken ct=default)
    {
        if(days is not (7 or 30 or 90))return BadRequest(new ProblemDetails{Title="Supported periods are 7, 30 and 90 days."});
        return Ok(await analytics.ReportAsync(days,ct));
    }
}
