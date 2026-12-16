using Khabarwa.Application.Contracts.Integration;
using Khabarwa.Application.Services;
using Khabarwa.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Khabarwa.Api.Controllers;

[ApiController]
[Authorize(Roles = "SuperAdmin")]
[Route("api/v1/admin/integration/mcp-keys")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class McpKeysController(IMcpKeyService mcpKeys) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<McpAccessKeyItem>> List(CancellationToken ct) =>
        mcpKeys.ListAsync(ct);

    [HttpPost]
    public async Task<IActionResult> Create(CreateMcpKeyRequest request, CancellationToken ct)
    {
        if (request.AccessMode is not McpKeyAccessMode mode || !Enum.IsDefined(mode))
            return BadRequest(new ProblemDetails { Title = "Explicit access mode (Draft or Publish) is required." });

        if (request.Permissions is McpKeyPermissions perms &&
            (perms == McpKeyPermissions.None || (perms & ~McpKeyPermissions.PublishDefault) != 0))
            return BadRequest(new ProblemDetails { Title = "Select at least one valid MCP access permission." });

        var result = await mcpKeys.CreateAsync(request, ct);
        return result is null
            ? BadRequest(new ProblemDetails { Title = "Valid MCP key settings are required." })
            : StatusCode(201, result);
    }

    [HttpPut("{id:guid}/access")]
    public async Task<IActionResult> UpdateAccess(Guid id, UpdateMcpKeyAccessRequest request, CancellationToken ct)
    {
        if (!Enum.IsDefined(request.AccessMode))
            return BadRequest(new ProblemDetails { Title = "Valid access mode is required." });

        if (request.Permissions is McpKeyPermissions perms &&
            (perms == McpKeyPermissions.None || (perms & ~McpKeyPermissions.PublishDefault) != 0))
            return BadRequest(new ProblemDetails { Title = "Select at least one valid MCP access permission." });

        var updated = await mcpKeys.UpdateAccessAsync(id, request, ct);
        return updated is null ? NotFound() : Ok(updated);
    }

    [HttpPost("{id:guid}/revoke")]
    public async Task<IActionResult> Revoke(Guid id, CancellationToken ct) =>
        await mcpKeys.RevokeAsync(id, ct) ? NoContent() : NotFound();
}
