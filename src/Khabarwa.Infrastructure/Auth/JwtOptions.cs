namespace Khabarwa.Infrastructure.Auth;

public sealed class JwtOptions
{
    public string Issuer { get; set; } = "Khabarwa.Api";
    public string Audience { get; set; } = "Khabarwa.UI";
    public string SigningKey { get; set; } = "";
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 7;

    public byte[] GetSigningKey()
    {
        var key = Convert.FromBase64String(SigningKey);
        if (key.Length < 32 || string.IsNullOrWhiteSpace(Issuer) || string.IsNullOrWhiteSpace(Audience)
            || AccessTokenMinutes is < 1 or > 60 || RefreshTokenDays is < 1 or > 30)
            throw new InvalidOperationException("Invalid JWT configuration.");
        return key;
    }
}
