using Khabarwa.Application.Contracts.Auth;

namespace Khabarwa.Application.Services;

public interface IUserManagementService
{
    Task<AuthUser?> GetProfileAsync(Guid id, CancellationToken ct);
    Task<AuthUser?> UpdateProfileAsync(Guid id, UpdateProfileRequest request, CancellationToken ct);
    Task<StaffPage> ListAsync(string? search, int page, int pageSize, CancellationToken ct);
    Task<(UserManagementResult Result, StaffUserDto? User)> CreateAsync(CreateStaffRequest request, CancellationToken ct);
    Task<UserManagementResult> UpdateAsync(Guid id, UpdateStaffRequest request, CancellationToken ct);
    Task<UserManagementResult> ResetPasswordAsync(Guid id, ResetStaffPasswordRequest request, CancellationToken ct);
    Task<UserManagementResult> ChangePasswordAsync(Guid id, ChangePasswordRequest request, CancellationToken ct);
}
