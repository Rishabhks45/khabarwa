using Khabarwa.Application.Contracts.Integration;
using Khabarwa.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Khabarwa.Api.Controllers;

[ApiController]
[Authorize(Roles = "SuperAdmin")]
[Route("api/v1/admin/integration/keys")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class IntegrationKeysController(IIntegrationKeyService keys) : ControllerBase
{
    [HttpGet] public Task<IReadOnlyList<IntegrationKeyItem>> List(CancellationToken ct) => keys.ListAsync(ct);
    [HttpPost]
    public async Task<IActionResult> Create(CreateIntegrationKeyRequest request, CancellationToken ct)
    {
        var result = await keys.CreateAsync(request, ct);
        return result is null ? BadRequest(new ProblemDetails { Title = "An active BackOfficeUser and valid key settings are required." }) : StatusCode(201, result);
    }
    [HttpPost("{id:guid}/revoke")]
    public async Task<IActionResult> Revoke(Guid id, CancellationToken ct) => await keys.RevokeAsync(id, ct) ? NoContent() : NotFound();
}
