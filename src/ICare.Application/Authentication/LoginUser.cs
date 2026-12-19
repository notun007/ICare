using ICare.Application.Exceptions;

namespace ICare.Application.Authentication;

public sealed class LoginUser(IUserLoginRepository users, IUserPasswordVerifier passwords, LoginPolicy? policy = null)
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
        var profile = await users.FindAsync(trimmedUserId!, cancellationToken);
        if (policy?.AllowProfileLookupLogin == true)
        {
            if (profile is null || !profile.IsActive || profile.IsClosed
                || !string.Equals(profile.UserId, trimmedUserId, StringComparison.Ordinal)) return null;
            return new SignedInUser(profile.UserId, profile.UserName, profile.HomeBranchId, IsProfilePreview: true);
        }
        // Missing verifier fails closed even for an unknown user, without disclosing profile existence.
        var verified = await passwords.VerifyAsync(profile, password!, cancellationToken);
        if (!verified || profile is null || !profile.IsActive || profile.IsClosed
            || !string.Equals(profile.UserId, trimmedUserId, StringComparison.Ordinal)) return null;
        if (profile.RequiresPasswordChange)
            throw new LoginUnavailableException();
        return new SignedInUser(profile.UserId, profile.UserName, profile.HomeBranchId);
    }
}
