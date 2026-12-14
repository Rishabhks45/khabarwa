using System.Buffers.Text;
using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Khabarwa.Application.Contracts.Integration;
using Khabarwa.Application.Mcp;
using Khabarwa.Application.Services;
using Khabarwa.Domain.Entities;
using Khabarwa.Domain.Enums;
using Khabarwa.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;

namespace Khabarwa.Infrastructure.Auth;

public sealed class McpOAuthStateStore
{
    internal sealed record AuthorizationCodeEntry(
        string ClientId,
        string RedirectUri,
        string CodeChallenge,
        string Scope,
        DateTimeOffset ExpiresAt);

    private readonly ConcurrentDictionary<string, DateTimeOffset> _nonces = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, AuthorizationCodeEntry> _codes = new(StringComparer.Ordinal);

    internal void RegisterNonce(string nonce, DateTimeOffset expiresAt, DateTimeOffset now)
    {
        Prune(_nonces, now);
        _nonces[nonce] = expiresAt;
    }

    internal bool ConsumeNonce(string nonce, DateTimeOffset now)
    {
        Prune(_nonces, now);
        return _nonces.TryRemove(nonce, out var expiresAt) && expiresAt > now;
    }

    internal void StoreCode(string code, AuthorizationCodeEntry entry, DateTimeOffset now)
    {
        Prune(_codes, now);
        _codes[code] = entry;
    }

    internal bool ConsumeCode(string code, DateTimeOffset now, out AuthorizationCodeEntry? entry)
    {
        Prune(_codes, now);
        if (_codes.TryRemove(code, out var found) && found.ExpiresAt > now)
        {
            entry = found;
            return true;
        }

        entry = null;
        return false;
    }

    private static void Prune(ConcurrentDictionary<string, DateTimeOffset> dict, DateTimeOffset now)
    {
        if (dict.Count <= 256) return;
        foreach (var kvp in dict)
        {
            if (kvp.Value <= now)
                dict.TryRemove(kvp.Key, out _);
        }
    }

    private static void Prune(ConcurrentDictionary<string, AuthorizationCodeEntry> dict, DateTimeOffset now)
    {
        if (dict.Count <= 256) return;
        foreach (var kvp in dict)
        {
            if (kvp.Value.ExpiresAt <= now)
                dict.TryRemove(kvp.Key, out _);
        }
    }
}

