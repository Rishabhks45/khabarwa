using Khabarwa.Api.Auth;
using Khabarwa.Application.Contracts.Integration;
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
public sealed class McpIntegrationController(IMcpKeyService mcpKeys) : ControllerBase
{
    [HttpPost("mcp/verify-caller")]
    [RequestSizeLimit(4096)]
    public async Task<ActionResult<VerifyMcpCallerResponse>> VerifyCaller(VerifyMcpCallerRequest request, CancellationToken ct) =>
        Ok(await mcpKeys.VerifyCallerAsync(request.CallerSecret, ct));
}
