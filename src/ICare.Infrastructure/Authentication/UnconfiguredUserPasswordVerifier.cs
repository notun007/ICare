using ICare.Application.Authentication;
using ICare.Application.Exceptions;
using Microsoft.Extensions.Logging;

namespace ICare.Infrastructure.Authentication;

// Replace with the existing bank application's verifier when its contract is supplied.
// Never infer plaintext or a password format from the PASSWORD_STRING column's SQL type.
public sealed class UnconfiguredUserPasswordVerifier(ILogger<UnconfiguredUserPasswordVerifier> logger) : IUserPasswordVerifier
{
    public Task<bool> VerifyAsync(UserLoginProfile? profile, string password, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        logger.LogWarning("Login password verification is not configured. Integrate the established service verifier before enabling login.");
        throw new LoginUnavailableException();
    }
}
