using Khabarwa.Application.Contracts.Auth;
using Khabarwa.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Khabarwa.Api.Controllers;

[ApiController]
[Authorize(Roles = "SuperAdmin,BackOfficeUser")]
[Route("api/v1/account")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AccountController(IUserManagementService users) : ControllerBase
{
    [HttpPost("change-password")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var id)) return Unauthorized();
        var result = await users.ChangePasswordAsync(id, request, ct);
        return result switch
        {
            UserManagementResult.Success => NoContent(),
            UserManagementResult.InvalidCredentials => BadRequest(new ProblemDetails { Title = "Current password is incorrect." }),
            _ => Unauthorized()
        };
    }
}
