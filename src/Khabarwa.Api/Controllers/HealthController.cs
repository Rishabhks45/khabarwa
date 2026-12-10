using Khabarwa.Application.Contracts;
using Khabarwa.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace Khabarwa.Api.Controllers;

[ApiController]
[Route("health")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class HealthController(IDatabaseReadiness database) : ControllerBase
{
    [HttpGet("live")]
    public ActionResult<HealthResponse> Live() => new HealthResponse("live");

    [HttpGet("ready")]
    public async Task<ActionResult<HealthResponse>> Ready(CancellationToken cancellationToken) =>
        await database.CanConnectAsync(cancellationToken)
            ? Ok(new HealthResponse("ready"))
            : StatusCode(StatusCodes.Status503ServiceUnavailable, new HealthResponse("not-ready"));
}
