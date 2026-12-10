using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Khabarwa.Application.Contracts;
using Khabarwa.Application.Contracts.Auth;
using Khabarwa.Application.Contracts.Dashboard;
using Khabarwa.Application.Contracts.Masters;

namespace Khabarwa.UI.Services;

public sealed class ApiClient(HttpClient httpClient)
{
    public async Task<bool> IsApiLiveAsync(CancellationToken cancellationToken)
    {
        using var response = await httpClient.GetAsync("health/live", cancellationToken);
        return response.StatusCode == HttpStatusCode.OK
            && (await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.HealthResponse, cancellationToken))?.Status == "live";
    }
    public async Task RequestPasswordResetAsync(string email, CancellationToken ct = default)
    {
        using var response = await httpClient.PostAsJsonAsync("api/v1/auth/forgot-password", new ForgotPasswordRequest(email), ApiJsonContext.Default.ForgotPasswordRequest, ct);
        response.EnsureSuccessStatusCode();
    }

    public async Task<bool> CompletePasswordResetAsync(string token, string password, CancellationToken ct = default)
    {
        using var response = await httpClient.PostAsJsonAsync("api/v1/auth/reset-password", new CompletePasswordResetRequest(token, password), ApiJsonContext.Default.CompletePasswordResetRequest, ct);
        if (response.StatusCode == HttpStatusCode.BadRequest) return false;
        response.EnsureSuccessStatusCode();
        return true;
    }
}

[JsonSourceGenerationOptions(System.Text.Json.JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(HealthResponse))]
[JsonSerializable(typeof(LoginRequest))]
[JsonSerializable(typeof(RefreshRequest))]
[JsonSerializable(typeof(AuthResponse))]
[JsonSerializable(typeof(AuthUser))]
[JsonSerializable(typeof(StaffPage))]
[JsonSerializable(typeof(StaffUserDto))]
[JsonSerializable(typeof(CreateStaffRequest))]
[JsonSerializable(typeof(UpdateStaffRequest))]
[JsonSerializable(typeof(ResetStaffPasswordRequest))]
[JsonSerializable(typeof(ChangePasswordRequest))]
[JsonSerializable(typeof(ForgotPasswordRequest))]
[JsonSerializable(typeof(CompletePasswordResetRequest))]
[JsonSerializable(typeof(List<RegionItem>))]
[JsonSerializable(typeof(List<CategoryItem>))]
[JsonSerializable(typeof(RegionRequest))]
[JsonSerializable(typeof(CategoryRequest))]
[JsonSerializable(typeof(EditorialOverview))]
[JsonSerializable(typeof(UpdateProfileRequest))]
internal sealed partial class ApiJsonContext : JsonSerializerContext;
