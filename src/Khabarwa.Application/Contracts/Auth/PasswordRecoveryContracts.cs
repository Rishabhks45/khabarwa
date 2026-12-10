using System.ComponentModel.DataAnnotations;

namespace Khabarwa.Application.Contracts.Auth;

public sealed record ForgotPasswordRequest([Required, EmailAddress, StringLength(254)] string Email);
public sealed record CompletePasswordResetRequest(
    [Required, StringLength(2048)] string Token,
    [Required, StringLength(256, MinimumLength = 14)] string NewPassword);
