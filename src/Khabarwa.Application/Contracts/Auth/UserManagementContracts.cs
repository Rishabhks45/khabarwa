using System.ComponentModel.DataAnnotations;

namespace Khabarwa.Application.Contracts.Auth;

public sealed record StaffUserDto(Guid Id, string Email, string DisplayName, bool IsActive, DateTimeOffset CreatedAt);
public sealed record StaffPage(IReadOnlyList<StaffUserDto> Items, int Total, int Page, int PageSize);
public sealed record CreateStaffRequest(
    [Required, EmailAddress, StringLength(254)] string Email,
    [Required, StringLength(120)] string DisplayName,
    [Required, StringLength(256, MinimumLength = 14)] string Password);
public sealed record UpdateStaffRequest(
    [Required, StringLength(120)] string DisplayName, bool IsActive);
public sealed record ResetStaffPasswordRequest([Required, StringLength(256, MinimumLength = 14)] string Password);
public sealed record ChangePasswordRequest(
    [Required, StringLength(256)] string CurrentPassword,
    [Required, StringLength(256, MinimumLength = 14)] string NewPassword);
public enum UserManagementResult { Success, NotFound, Conflict, InvalidCredentials }
