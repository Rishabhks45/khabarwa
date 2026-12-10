using Khabarwa.Application.Contracts.Auth;
using Khabarwa.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Khabarwa.Api.Controllers;

[ApiController]
[Authorize(Roles = "SuperAdmin")]
[Route("api/v1/admin/users")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class UsersController(IUserManagementService users) : ControllerBase
{
    [HttpGet]
    public Task<StaffPage> List([FromQuery] string? search, [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        users.ListAsync(search, page, pageSize, ct);

    [HttpPost]
    public async Task<ActionResult<StaffUserDto>> Create(CreateStaffRequest request, CancellationToken ct)
    {
        var result = await users.CreateAsync(request, ct);
        if (result.Result == UserManagementResult.Conflict) return Conflict(new ProblemDetails { Title = "Email already exists." });
        return StatusCode(StatusCodes.Status201Created, result.User);
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, UpdateStaffRequest request, CancellationToken ct) =>
        await users.UpdateAsync(id, request, ct) == UserManagementResult.Success ? NoContent() : NotFound();

    [HttpPost("{id:guid}/reset-password")]
    public async Task<IActionResult> ResetPassword(Guid id, ResetStaffPasswordRequest request, CancellationToken ct) =>
        await users.ResetPasswordAsync(id, request, ct) == UserManagementResult.Success ? NoContent() : NotFound();
}
