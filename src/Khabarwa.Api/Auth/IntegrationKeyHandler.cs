using System.Security.Claims;
using System.Text.Encodings.Web;
using Khabarwa.Application.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Khabarwa.Api.Auth;

public sealed class IntegrationKeyHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger,
    UrlEncoder encoder, IIntegrationKeyService keys) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "IntegrationKey";
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("X-API-Key", out var values) || values.Count != 1)
            return AuthenticateResult.NoResult();
        var identity = await keys.AuthenticateAsync(values[0] ?? "", Context.RequestAborted);
        if (identity is null) return AuthenticateResult.Fail("Invalid integration credential.");
        var claims = new[] { new Claim("integration_key_id", identity.KeyId.ToString()), new Claim("integration_owner_id", identity.OwnerId.ToString()) };
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName)), SchemeName));
    }
}
