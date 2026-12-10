using Khabarwa.Application.Contracts.Auth;
using Khabarwa.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Khabarwa.Api.Controllers;

[ApiController]
[AllowAnonymous]
[EnableRateLimiting("auth")]
[Route("api/v1/auth")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PasswordRecoveryController(IPasswordRecoveryService recovery, IConfiguration config) : ControllerBase
{
    [HttpPost("forgot-password")]
    public async Task<IActionResult> Forgot(ForgotPasswordRequest request, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(config.GetConnectionString("DefaultConnection")))
            await recovery.RequestAsync(request.Email, ct);
        return Accepted();
    }

    [HttpPost("reset-password")]
    public async Task<IActionResult> Reset(CompletePasswordResetRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(config.GetConnectionString("DefaultConnection")))
            return BadRequest(new ProblemDetails { Title = "Reset link is invalid or expired." });
        return await recovery.CompleteAsync(request.Token, request.NewPassword, ct)
            ? NoContent() : BadRequest(new ProblemDetails { Title = "Reset link is invalid or expired." });
    }
}
