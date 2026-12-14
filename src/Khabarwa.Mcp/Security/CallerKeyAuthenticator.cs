using System.Security.Cryptography;
using System.Text;
using Khabarwa.Domain.Enums;
using Khabarwa.Mcp.Clients;
using Khabarwa.Mcp.Options;
using Microsoft.Extensions.Options;

namespace Khabarwa.Mcp.Security;

public sealed record CallerAuthResult(
    bool IsAuthorized,
    int StatusCode,
    string? ErrorMessage,
    string? KeyId = null,
    string? KeyName = null);

public sealed class CallerKeyAuthenticator(
    IOptionsMonitor<McpOptions> optionsMonitor,
    KhabarwaIntegrationClient client)
{
    public Task<CallerAuthResult> AuthenticateBearerHeaderAsync(string? authorizationHeader, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(authorizationHeader))
            return Task.FromResult(new CallerAuthResult(false, StatusCodes.Status401Unauthorized, "Missing Authorization Bearer token."));

        var trimmed = authorizationHeader.Trim();
        const string prefix = "Bearer ";
        if (!trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return Task.FromResult(new CallerAuthResult(false, StatusCodes.Status401Unauthorized, "Authorization header must use Bearer scheme."));

        var token = trimmed[prefix.Length..].Trim();
        return AuthenticateRawKeyAsync(token, ct);
    }

    public async Task<CallerAuthResult> AuthenticateRawKeyAsync(string? rawKey, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(rawKey))
            return new CallerAuthResult(false, StatusCodes.Status401Unauthorized, "Missing or invalid MCP caller key.");

        var trimmedKey = rawKey.Trim();
        var options = optionsMonitor.CurrentValue;
        var hasBackend = !string.IsNullOrWhiteSpace(options.ApiBaseUrl)
            && !string.IsNullOrWhiteSpace(options.IntegrationApiKey);

        if (hasBackend)
        {
            var apiResult = await client.VerifyMcpCallerAsync(trimmedKey, ct);
            if (apiResult.IsSuccess && apiResult.Data is { } dbAuth)
            {
                if (dbAuth.IsAuthorized)
                    return new CallerAuthResult(true, StatusCodes.Status200OK, null, dbAuth.KeyId?.ToString("D"), dbAuth.KeyName);

                var dbError = string.IsNullOrWhiteSpace(dbAuth.ErrorMessage)
                    ? null
                    : SecretScrubber.Scrub(dbAuth.ErrorMessage, options.IntegrationApiKey, trimmedKey);

                if (dbAuth.StatusCode == StatusCodes.Status403Forbidden)
                    return new CallerAuthResult(false, StatusCodes.Status403Forbidden, dbError ?? "Forbidden.");

                if (dbAuth.StatusCode == StatusCodes.Status401Unauthorized)
                {
                    var localKeys = CallerKeyStore.LoadEffectiveKeys(options);
                    if (localKeys.Count > 0)
                        return AuthenticateAgainstLocalKeys(trimmedKey, localKeys);

                    return new CallerAuthResult(false, StatusCodes.Status401Unauthorized, dbError ?? "Invalid MCP caller key.");
                }

                var statusCode = dbAuth.StatusCode is >= 400 and <= 599
                    ? dbAuth.StatusCode
                    : StatusCodes.Status401Unauthorized;
                return new CallerAuthResult(false, statusCode, dbError ?? "Invalid MCP caller key.");
            }

            if (apiResult.StatusCode == StatusCodes.Status404NotFound)
            {
                var localKeys = CallerKeyStore.LoadEffectiveKeys(options);
                if (localKeys.Count > 0)
                    return AuthenticateAgainstLocalKeys(trimmedKey, localKeys);

                return new CallerAuthResult(false, StatusCodes.Status401Unauthorized, "Invalid MCP caller key.");
            }

            var safeError = SecretScrubber.Scrub(
                apiResult.ErrorMessage ?? "Caller key verification failed.",
                options.IntegrationApiKey,
                trimmedKey);
            return new CallerAuthResult(false, apiResult.StatusCode, safeError);
        }

        return AuthenticateAgainstLocalKeys(trimmedKey, CallerKeyStore.LoadEffectiveKeys(options));
    }

    private static CallerAuthResult AuthenticateAgainstLocalKeys(string trimmedKey, IReadOnlyList<McpCallerKey> keys)
    {
        var incomingHash = SHA256.HashData(Encoding.UTF8.GetBytes(trimmedKey));

        McpCallerKey? matched = null;
        foreach (var key in keys)
        {
            if (TryDecodeSha256Hex(key.KeyHash, out var expectedHash) &&
                CryptographicOperations.FixedTimeEquals(incomingHash, expectedHash))
            {
                matched ??= key;
            }
        }

        if (matched is null)
            return new CallerAuthResult(false, StatusCodes.Status401Unauthorized, "Invalid MCP caller key.");

        if (!matched.Enabled)
            return new CallerAuthResult(false, StatusCodes.Status403Forbidden, "MCP caller key is disabled.");

        if (matched.AccessMode != McpKeyAccessMode.Draft)
            return new CallerAuthResult(false, StatusCodes.Status403Forbidden, "This MCP server is draft-only; publish access is disabled.");

        return new CallerAuthResult(true, StatusCodes.Status200OK, null, matched.Id, matched.Name);
    }

    private static bool TryDecodeSha256Hex(string? hex, out byte[] bytes)
    {
        bytes = [];
        if (string.IsNullOrWhiteSpace(hex))
            return false;

        var trimmed = hex.Trim();
        if (trimmed.Length != 64)
            return false;

        try
        {
            bytes = Convert.FromHexString(trimmed);
            return bytes.Length == 32;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
