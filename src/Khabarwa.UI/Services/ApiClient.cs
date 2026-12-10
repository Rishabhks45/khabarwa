using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Khabarwa.Application.Contracts;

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

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(HealthResponse))]
internal sealed partial class ApiJsonContext : JsonSerializerContext;
