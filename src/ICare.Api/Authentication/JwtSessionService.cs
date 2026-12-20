using System.Globalization;
using System.Security.Claims;
using ICare.Application.Authentication;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ICare.Api.Authentication;

public sealed record LoginSession(string Id, SignedInUser User, string? HomeBranchName, DateTimeOffset ExpiresAtUtc);

public sealed record AuthenticatedSessionResponse(string UserId, string UserName, string? HomeBranchId,
    string AccessToken, string TokenType, DateTimeOffset ExpiresAtUtc);

public sealed class JwtSessionService(IMemoryCache cache, JwtTokenOptions options, TimeProvider clock)
{
    public LoginSession Create(SignedInUser user, string? homeBranchName)
    {
        var session = new LoginSession(Guid.NewGuid().ToString("N"), user, homeBranchName,
            clock.GetUtcNow().AddMinutes(options.LifetimeMinutes));
        cache.Set(session.Id, session, session.ExpiresAtUtc);
        return session;
    }

    public LoginSession? Find(ClaimsPrincipal? principal)
    {
        var id = principal?.FindFirstValue("sid");
        if (string.IsNullOrEmpty(id) || !cache.TryGetValue<LoginSession>(id, out var session) || session is null
            || session.ExpiresAtUtc <= clock.GetUtcNow()
            || !string.Equals(principal?.FindFirstValue("user_id"), session.User.UserId, StringComparison.Ordinal)) return null;
        return session;
    }

    public void Revoke(ClaimsPrincipal? principal)
    {
        var session = Find(principal);
        if (session is not null) cache.Remove(session.Id);
    }

    public void Revoke(LoginSession session) => cache.Remove(session.Id);

    public AuthenticatedSessionResponse Issue(LoginSession session)
    {
        var now = clock.GetUtcNow();
        var user = session.User;
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = options.Issuer,
            Audience = options.Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = session.ExpiresAtUtc.UtcDateTime,
            Claims = new Dictionary<string, object>
            {
                ["sub"] = user.UserId,
                ["jti"] = Guid.NewGuid().ToString("N"),
                ["sid"] = session.Id,
                [ClaimTypes.AuthenticationMethod] = "password",
                ["user_id"] = user.UserId,
                ["customer_id"] = user.CustomerId!,
                ["user_nm"] = user.UserName,
                ["user_address"] = user.UserAddress!,
                ["acc_no"] = user.AccountNumber!,
                ["home_branch_id"] = user.HomeBranchId!,
                ["home_branch_nm"] = session.HomeBranchName!,
                ["bank_staff_flag"] = user.BankStaffFlag!.Value
            },
            SigningCredentials = new SigningCredentials(options.GetSigningKey(), SecurityAlgorithms.HmacSha256),
            EncryptingCredentials = new EncryptingCredentials(options.GetEncryptionKey(), SecurityAlgorithms.Aes256KW,
                SecurityAlgorithms.Aes256CbcHmacSha512)
        });
        return new AuthenticatedSessionResponse(user.UserId, user.UserName, user.HomeBranchId,
            token, "Bearer", session.ExpiresAtUtc);
    }

    public static ClaimsPrincipal CreateCookiePrincipal(LoginSession session, string scheme) => new(new ClaimsIdentity(
        new[]
        {
            new Claim("sid", session.Id),
            new Claim("user_id", session.User.UserId),
            new Claim(ClaimTypes.NameIdentifier, session.User.UserId),
            new Claim(ClaimTypes.Name, session.User.UserName),
            new Claim(ClaimTypes.AuthenticationMethod, "password"),
            new Claim("home_branch_id", session.User.HomeBranchId!),
            new Claim("bank_staff_flag", session.User.BankStaffFlag!.Value.ToString(CultureInfo.InvariantCulture))
        }, scheme));
}
