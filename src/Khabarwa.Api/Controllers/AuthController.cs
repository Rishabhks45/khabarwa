using Khabarwa.Application.Contracts.Auth;
using Khabarwa.Application.Services;
using Khabarwa.Infrastructure.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Khabarwa.Api.Controllers;

[ApiController]
[Route("api/v1/auth")]
[AllowAnonymous]
[EnableRateLimiting("auth")]
public sealed class AuthController(IAuthService auth, JwtOptions jwt, IConfiguration configuration) : ControllerBase
{
    private bool IsConfigured => !string.IsNullOrWhiteSpace(jwt.SigningKey) &&
        !string.IsNullOrWhiteSpace(configuration.GetConnectionString("DefaultConnection"));

    [HttpPost("login")]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request, CancellationToken ct)
    {
        if (!IsConfigured) return StatusCode(StatusCodes.Status503ServiceUnavailable);
        var result = await auth.LoginAsync(request, ct);
        return result is null ? Unauthorized() : Ok(result);
    }

    [HttpPost("refresh")]
    public async Task<ActionResult<AuthResponse>> Refresh(RefreshRequest request, CancellationToken ct)
    {
        if (!IsConfigured) return StatusCode(StatusCodes.Status503ServiceUnavailable);
        var result = await auth.RefreshAsync(request.RefreshToken, ct);
        return result is null ? Unauthorized() : Ok(result);
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(RefreshRequest request, CancellationToken ct)
    {
        if (!IsConfigured) return StatusCode(StatusCodes.Status503ServiceUnavailable);
        await auth.LogoutAsync(request.RefreshToken, ct);
        return NoContent();
    }
}
