using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using Khabarwa.Domain.Entities;
using Khabarwa.Domain.Enums;
using Khabarwa.Infrastructure.Auth;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Khabarwa.Tests;

public class AuthTokenTests
{
    [Fact]
    public void RefreshTokens_AreRandomAndStoredAsHashes()
    {
        var first = TokenService.NewRefreshToken();
        var second = TokenService.NewRefreshToken();
        Assert.NotEqual(first, second);
        Assert.Equal(64, TokenService.HashRefreshToken(first).Length);
        Assert.NotEqual(first, TokenService.HashRefreshToken(first));
    }

    [Fact]
    public void AccessToken_ValidatesWithExpectedRole()
    {
        var options = new JwtOptions { SigningKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) };
        var service = new TokenService(options, TimeProvider.System);
        var user = new User { Email = "test@example.com", DisplayName = "Test", Role = UserRole.SuperAdmin };
        var token = service.CreateAccessToken(user);
        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        var principal = handler.ValidateToken(token.Token, new TokenValidationParameters
        {
            ValidIssuer = options.Issuer, ValidAudience = options.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(options.GetSigningKey()),
            ValidateIssuerSigningKey = true, RoleClaimType = "role"
        }, out _);
        Assert.True(principal.IsInRole("SuperAdmin"));
        Assert.Equal(user.Id.ToString(), principal.FindFirst("sub")?.Value);
    }

    [Fact]
    public void WeakSigningKey_IsRejected()
    {
        var options = new JwtOptions { SigningKey = Convert.ToBase64String(new byte[16]) };
        Assert.Throws<InvalidOperationException>(() => options.GetSigningKey());
    }
}
