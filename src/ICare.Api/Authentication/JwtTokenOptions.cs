using Microsoft.IdentityModel.Tokens;

namespace ICare.Api.Authentication;

public sealed class JwtTokenOptions
{
    public const string SectionName = "Jwt";
    public string Issuer { get; set; } = "ICare.Api";
    public string Audience { get; set; } = "ICare.Web";
    public string SigningKey { get; set; } = "";
    public string EncryptionKey { get; set; } = "";
    public int LifetimeMinutes { get; set; } = 20;

    public SymmetricSecurityKey GetSigningKey() => ReadKey(SigningKey);
    public SymmetricSecurityKey GetEncryptionKey() => ReadKey(EncryptionKey);

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Issuer) || string.IsNullOrWhiteSpace(Audience) || LifetimeMinutes is < 1 or > 60)
            throw new InvalidOperationException("JWT issuer, audience, or session lifetime configuration is invalid.");
        var signing = GetSigningKey().Key;
        var encryption = GetEncryptionKey().Key;
        if (signing.AsSpan().SequenceEqual(encryption))
            throw new InvalidOperationException("JWT signing and encryption keys must be different.");
    }

    public TokenValidationParameters CreateValidationParameters() => new()
    {
        ValidIssuer = Issuer,
        ValidAudience = Audience,
        IssuerSigningKey = GetSigningKey(),
        TokenDecryptionKey = GetEncryptionKey(),
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateIssuerSigningKey = true,
        ValidateLifetime = true,
        RequireSignedTokens = true,
        RequireExpirationTime = true,
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256, SecurityAlgorithms.Aes256KW,
            SecurityAlgorithms.Aes256CbcHmacSha512],
        ClockSkew = TimeSpan.Zero,
        NameClaimType = "user_nm"
    };

    private static SymmetricSecurityKey ReadKey(string value)
    {
        Span<byte> buffer = stackalloc byte[32];
        if (!Convert.TryFromBase64String(value, buffer, out var count) || count != buffer.Length)
            throw new InvalidOperationException("JWT signing and encryption keys must each be a 32-byte Base64 value.");
        return new SymmetricSecurityKey(buffer.ToArray());
    }
}