public sealed class McpOAuthService(
    AppDbContext db,
    IPasswordHasher<User> passwords,
    IMcpKeyService mcpKeys,
    JwtOptions jwtOptions,
    IConfiguration configuration,
    IHostEnvironment environment,
    TimeProvider clock,
    McpOAuthStateStore stateStore) : IMcpOAuthService
{
    private const string McpAudience = "khabarwa-mcp";
    private const string DraftScope = "mcp:draft";
    private const string PublishScope = "mcp:publish";
    private const string AccessTokenType = "mcp_oauth";
    private const string RefreshTokenType = "mcp_oauth_refresh";
    private const int AccessTokenLifetimeSeconds = 3600;

    private static readonly string[] DefaultAllowedRedirectDomains =
    [
        "gemini.google.com",
        "bard.google.com",
        "vertexaisearch.cloud.google.com",
        "oauth-redirect.googleusercontent.com",
        "oauth-redirect-sandbox.googleusercontent.com",
        "chatgpt.com",
        "platform.openai.com",
        "auth.openai.com"
    ];

    private sealed record AuthorizeRequestPayload(
        string ClientId,
        string RedirectUri,
        string CodeChallenge,
        string? State,
        string Scope,
        string Nonce,
        long Exp);

    public McpOAuthAuthorizePrepareResult PrepareAuthorize(
        string? clientId,
        string? redirectUri,
        string? responseType,
        string? codeChallenge,
        string? codeChallengeMethod,
        string? state,
        string? scope)
    {
        var trimmedClientId = clientId?.Trim();
        if (string.IsNullOrWhiteSpace(trimmedClientId) || trimmedClientId.Length > 128)
            return new McpOAuthAuthorizePrepareResult(false, "Invalid or missing client_id.", null, null, null, null);

        if (!string.Equals(responseType?.Trim(), "code", StringComparison.Ordinal))
            return new McpOAuthAuthorizePrepareResult(false, "Only response_type=code is supported.", null, null, null, null);

        var trimmedRedirectUri = redirectUri?.Trim();
        if (!IsAllowedRedirectUri(trimmedRedirectUri))
        {
            var hostHint = Uri.TryCreate(trimmedRedirectUri, UriKind.Absolute, out var badUri) && !string.IsNullOrWhiteSpace(badUri.Host)
                ? $" (host: {badUri.Host})"
                : "";
            return new McpOAuthAuthorizePrepareResult(false, $"Invalid or unauthorized redirect_uri{hostHint}.", null, null, null, null);
        }

        if (!string.Equals(codeChallengeMethod?.Trim(), "S256", StringComparison.Ordinal))
            return new McpOAuthAuthorizePrepareResult(false, "PKCE code_challenge_method=S256 is required.", null, null, null, null);

        var trimmedChallenge = codeChallenge?.Trim();
        if (!IsValidCodeChallenge(trimmedChallenge))
            return new McpOAuthAuthorizePrepareResult(false, "Invalid PKCE code_challenge.", null, null, null, null);

        if (state is not null && state.Length > 4096)
            return new McpOAuthAuthorizePrepareResult(false, "State parameter exceeds maximum length.", null, null, null, null);

        if (!TryNormalizeScope(scope, out var normalizedScope))
            return new McpOAuthAuthorizePrepareResult(false, "Requested scope is not permitted; supported scopes are mcp:draft and mcp:publish.", null, null, null, null);

        var requestToken = IssueSignedRequestToken(
            trimmedClientId,
            trimmedRedirectUri!,
            trimmedChallenge!,
            state,
            normalizedScope);

        return new McpOAuthAuthorizePrepareResult(
            true,
            null,
            requestToken,
            trimmedClientId,
            trimmedRedirectUri,
            normalizedScope);
    }

    public async Task<McpOAuthAuthorizeSubmitResult> AuthorizeWithSuperAdminAsync(
        string? requestToken,
        string? email,
        string? password,
        CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if (!TryVerifyAndConsumeRequestToken(requestToken, now, out var payload) || payload is null)
            return new McpOAuthAuthorizeSubmitResult(false, 400, "Authorization request is invalid or expired. Please restart from your MCP client.", null);

        var retryToken = IssueSignedRequestToken(
            payload.ClientId,
            payload.RedirectUri,
            payload.CodeChallenge,
            payload.State,
            payload.Scope);

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password))
        {
            return new McpOAuthAuthorizeSubmitResult(
                false, 401, "SuperAdmin email and password are required.", null,
                retryToken, payload.ClientId, payload.RedirectUri, payload.Scope);
        }

        var normalizedEmail = email.Trim().ToUpperInvariant();
        var user = await db.Users.AsNoTracking()
            .SingleOrDefaultAsync(x => x.NormalizedEmail == normalizedEmail, ct);

        if (user is null || !user.IsActive || user.Role != UserRole.SuperAdmin ||
            passwords.VerifyHashedPassword(user, user.PasswordHash, password) == PasswordVerificationResult.Failed)
        {
            return new McpOAuthAuthorizeSubmitResult(
                false, 401, "Invalid SuperAdmin email or password.", null,
                retryToken, payload.ClientId, payload.RedirectUri, payload.Scope);
        }

        var effectiveScope = string.Equals(payload.Scope, PublishScope, StringComparison.Ordinal)
            ? PublishScope
            : DraftScope;

        if (Guid.TryParse(payload.ClientId, out var keyId))
        {
            var verify = await mcpKeys.VerifyByIdAsync(keyId, ct);
            if (!verify.IsAuthorized)
            {
                return new McpOAuthAuthorizeSubmitResult(
                    false, verify.StatusCode, verify.ErrorMessage ?? "MCP access key is not authorized.", null,
                    retryToken, payload.ClientId, payload.RedirectUri, payload.Scope);
            }

            if (string.Equals(payload.Scope, PublishScope, StringComparison.Ordinal) &&
                verify.AccessMode != McpKeyAccessMode.Publish)
            {
                return new McpOAuthAuthorizeSubmitResult(
                    false, 403, "This MCP access key is Draft-only; mcp:publish scope is not permitted.", null,
                    retryToken, payload.ClientId, payload.RedirectUri, payload.Scope);
            }

            effectiveScope = verify.AccessMode == McpKeyAccessMode.Publish ? PublishScope : DraftScope;
        }

        var code = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        stateStore.StoreCode(
            code,
            new McpOAuthStateStore.AuthorizationCodeEntry(
                payload.ClientId,
                payload.RedirectUri,
                payload.CodeChallenge,
                effectiveScope,
                now.AddSeconds(120)),
            now);

        var redirectUrl = QueryHelpers.AddQueryString(payload.RedirectUri, "code", code);
        if (!string.IsNullOrEmpty(payload.State))
            redirectUrl = QueryHelpers.AddQueryString(redirectUrl, "state", payload.State);

        return new McpOAuthAuthorizeSubmitResult(true, 302, null, redirectUrl);
    }

    public async Task<McpOAuthTokenResult> ExchangeTokenAsync(
        string? grantType,
        string? code,
        string? redirectUri,
        string? codeVerifier,
        string? refreshToken,
        string? clientId,
        string? clientSecret,
        CancellationToken ct)
    {
        var trimmedSecret = clientSecret?.Trim();
        var trimmedClientId = clientId?.Trim();

        if (string.IsNullOrWhiteSpace(trimmedSecret))
            return OAuthError(401, "invalid_client", "Client secret is required.");

        var verify = await mcpKeys.VerifyCallerAsync(trimmedSecret, ct);
        if (!verify.IsAuthorized || verify.KeyId is null)
        {
            var statusCode = verify.StatusCode == 403 ? 403 : 401;
            var error = statusCode == 403 ? "access_denied" : "invalid_client";
            var desc = SecretScrubber.Scrub(verify.ErrorMessage ?? "Invalid client credentials.", null, trimmedSecret);
            return OAuthError(statusCode, error, desc);
        }

        if (Guid.TryParse(trimmedClientId, out var parsedClientId) && verify.KeyId.Value != parsedClientId)
            return OAuthError(401, "invalid_client", "Client ID does not match the provided client secret.");

        var effectiveClientId = string.IsNullOrWhiteSpace(trimmedClientId)
            ? verify.KeyId.Value.ToString("D")
            : trimmedClientId;

        var now = clock.GetUtcNow();
        var normalizedGrant = grantType?.Trim();

        if (string.Equals(normalizedGrant, "authorization_code", StringComparison.Ordinal))
        {
            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(redirectUri) || string.IsNullOrWhiteSpace(codeVerifier))
                return OAuthError(400, "invalid_request", "code, redirect_uri, and code_verifier are required.");

            if (!stateStore.ConsumeCode(code.Trim(), now, out var stored) || stored is null)
                return OAuthError(400, "invalid_grant", "Authorization code is invalid or expired.");

            if (!string.IsNullOrWhiteSpace(trimmedClientId) &&
                !string.Equals(stored.ClientId, trimmedClientId, StringComparison.Ordinal))
            {
                return OAuthError(400, "invalid_grant", "Authorization code was not issued to this client_id.");
            }

            if (!string.Equals(stored.RedirectUri, redirectUri.Trim(), StringComparison.Ordinal))
                return OAuthError(400, "invalid_grant", "redirect_uri does not match the authorization request.");

            if (!VerifyPkceS256(codeVerifier.Trim(), stored.CodeChallenge))
                return OAuthError(400, "invalid_grant", "PKCE code_verifier check failed.");

            var tokenScope = verify.AccessMode == McpKeyAccessMode.Publish ? PublishScope : DraftScope;
            return IssueTokenPair(verify.KeyId.Value, verify.KeyName ?? "", stored.ClientId, tokenScope, now);
        }

        if (string.Equals(normalizedGrant, "refresh_token", StringComparison.Ordinal))
        {
            if (string.IsNullOrWhiteSpace(refreshToken))
                return OAuthError(400, "invalid_request", "refresh_token is required.");

            var principal = ValidateJwt(refreshToken.Trim(), RefreshTokenType);
            if (principal is null)
                return OAuthError(400, "invalid_grant", "Refresh token is invalid or expired.");

            var tokenKeyIdRaw = principal.FindFirst("mcp_key_id")?.Value;
            if (!Guid.TryParse(tokenKeyIdRaw, out var tokenKeyId) || tokenKeyId != verify.KeyId.Value)
                return OAuthError(400, "invalid_grant", "Refresh token does not match client credentials.");

            var tokenClientId = principal.FindFirst("client_id")?.Value;
            if (!string.IsNullOrWhiteSpace(trimmedClientId) &&
                !string.IsNullOrWhiteSpace(tokenClientId) &&
                !string.Equals(tokenClientId, trimmedClientId, StringComparison.Ordinal))
            {
                return OAuthError(400, "invalid_grant", "Refresh token client_id mismatch.");
            }

            var keyVerify = await mcpKeys.VerifyByIdAsync(tokenKeyId, ct);
            if (!keyVerify.IsAuthorized || keyVerify.KeyId is null)
            {
                var statusCode = keyVerify.StatusCode == 403 ? 403 : 401;
                var error = statusCode == 403 ? "access_denied" : "invalid_grant";
                return OAuthError(statusCode, error, keyVerify.ErrorMessage ?? "MCP caller key is no longer authorized.");
            }

            var tokenScope = keyVerify.AccessMode == McpKeyAccessMode.Publish ? PublishScope : DraftScope;
            return IssueTokenPair(
                keyVerify.KeyId.Value,
                keyVerify.KeyName ?? "",
                string.IsNullOrWhiteSpace(tokenClientId) ? effectiveClientId : tokenClientId,
                tokenScope,
                now);
        }

        return OAuthError(400, "unsupported_grant_type", "Only authorization_code and refresh_token grant types are supported.");
    }

    public async Task<VerifyMcpCallerResponse> VerifyAccessTokenAsync(string jwtToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(jwtToken))
            return new VerifyMcpCallerResponse(false, 401, "Missing or invalid OAuth access token.");

        var principal = ValidateJwt(jwtToken.Trim(), AccessTokenType);
        if (principal is null)
            return new VerifyMcpCallerResponse(false, 401, "Invalid or expired OAuth access token.");

        var keyIdRaw = principal.FindFirst("mcp_key_id")?.Value;
        if (!Guid.TryParse(keyIdRaw, out var keyId))
            return new VerifyMcpCallerResponse(false, 401, "Invalid OAuth access token claims.");

        return await mcpKeys.VerifyByIdAsync(keyId, ct);
    }

    private McpOAuthTokenResult IssueTokenPair(
        Guid keyId,
        string keyName,
        string clientId,
        string scope,
        DateTimeOffset now)
    {
        var signingKey = new SymmetricSecurityKey(jwtOptions.GetSigningKey());
        var creds = new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256);
        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };

        var accessClaims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, keyId.ToString("D")),
            new Claim("typ", AccessTokenType),
            new Claim("mcp_key_id", keyId.ToString("D")),
            new Claim("mcp_key_name", keyName),
            new Claim("scope", scope),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("D"))
        };
        var accessJwt = new JwtSecurityToken(
            issuer: jwtOptions.Issuer,
            audience: McpAudience,
            claims: accessClaims,
            notBefore: now.UtcDateTime,
            expires: now.AddSeconds(AccessTokenLifetimeSeconds).UtcDateTime,
            signingCredentials: creds);

        var refreshClaims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, keyId.ToString("D")),
            new Claim("typ", RefreshTokenType),
            new Claim("mcp_key_id", keyId.ToString("D")),
            new Claim("client_id", clientId),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("D"))
        };
        var refreshJwt = new JwtSecurityToken(
            issuer: jwtOptions.Issuer,
            audience: McpAudience,
            claims: refreshClaims,
            notBefore: now.UtcDateTime,
            expires: now.AddDays(30).UtcDateTime,
            signingCredentials: creds);

        return new McpOAuthTokenResult(
            IsSuccess: true,
            StatusCode: 200,
            AccessToken: handler.WriteToken(accessJwt),
            ExpiresIn: AccessTokenLifetimeSeconds,
            RefreshToken: handler.WriteToken(refreshJwt),
            Scope: scope);
    }

    private ClaimsPrincipal? ValidateJwt(string token, string expectedType)
    {
        try
        {
            var signingKey = jwtOptions.GetSigningKey();
            var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
            var validation = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = jwtOptions.Issuer,
                ValidateAudience = true,
                ValidAudience = McpAudience,
                ValidateLifetime = true,
                RequireExpirationTime = true,
                RequireSignedTokens = true,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(signingKey),
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                ClockSkew = TimeSpan.FromSeconds(30)
            };

            var principal = handler.ValidateToken(token, validation, out _);
            var typ = principal.FindFirst("typ")?.Value;
            return string.Equals(typ, expectedType, StringComparison.Ordinal) ? principal : null;
        }
        catch (Exception ex) when (ex is SecurityTokenException or ArgumentException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    private string IssueSignedRequestToken(
        string clientId,
        string redirectUri,
        string codeChallenge,
        string? state,
        string scope)
    {
        var now = clock.GetUtcNow();
        var expiresAt = now.AddMinutes(10);
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        stateStore.RegisterNonce(nonce, expiresAt, now);

        var payload = new AuthorizeRequestPayload(
            clientId,
            redirectUri,
            codeChallenge,
            state,
            scope,
            nonce,
            expiresAt.ToUnixTimeSeconds());

        var payloadBytes = JsonSerializer.SerializeToUtf8Bytes(payload);
        var signature = HMACSHA256.HashData(jwtOptions.GetSigningKey(), payloadBytes);
        return $"{Base64Url.EncodeToString(payloadBytes)}.{Base64Url.EncodeToString(signature)}";
    }

    private bool TryVerifyAndConsumeRequestToken(string? requestToken, DateTimeOffset now, out AuthorizeRequestPayload? payload)
    {
        payload = null;
        if (string.IsNullOrWhiteSpace(requestToken))
            return false;

        var parts = requestToken.Trim().Split('.');
        if (parts.Length != 2)
            return false;

        try
        {
            var payloadBytes = Base64Url.DecodeFromChars(parts[0]);
            var sigBytes = Base64Url.DecodeFromChars(parts[1]);
            var expectedSig = HMACSHA256.HashData(jwtOptions.GetSigningKey(), payloadBytes);

            if (!CryptographicOperations.FixedTimeEquals(sigBytes, expectedSig))
                return false;

            var parsed = JsonSerializer.Deserialize<AuthorizeRequestPayload>(payloadBytes);
            if (parsed is null || parsed.Exp <= now.ToUnixTimeSeconds() || string.IsNullOrWhiteSpace(parsed.Nonce))
                return false;

            if (!stateStore.ConsumeNonce(parsed.Nonce, now))
                return false;

            payload = parsed;
            return true;
        }
        catch (Exception ex) when (ex is FormatException or JsonException or InvalidOperationException)
        {
            return false;
        }
    }

    private bool IsAllowedRedirectUri(string? redirectUri)
    {
        if (string.IsNullOrWhiteSpace(redirectUri))
            return false;

        if (!Uri.TryCreate(redirectUri, UriKind.Absolute, out var uri))
            return false;

        if (uri.UserInfo.Length != 0 || !string.IsNullOrEmpty(uri.Fragment))
            return false;

        var host = uri.Host.ToLowerInvariant();
        var isProduction = environment.IsProduction();

        if (!isProduction && (host == "localhost" || host == "127.0.0.1"))
            return uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp;

        if (uri.Scheme != Uri.UriSchemeHttps)
            return false;

        if (DefaultAllowedRedirectDomains.Any(domain => MatchesDomain(host, domain)))
            return true;

        var configuredHosts = configuration.GetSection("KhabarwaMcp:AllowedOAuthRedirectHosts").Get<string[]>();
        if (configuredHosts is { Length: > 0 })
        {
            foreach (var entry in configuredHosts)
            {
                if (string.IsNullOrWhiteSpace(entry)) continue;
                var candidate = entry.Trim().ToLowerInvariant();
                if (MatchesDomain(host, candidate))
                    return true;
            }
        }

        return false;
    }

    private static bool MatchesDomain(string host, string allowedDomain) =>
        host == allowedDomain || host.EndsWith("." + allowedDomain, StringComparison.Ordinal);

    private static bool IsValidCodeChallenge(string? challenge)
    {
        if (string.IsNullOrWhiteSpace(challenge) || challenge.Length is < 43 or > 128)
            return false;

        foreach (var c in challenge)
        {
            if (!((c is >= 'A' and <= 'Z') || (c is >= 'a' and <= 'z') || (c is >= '0' and <= '9') || c is '-' or '_'))
                return false;
        }

        return true;
    }

    private static bool VerifyPkceS256(string codeVerifier, string expectedChallenge)
    {
        if (codeVerifier.Length is < 43 or > 128)
            return false;

        foreach (var c in codeVerifier)
        {
            if (!((c is >= 'A' and <= 'Z') || (c is >= 'a' and <= 'z') || (c is >= '0' and <= '9') || c is '-' or '.' or '_' or '~'))
                return false;
        }

        var digest = SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier));
        var computed = Base64Url.EncodeToString(digest);
        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(computed),
            Encoding.ASCII.GetBytes(expectedChallenge));
    }

    private static bool TryNormalizeScope(string? rawScope, out string normalizedScope)
    {
        normalizedScope = DraftScope;
        if (string.IsNullOrWhiteSpace(rawScope))
            return true;

        var scopes = rawScope.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var hasPublish = false;
        foreach (var s in scopes)
        {
            if (string.Equals(s, PublishScope, StringComparison.OrdinalIgnoreCase))
            {
                hasPublish = true;
            }
            else if (!string.Equals(s, DraftScope, StringComparison.OrdinalIgnoreCase) &&
                     !string.Equals(s, "mcp", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        normalizedScope = hasPublish ? PublishScope : DraftScope;
        return true;
    }

    private static McpOAuthTokenResult OAuthError(int statusCode, string error, string description) =>
        new(IsSuccess: false, StatusCode: statusCode, Error: error, ErrorDescription: description);
}
