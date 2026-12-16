using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Khabarwa.Application.Mcp;
using Khabarwa.Application.Services;
using Khabarwa.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Khabarwa.Api.Controllers;

[ApiController]
[AllowAnonymous]
[EnableRateLimiting("integration")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class McpController(
    IMcpGateway gateway,
    McpJsonRpcProcessor processor,
    IConfiguration configuration,
    IMcpOAuthService mcpOAuth) : ControllerBase
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    };

    [HttpPost("/mcp")]
    [RequestSizeLimit(512 * 1024)]
    public async Task<IActionResult> HandleMcp(CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers.Pragma = "no-cache";

        var configuredIntegrationApiKey = configuration["KhabarwaMcp:IntegrationApiKey"];
        string? bearerToken = null;

        if (!Request.Headers.TryGetValue("Authorization", out var values) || values.Count != 1 ||
            string.IsNullOrWhiteSpace(values[0]))
        {
            return AuthFailure(StatusCodes.Status401Unauthorized, "Missing Authorization Bearer token.");
        }

        var trimmedHeader = values[0]!.Trim();
        const string bearerPrefix = "Bearer ";
        if (!trimmedHeader.StartsWith(bearerPrefix, StringComparison.OrdinalIgnoreCase))
            return AuthFailure(StatusCodes.Status401Unauthorized, "Authorization header must use Bearer scheme.");

        bearerToken = trimmedHeader[bearerPrefix.Length..].Trim();
        if (string.IsNullOrWhiteSpace(bearerToken))
            return AuthFailure(StatusCodes.Status401Unauthorized, "Missing or invalid MCP caller key.");

        try
        {
            var auth = !bearerToken.StartsWith("khm_", StringComparison.Ordinal) && bearerToken.Contains('.', StringComparison.Ordinal)
                ? await mcpOAuth.VerifyAccessTokenAsync(bearerToken, ct)
                : await gateway.VerifyCallerAsync(bearerToken, ct);
            if (!auth.IsAuthorized)
            {
                var statusCode = auth.StatusCode is >= 400 and <= 599
                    ? auth.StatusCode
                    : StatusCodes.Status401Unauthorized;
                var safeError = string.IsNullOrWhiteSpace(auth.ErrorMessage)
                    ? (statusCode == StatusCodes.Status403Forbidden ? "Forbidden." : "Invalid MCP caller key.")
                    : SecretScrubber.Scrub(auth.ErrorMessage, configuredIntegrationApiKey, bearerToken);
                return AuthFailure(statusCode, safeError);
            }

            using var doc = await JsonDocument.ParseAsync(Request.Body, cancellationToken: ct);
            var caller = new McpCallerContext(auth.KeyId, auth.KeyName, auth.AccessMode ?? McpKeyAccessMode.Draft, auth.Permissions);
            var response = await processor.ProcessPayloadAsync(doc.RootElement, caller, ct);
            if (response is null)
                return Accepted();

            return Content(response.ToJsonString(JsonOptions), "application/json; charset=utf-8");
        }
        catch (JsonException)
        {
            var err = McpJsonRpcProcessor.BuildError(null, -32700, "Parse error: invalid JSON.");
            return new ContentResult
            {
                StatusCode = StatusCodes.Status400BadRequest,
                ContentType = "application/json; charset=utf-8",
                Content = err.ToJsonString(JsonOptions)
            };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (McpUpstreamException ex)
        {
            var safeError = SecretScrubber.Scrub(ex.Message, configuredIntegrationApiKey, bearerToken);
            if (ex.StatusCode is StatusCodes.Status401Unauthorized or StatusCodes.Status403Forbidden)
                return AuthFailure(ex.StatusCode, safeError);

            var err = McpJsonRpcProcessor.BuildError(null, -32603, $"Internal error: {safeError}");
            return new ContentResult
            {
                StatusCode = StatusCodes.Status500InternalServerError,
                ContentType = "application/json; charset=utf-8",
                Content = err.ToJsonString(JsonOptions)
            };
        }
        catch (Exception ex)
        {
            var scrubbed = SecretScrubber.ScrubException(ex, configuredIntegrationApiKey, bearerToken);
            var err = McpJsonRpcProcessor.BuildError(null, -32603, $"Internal error: {scrubbed}");
            return new ContentResult
            {
                StatusCode = StatusCodes.Status500InternalServerError,
                ContentType = "application/json; charset=utf-8",
                Content = err.ToJsonString(JsonOptions)
            };
        }
    }

    private ContentResult AuthFailure(int statusCode, string message)
    {
        if (statusCode == StatusCodes.Status401Unauthorized)
        {
            var metadataUrl = $"{McpOAuthController.GetPublicOrigin(Request)}/.well-known/oauth-protected-resource";
            Response.Headers.WWWAuthenticate = $"Bearer resource_metadata=\"{metadataUrl}\"";
        }

        return new ContentResult
        {
            StatusCode = statusCode,
            ContentType = "application/json; charset=utf-8",
            Content = JsonSerializer.Serialize(new { error = message }, JsonOptions)
        };
    }
}
