using System.ComponentModel.DataAnnotations;

namespace Khabarwa.Application.Contracts.Auth;

public sealed record LoginRequest(
    [Required, EmailAddress, StringLength(254)] string Email,
    [Required, StringLength(256)] string Password);
public sealed record RefreshRequest([Required, StringLength(256)] string RefreshToken);
public sealed record AuthUser(Guid Id, string Email, string DisplayName, string Role);
public sealed record AuthResponse(string AccessToken, string RefreshToken, DateTimeOffset AccessTokenExpiresAt, AuthUser User);
