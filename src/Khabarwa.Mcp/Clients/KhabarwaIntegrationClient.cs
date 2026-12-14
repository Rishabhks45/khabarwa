using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Khabarwa.Application.Contracts.Integration;
using Khabarwa.Application.Contracts.Masters;
using Khabarwa.Application.Mcp;
using Khabarwa.Mcp.Options;
using Microsoft.Extensions.Options;

namespace Khabarwa.Mcp.Clients;

public sealed record ApiCallResult<T>(
    bool IsSuccess,
    int StatusCode,
    T? Data,
    string? ErrorMessage,
    bool Replayed = false);

public sealed class KhabarwaIntegrationClient(
    IHttpClientFactory httpClientFactory,
    IOptionsMonitor<McpOptions> optionsMonitor)
{
    public const string HttpClientName = "KhabarwaApi";

    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = true
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: true));
        return options;
    }

    public Task<ApiCallResult<IReadOnlyList<RegionItem>>> GetDistrictsAsync(Guid? divisionId, CancellationToken ct)
    {
        var path = divisionId.HasValue
            ? $"api/v1/integration/regions?divisionId={divisionId.Value:D}"
            : "api/v1/integration/regions";
        return SendJsonAsync<IReadOnlyList<RegionItem>>(HttpMethod.Get, path, null, null, null, ct);
    }

    public Task<ApiCallResult<IReadOnlyList<RegionItem>>> GetRegionsByLevelAsync(string level, Guid? parentId, CancellationToken ct)
    {
        var encodedLevel = Uri.EscapeDataString(level);
        var path = parentId.HasValue
            ? $"api/v1/integration/regions/{encodedLevel}?parentId={parentId.Value:D}"
            : $"api/v1/integration/regions/{encodedLevel}";
        return SendJsonAsync<IReadOnlyList<RegionItem>>(HttpMethod.Get, path, null, null, null, ct);
    }

    public Task<ApiCallResult<IReadOnlyList<CategoryItem>>> GetCategoriesAsync(CancellationToken ct) =>
        SendJsonAsync<IReadOnlyList<CategoryItem>>(HttpMethod.Get, "api/v1/integration/categories", null, null, null, ct);

    public Task<ApiCallResult<DuplicateCheckResponse>> CheckDuplicateAsync(DuplicateCheckRequest request, CancellationToken ct) =>
        SendJsonAsync<DuplicateCheckResponse>(HttpMethod.Post, "api/v1/integration/news/check-duplicate", request, null, null, ct);

    public Task<ApiCallResult<IngestedNews>> SubmitDraftAsync(string idempotencyKey, IngestNewsRequest request, CancellationToken ct) =>
        SendJsonAsync<IngestedNews>(HttpMethod.Post, "api/v1/integration/news/ingest", request, idempotencyKey, null, ct);

    public Task<ApiCallResult<IngestedNews>> GetDraftStatusAsync(Guid id, CancellationToken ct) =>
        SendJsonAsync<IngestedNews>(HttpMethod.Get, $"api/v1/integration/news/{id:D}/status", null, null, null, ct);

    public Task<ApiCallResult<VerifyMcpCallerResponse>> VerifyMcpCallerAsync(string callerSecret, CancellationToken ct) =>
        SendJsonAsync<VerifyMcpCallerResponse>(
            HttpMethod.Post,
            "api/v1/integration/mcp/verify-caller",
            new VerifyMcpCallerRequest(callerSecret),
            idempotencyKey: null,
            sensitiveRequestSecret: callerSecret,
            ct);

    private async Task<ApiCallResult<T>> SendJsonAsync<T>(
        HttpMethod method,
        string relativePath,
        object? body,
        string? idempotencyKey,
        string? sensitiveRequestSecret,
        CancellationToken ct)
    {
        var options = optionsMonitor.CurrentValue;
        if (!Uri.TryCreate(options.ApiBaseUrl?.Trim(), UriKind.Absolute, out var baseUri) ||
            baseUri.Scheme is not ("http" or "https") ||
            !string.IsNullOrEmpty(baseUri.UserInfo))
        {
            return new ApiCallResult<T>(false, 500, default,
                "Server configuration error: KhabarwaMcp:ApiBaseUrl must be a valid http or https URL without userinfo.");
        }

        if (string.IsNullOrWhiteSpace(options.IntegrationApiKey))
        {
            return new ApiCallResult<T>(false, 500, default,
                "Server configuration error: KhabarwaMcp:IntegrationApiKey is not configured.");
        }

        var normalizedBase = baseUri.AbsoluteUri.EndsWith('/')
            ? baseUri
            : new Uri(baseUri.AbsoluteUri + "/");
        var targetUri = new Uri(normalizedBase, relativePath);

        using var request = new HttpRequestMessage(method, targetUri);
        request.Headers.TryAddWithoutValidation("X-API-Key", options.IntegrationApiKey);
        if (!string.IsNullOrWhiteSpace(idempotencyKey))
            request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);

        if (body is not null)
            request.Content = JsonContent.Create(body, options: JsonOptions);

        var client = httpClientFactory.CreateClient(HttpClientName);
        if (options.HttpTimeoutSeconds > 0)
            client.Timeout = TimeSpan.FromSeconds(options.HttpTimeoutSeconds);

        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            var statusCode = (int)response.StatusCode;
            var rawBody = await response.Content.ReadAsStringAsync(ct);

            if (response.IsSuccessStatusCode)
            {
                if (string.IsNullOrWhiteSpace(rawBody))
                    return new ApiCallResult<T>(false, 502, default, "Upstream Khabarwa API returned an empty response body.");

                var data = JsonSerializer.Deserialize<T>(rawBody, JsonOptions);
                if (data is null)
                    return new ApiCallResult<T>(false, 502, default, "Upstream Khabarwa API returned an unreadable JSON payload.");

                var replayed = response.StatusCode == HttpStatusCode.OK;
                return new ApiCallResult<T>(true, statusCode, data, null, replayed);
            }

            var detail = ExtractSafeErrorDetail(rawBody, options.IntegrationApiKey, sensitiveRequestSecret);
            var message = statusCode switch
            {
                400 => string.IsNullOrEmpty(detail)
                    ? "Khabarwa API rejected the request (400 Bad Request)."
                    : $"Khabarwa API rejected the request (400 Bad Request): {detail}",
                401 => "Upstream integration API credential was rejected (401 Unauthorized).",
                403 => "Upstream integration API credential is forbidden or no longer authorized (403 Forbidden).",
                404 => string.IsNullOrEmpty(detail)
                    ? "Requested resource was not found (404 Not Found)."
                    : $"Requested resource was not found (404 Not Found): {detail}",
                409 => string.IsNullOrEmpty(detail)
                    ? "Conflict (409): Duplicate article or idempotency key reused with different payload."
                    : $"Conflict (409): {detail}",
                429 => FormatRateLimitMessage(response),
                _ => string.IsNullOrEmpty(detail)
                    ? $"Upstream Khabarwa API error ({statusCode})."
                    : $"Upstream Khabarwa API error ({statusCode}): {detail}"
            };

            return new ApiCallResult<T>(false, statusCode, default, SecretScrubber.Scrub(message, options.IntegrationApiKey, sensitiveRequestSecret));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            var scrubbed = SecretScrubber.ScrubException(ex, options.IntegrationApiKey, sensitiveRequestSecret);
            return new ApiCallResult<T>(false, 502, default, $"Upstream Khabarwa API request failed: {scrubbed}");
        }
    }

    private static string FormatRateLimitMessage(HttpResponseMessage response)
    {
        if (response.Headers.TryGetValues("Retry-After", out var values))
        {
            var retryAfter = values.FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(retryAfter))
                return $"Upstream Khabarwa API rate limit exceeded (429). Retry-After: {retryAfter}.";
        }
        return "Upstream Khabarwa API rate limit exceeded (429).";
    }

    private static string ExtractSafeErrorDetail(string rawBody, string integrationApiKey, string? sensitiveRequestSecret)
    {
        if (string.IsNullOrWhiteSpace(rawBody))
            return string.Empty;

        try
        {
            using var doc = JsonDocument.Parse(rawBody);
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                var parts = new List<string>();
                if (doc.RootElement.TryGetProperty("title", out var titleEl) && titleEl.ValueKind == JsonValueKind.String)
                {
                    var t = titleEl.GetString();
                    if (!string.IsNullOrWhiteSpace(t))
                        parts.Add(t);
                }
                if (doc.RootElement.TryGetProperty("detail", out var detailEl) && detailEl.ValueKind == JsonValueKind.String)
                {
                    var d = detailEl.GetString();
                    if (!string.IsNullOrWhiteSpace(d))
                        parts.Add(d);
                }
                if (doc.RootElement.TryGetProperty("errors", out var errorsEl) && errorsEl.ValueKind == JsonValueKind.Object)
                {
                    foreach (var errProp in errorsEl.EnumerateObject())
                    {
                        if (errProp.Value.ValueKind == JsonValueKind.Array)
                        {
                            var msgs = errProp.Value.EnumerateArray()
                                .Where(x => x.ValueKind == JsonValueKind.String)
                                .Select(x => x.GetString())
                                .Where(x => !string.IsNullOrWhiteSpace(x));
                            var joined = string.Join("; ", msgs);
                            if (!string.IsNullOrWhiteSpace(joined))
                                parts.Add($"{errProp.Name}: {joined}");
                        }
                    }
                }

                if (parts.Count > 0)
                    return SecretScrubber.Scrub(string.Join(" | ", parts), integrationApiKey, sensitiveRequestSecret);
            }
        }
        catch (JsonException)
        {
            // Fall back to scrubbed plain text snippet below.
        }

        var snippet = rawBody.Length > 300 ? rawBody[..300] + "..." : rawBody;
        return SecretScrubber.Scrub(snippet, integrationApiKey, sensitiveRequestSecret);
    }
}
