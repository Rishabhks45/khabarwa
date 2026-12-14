using Khabarwa.Application.Contracts.Integration;

namespace Khabarwa.Application.Services;

public sealed record McpOAuthAuthorizePrepareResult(
    bool IsSuccess,
    string? ErrorMessage,
    string? RequestToken,
    string? ClientId,
    string? RedirectUri,
    string? Scope);

public sealed record McpOAuthAuthorizeSubmitResult(
    bool IsSuccess,
    int StatusCode,
    string? ErrorMessage,
    string? RedirectUrl,
    string? RetryRequestToken = null,
    string? ClientId = null,
    string? RedirectUri = null,
    string? Scope = null);

public sealed record McpOAuthTokenResult(
    bool IsSuccess,
    int StatusCode,
    string? AccessToken = null,
    int ExpiresIn = 0,
    string? RefreshToken = null,
    string? Scope = null,
    string? Error = null,
    string? ErrorDescription = null);

public interface IMcpOAuthService
{
    McpOAuthAuthorizePrepareResult PrepareAuthorize(
        string? clientId,
        string? redirectUri,
        string? responseType,
        string? codeChallenge,
        string? codeChallengeMethod,
        string? state,
        string? scope);

    Task<McpOAuthAuthorizeSubmitResult> AuthorizeWithSuperAdminAsync(
        string? requestToken,
        string? email,
        string? password,
        CancellationToken ct);

    Task<McpOAuthTokenResult> ExchangeTokenAsync(
        string? grantType,
        string? code,
        string? redirectUri,
        string? codeVerifier,
        string? refreshToken,
        string? clientId,
        string? clientSecret,
        CancellationToken ct);

    Task<VerifyMcpCallerResponse> VerifyAccessTokenAsync(string jwtToken, CancellationToken ct);
}
