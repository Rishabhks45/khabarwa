using System.Text.RegularExpressions;

namespace Khabarwa.Application.Mcp;

public static partial class SecretScrubber
{
    private const string Redacted = "[REDACTED]";

    public static string Scrub(string? input, string? knownIntegrationApiKey = null, string? knownCallerSecret = null)
    {
        if (string.IsNullOrEmpty(input))
            return string.Empty;

        var result = input;
        if (!string.IsNullOrWhiteSpace(knownIntegrationApiKey))
            result = result.Replace(knownIntegrationApiKey, Redacted, StringComparison.Ordinal);

        if (!string.IsNullOrWhiteSpace(knownCallerSecret))
            result = result.Replace(knownCallerSecret, Redacted, StringComparison.Ordinal);

        result = KhbTokenRegex().Replace(result, "khb_[REDACTED]");
        result = KhmTokenRegex().Replace(result, "khm_[REDACTED]");
        result = BearerRegex().Replace(result, "Bearer [REDACTED]");
        result = ApiKeyHeaderRegex().Replace(result, "$1[REDACTED]");
        result = IntegrationKeyConfigRegex().Replace(result, "$1[REDACTED]");
        result = CallerSecretRegex().Replace(result, "$1[REDACTED]");
        result = AuthHeaderRegex().Replace(result, "$1[REDACTED]");
        return result;
    }

    public static string ScrubException(Exception ex, string? knownIntegrationApiKey = null, string? knownCallerSecret = null)
    {
        return Scrub(ex.Message, knownIntegrationApiKey, knownCallerSecret);
    }

    [GeneratedRegex(@"\bkhb_[A-Za-z0-9._-]+\b", RegexOptions.CultureInvariant)]
    private static partial Regex KhbTokenRegex();

    [GeneratedRegex(@"\bkhm_[A-Za-z0-9._-]+\b", RegexOptions.CultureInvariant)]
    private static partial Regex KhmTokenRegex();

    [GeneratedRegex(@"(?i)\bBearer\s+[A-Za-z0-9._~+/=-]+", RegexOptions.CultureInvariant)]
    private static partial Regex BearerRegex();

    [GeneratedRegex(@"(?i)(X-API-Key\s*[:=]\s*""?)[^\s,;""'}\]]+", RegexOptions.CultureInvariant)]
    private static partial Regex ApiKeyHeaderRegex();

    [GeneratedRegex(@"(?i)(IntegrationApiKey\s*[:=]\s*""?)[^\s,;""'}\]]+", RegexOptions.CultureInvariant)]
    private static partial Regex IntegrationKeyConfigRegex();

    [GeneratedRegex(@"(?i)(CallerSecret\s*[:=]\s*""?)[^\s,;""'}\]]+", RegexOptions.CultureInvariant)]
    private static partial Regex CallerSecretRegex();

    [GeneratedRegex(@"(?i)(Authorization\s*[:=]\s*""?)(?:Bearer\s+)?[^\s,;""'}\]]+", RegexOptions.CultureInvariant)]
    private static partial Regex AuthHeaderRegex();
}
