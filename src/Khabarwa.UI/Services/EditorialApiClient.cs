using System.Net.Http.Headers;
using System.Net.Http.Json;
using Khabarwa.Application.Contracts.Auth;
using Khabarwa.UI.Auth;

namespace Khabarwa.UI.Services;

public sealed class EditorialApiClient(HttpClient http, SessionAuthenticationStateProvider auth)
{
    public async Task<AuthUser?> GetMeAsync(CancellationToken ct = default)
    {
        var accessToken = await auth.GetAccessTokenAsync(ct);
        if (accessToken is null) return null;
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/v1/auth/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await http.SendAsync(request, ct);
        if (response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
            return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.AuthUser, ct);
    }
}
