using System.Security.Cryptography;
using System.Text;
using Khabarwa.Mcp.Options;
using Microsoft.Extensions.Options;

namespace Khabarwa.Mcp.Security;

public sealed record CallerAuthResult(
    bool IsAuthorized,
    int StatusCode,
    string? ErrorMessage,
    string? KeyId = null,
    string? KeyName = null);

public sealed class CallerKeyAuthenticator(IOptionsMonitor<McpOptions> optionsMonitor)
{
    public CallerAuthResult AuthenticateBearerHeader(string? authorizationHeader)
    {
        if (string.IsNullOrWhiteSpace(authorizationHeader))
            return new CallerAuthResult(false, StatusCodes.Status401Unauthorized, "Missing Authorization Bearer token.");

        var trimmed = authorizationHeader.Trim();
        const string prefix = "Bearer ";
        if (!trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return new CallerAuthResult(false, StatusCodes.Status401Unauthorized, "Authorization header must use Bearer scheme.");

        var token = trimmed[prefix.Length..].Trim();
        return AuthenticateRawKey(token);
    }

    public CallerAuthResult AuthenticateRawKey(string? rawKey)
    {
        if (string.IsNullOrWhiteSpace(rawKey))
            return new CallerAuthResult(false, StatusCodes.Status401Unauthorized, "Missing or invalid MCP caller key.");

        var incomingHash = SHA256.HashData(Encoding.UTF8.GetBytes(rawKey.Trim()));
        var keys = CallerKeyStore.LoadEffectiveKeys(optionsMonitor.CurrentValue);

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
