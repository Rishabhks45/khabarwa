using System.Net;
using System.Text;
using Khabarwa.Application.Mcp;
using Khabarwa.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Khabarwa.Api.Controllers;

[ApiController]
[AllowAnonymous]
[EnableRateLimiting("integration")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class McpOAuthController(IMcpOAuthService oauth) : ControllerBase
{
    private const string AuthorizeCsp = "base-uri 'self'; object-src 'none'; frame-ancestors 'none'; form-action 'self' https:";

    internal static string GetPublicOrigin(HttpRequest request)
    {
        var host = request.Host.Value;
        var hostName = request.Host.Host;
        var isLocal = string.Equals(hostName, "localhost", StringComparison.OrdinalIgnoreCase)
            || string.Equals(hostName, "127.0.0.1", StringComparison.Ordinal);
        var forwardedProto = request.Headers["X-Forwarded-Proto"].FirstOrDefault();
        var scheme = !isLocal || request.IsHttps || string.Equals(forwardedProto, "https", StringComparison.OrdinalIgnoreCase)
            ? "https"
            : request.Scheme;
        return $"{scheme}://{host}";
    }

    [HttpGet("/.well-known/oauth-protected-resource")]
    [HttpGet("/.well-known/oauth-protected-resource/mcp")]
    public IActionResult ProtectedResourceMetadata()
    {
        var origin = GetPublicOrigin(Request);
        return Ok(new
        {
            resource = $"{origin}/mcp",
            authorization_servers = new[] { origin },
            bearer_methods_supported = new[] { "header" },
            scopes_supported = new[] { "mcp:draft", "mcp:publish" }
        });
    }

    [HttpGet("/.well-known/oauth-authorization-server")]
    [HttpGet("/.well-known/openid-configuration")]
    public IActionResult AuthorizationServerMetadata()
    {
        var origin = GetPublicOrigin(Request);
        return Ok(new
        {
            issuer = origin,
            authorization_endpoint = $"{origin}/oauth/authorize",
            token_endpoint = $"{origin}/oauth/token",
            response_types_supported = new[] { "code" },
            grant_types_supported = new[] { "authorization_code", "refresh_token" },
            code_challenge_methods_supported = new[] { "S256" },
            token_endpoint_auth_methods_supported = new[] { "client_secret_post", "client_secret_basic" },
            scopes_supported = new[] { "mcp:draft", "mcp:publish" }
        });
    }

    [HttpGet("/oauth/authorize")]
    public IActionResult AuthorizeGet(
        [FromQuery(Name = "client_id")] string? clientId,
        [FromQuery(Name = "redirect_uri")] string? redirectUri,
        [FromQuery(Name = "response_type")] string? responseType,
        [FromQuery(Name = "code_challenge")] string? codeChallenge,
        [FromQuery(Name = "code_challenge_method")] string? codeChallengeMethod,
        [FromQuery(Name = "state")] string? state,
        [FromQuery(Name = "scope")] string? scope)
    {
        ApplyAuthorizeHeaders();
        var prep = oauth.PrepareAuthorize(clientId, redirectUri, responseType, codeChallenge, codeChallengeMethod, state, scope);
        if (!prep.IsSuccess || prep.RequestToken is null)
            return HtmlResult(StatusCodes.Status400BadRequest, RenderErrorPage(prep.ErrorMessage ?? "Invalid authorization request."));

        return HtmlResult(
            StatusCodes.Status200OK,
            RenderConsentPage(prep.RequestToken, prep.ClientId!, prep.RedirectUri!, prep.Scope ?? "mcp:draft", errorMessage: null));
    }

    [HttpPost("/oauth/authorize")]
    [Consumes("application/x-www-form-urlencoded")]
    public async Task<IActionResult> AuthorizePost(
        [FromForm(Name = "request_token")] string? requestToken,
        [FromForm(Name = "email")] string? email,
        [FromForm(Name = "password")] string? password,
        CancellationToken ct)
    {
        ApplyAuthorizeHeaders();
        var result = await oauth.AuthorizeWithSuperAdminAsync(requestToken, email, password, ct);
        if (result.IsSuccess && !string.IsNullOrEmpty(result.RedirectUrl))
            return Redirect(result.RedirectUrl);

        if (!string.IsNullOrEmpty(result.RetryRequestToken))
        {
            return HtmlResult(
                result.StatusCode,
                RenderConsentPage(
                    result.RetryRequestToken,
                    result.ClientId ?? "",
                    result.RedirectUri ?? "",
                    result.Scope ?? "mcp:draft",
                    result.ErrorMessage ?? "Authorization failed."));
        }

        return HtmlResult(result.StatusCode, RenderErrorPage(result.ErrorMessage ?? "Authorization request failed."));
    }

    [HttpPost("/oauth/token")]
    [Consumes("application/x-www-form-urlencoded")]
    public async Task<IActionResult> Token(
        [FromForm(Name = "grant_type")] string? grantType,
        [FromForm(Name = "code")] string? code,
        [FromForm(Name = "redirect_uri")] string? redirectUri,
        [FromForm(Name = "code_verifier")] string? codeVerifier,
        [FromForm(Name = "refresh_token")] string? refreshToken,
        [FromForm(Name = "client_id")] string? clientId,
        [FromForm(Name = "client_secret")] string? clientSecret,
        CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers.Pragma = "no-cache";

        if (!TryResolveClientCredentials(clientId, clientSecret, out var effectiveClientId, out var effectiveClientSecret, out var credError))
            return StatusCode(StatusCodes.Status400BadRequest, new { error = "invalid_request", error_description = credError });

        var result = await oauth.ExchangeTokenAsync(
            grantType,
            code,
            redirectUri,
            codeVerifier,
            refreshToken,
            effectiveClientId,
            effectiveClientSecret,
            ct);

        if (result.IsSuccess)
        {
            return Ok(new
            {
                access_token = result.AccessToken,
                token_type = "Bearer",
                expires_in = result.ExpiresIn,
                refresh_token = result.RefreshToken,
                scope = result.Scope
            });
        }

        var safeDescription = SecretScrubber.Scrub(result.ErrorDescription ?? "Token exchange failed.", null, effectiveClientSecret);
        return StatusCode(result.StatusCode, new
        {
            error = result.Error ?? "invalid_request",
            error_description = safeDescription
        });
    }

    private void ApplyAuthorizeHeaders()
    {
        Response.Headers.ContentSecurityPolicy = AuthorizeCsp;
        Response.Headers.CacheControl = "no-store";
        Response.Headers.Pragma = "no-cache";
    }

    private ContentResult HtmlResult(int statusCode, string html) => new()
    {
        StatusCode = statusCode,
        ContentType = "text/html; charset=utf-8",
        Content = html
    };

    private bool TryResolveClientCredentials(
        string? formClientId,
        string? formClientSecret,
        out string? clientId,
        out string? clientSecret,
        out string? error)
    {
        clientId = formClientId;
        clientSecret = formClientSecret;
        error = null;

        if (!Request.Headers.TryGetValue("Authorization", out var authValues) || authValues.Count == 0)
            return true;

        if (authValues.Count > 1)
        {
            error = "Multiple Authorization headers are not allowed.";
            return false;
        }

        var header = authValues[0]?.Trim();
        if (string.IsNullOrEmpty(header) || !header.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
            return true;

        var encoded = header["Basic ".Length..].Trim();
        try
        {
            var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(encoded));
            var sep = decoded.IndexOf(':');
            if (sep < 0)
            {
                error = "Invalid Basic authentication header.";
                return false;
            }

            var basicId = TryUnescapeOAuthComponent(decoded[..sep]);
            var basicSecret = TryUnescapeOAuthComponent(decoded[(sep + 1)..]);

            if (!string.IsNullOrWhiteSpace(formClientId) && !string.Equals(formClientId.Trim(), basicId, StringComparison.Ordinal))
            {
                error = "Conflicting client_id in Authorization header and form body.";
                return false;
            }

            if (!string.IsNullOrWhiteSpace(formClientSecret) && !string.Equals(formClientSecret.Trim(), basicSecret, StringComparison.Ordinal))
            {
                error = "Conflicting client_secret in Authorization header and form body.";
                return false;
            }

            clientId = basicId;
            clientSecret = basicSecret;
            return true;
        }
        catch (FormatException)
        {
            error = "Malformed Basic authentication header.";
            return false;
        }
    }

    private static string TryUnescapeOAuthComponent(string value)
    {
        try
        {
            return Uri.UnescapeDataString(value.Replace('+', ' '));
        }
        catch (UriFormatException)
        {
            return value;
        }
    }

    private static string RenderConsentPage(
        string requestToken,
        string clientId,
        string redirectUri,
        string scope,
        string? errorMessage)
    {
        var redirectHost = Uri.TryCreate(redirectUri, UriKind.Absolute, out var uri) ? uri.Host : redirectUri;
        var encodedToken = WebUtility.HtmlEncode(requestToken);
        var encodedClient = WebUtility.HtmlEncode(clientId);
        var encodedHost = WebUtility.HtmlEncode(redirectHost);
        var encodedScope = WebUtility.HtmlEncode(scope);
        var scopeDesc = string.Equals(scope, "mcp:publish", StringComparison.Ordinal)
            ? $"{encodedScope} (cross-verify &amp; publish enabled)"
            : $"{encodedScope} (draft-only; live publish disabled)";
        var errorBlock = string.IsNullOrWhiteSpace(errorMessage)
            ? ""
            : $"<div class=\"err\" role=\"alert\">{WebUtility.HtmlEncode(errorMessage)}</div>";

        return $$"""
<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8" />
<meta name="viewport" content="width=device-width,initial-scale=1" />
<title>Authorize MCP Access | Khabarwa</title>
<style>
  body { font-family: system-ui, -apple-system, sans-serif; background: #0f172a; color: #e2e8f0; margin: 0; padding: 24px; display: flex; min-height: 100vh; align-items: center; justify-content: center; box-sizing: border-box; }
  .card { width: 100%; max-width: 440px; background: #1e293b; border: 1px solid #334155; border-radius: 12px; padding: 24px; box-shadow: 0 20px 40px rgba(0,0,0,.35); }
  h1 { margin: 0 0 6px; font-size: 20px; color: #f8fafc; }
  p { margin: 0 0 16px; font-size: 13px; color: #94a3b8; line-height: 1.5; }
  .meta { background: #0f172a; border: 1px solid #334155; border-radius: 8px; padding: 12px; font-size: 12px; margin-bottom: 16px; }
  .meta div { margin: 4px 0; word-break: break-all; }
  .meta strong { color: #cbd5e1; }
  .err { background: #450a0a; border: 1px solid #991b1b; color: #fecaca; border-radius: 8px; padding: 10px 12px; font-size: 13px; margin-bottom: 14px; }
  label { display: block; font-size: 13px; color: #cbd5e1; margin-bottom: 12px; }
  input[type=email], input[type=password] { width: 100%; box-sizing: border-box; margin-top: 6px; padding: 10px 12px; border-radius: 8px; border: 1px solid #475569; background: #0f172a; color: #f8fafc; font-size: 14px; }
  button { width: 100%; padding: 11px 16px; border: 0; border-radius: 8px; background: #b91c1c; color: #fff; font-weight: 600; font-size: 14px; cursor: pointer; }
  button:hover { background: #991b1b; }
</style>
</head>
<body>
  <main class="card">
    <h1>Authorize Khabarwa MCP</h1>
    <p>Sign in with your Khabarwa SuperAdmin account to grant MCP access.</p>
    <div class="meta">
      <div><strong>Client ID:</strong> {{encodedClient}}</div>
      <div><strong>Redirect host:</strong> {{encodedHost}}</div>
      <div><strong>Scope:</strong> {{scopeDesc}}</div>
    </div>
    {{errorBlock}}
    <form method="post" action="/oauth/authorize" autocomplete="off">
      <input type="hidden" name="request_token" value="{{encodedToken}}" />
      <label>SuperAdmin Email
        <input type="email" name="email" required maxlength="254" autocomplete="username" />
      </label>
      <label>Password
        <input type="password" name="password" required autocomplete="current-password" />
      </label>
      <button type="submit">Sign in &amp; Authorize</button>
    </form>
  </main>
</body>
</html>
""";
    }

    private static string RenderErrorPage(string errorMessage)
    {
        var encoded = WebUtility.HtmlEncode(errorMessage);
        return $$"""
<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8" />
<meta name="viewport" content="width=device-width,initial-scale=1" />
<title>Authorization Error | Khabarwa</title>
<style>
  body { font-family: system-ui, -apple-system, sans-serif; background: #0f172a; color: #e2e8f0; margin: 0; padding: 24px; display: flex; min-height: 100vh; align-items: center; justify-content: center; box-sizing: border-box; }
  .card { width: 100%; max-width: 440px; background: #1e293b; border: 1px solid #991b1b; border-radius: 12px; padding: 24px; }
  h1 { margin: 0 0 8px; font-size: 18px; color: #fecaca; }
  p { margin: 0; font-size: 14px; color: #cbd5e1; line-height: 1.5; }
</style>
</head>
<body>
  <main class="card">
    <h1>Authorization Request Failed</h1>
    <p>{{encoded}}</p>
  </main>
</body>
</html>
""";
    }
}
