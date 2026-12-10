using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Khabarwa.Application.Contracts;
using Khabarwa.Application.Contracts.Auth;

namespace Khabarwa.UI.Services;

public sealed class ApiClient(HttpClient httpClient)
{
    public async Task<bool> IsApiLiveAsync(CancellationToken cancellationToken)
    {
        using var response = await httpClient.GetAsync("health/live", cancellationToken);
        return response.StatusCode == HttpStatusCode.OK
            && (await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.HealthResponse, cancellationToken))?.Status == "live";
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
internal sealed partial class ApiJsonContext : JsonSerializerContext;
