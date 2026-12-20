using ICare.Application.Exceptions;

namespace ICare.Application.Authentication;

public sealed class LoginUser(IUserLoginRepository users, IUserPasswordVerifier passwords, LoginAuthorizationPolicy authorizationPolicy)
{
    public async Task<SignedInUser?> ExecuteAsync(string? userId, string? password, CancellationToken cancellationToken = default)
    {
        var errors = new Dictionary<string, string[]>();
        var trimmedUserId = userId?.Trim();
        if (string.IsNullOrEmpty(trimmedUserId) || trimmedUserId.Length > 200)
            errors["userId"] = ["Enter a User Id of 1–200 characters."];
        if (string.IsNullOrEmpty(password) || password.Length > 256)
            errors["password"] = ["Enter a password of 1–256 characters."];
        if (errors.Count > 0) throw new RequestValidationException(errors);
        cancellationToken.ThrowIfCancellationRequested();
        if (!authorizationPolicy.IsConfigured) throw new LoginUnavailableException();
        var profile = await users.FindAsync(trimmedUserId!, cancellationToken);
        if (profile is null || !profile.IsActive || profile.IsClosed
            || !string.Equals(profile.UserId, trimmedUserId, StringComparison.Ordinal)
            || !authorizationPolicy.AllowsProfile(profile.HomeBranchId, profile.BankStaffFlag)) return null;
        if (!await passwords.VerifyAsync(profile, password!, cancellationToken)) return null;
        if (profile.RequiresPasswordChange)
            throw new LoginUnavailableException();
        return new SignedInUser(profile.UserId, profile.UserName, profile.HomeBranchId,
            BankStaffFlag: profile.BankStaffFlag, CustomerId: profile.CustomerId,
            UserAddress: profile.UserAddress, AccountNumber: profile.AccountNumber);
    }
}
