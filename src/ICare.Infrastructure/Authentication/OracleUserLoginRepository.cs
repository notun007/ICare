using ICare.Application.Authentication;
using ICare.Application.Exceptions;
using ICare.Infrastructure.Persistence.Oracle;

namespace ICare.Infrastructure.Authentication;

public sealed class OracleUserLoginRepository(OracleStoredProcedureExecutor procedures) : IUserLoginRepository
{
    public async Task<UserLoginProfile?> FindAsync(string userId, CancellationToken cancellationToken)
    {
        try
        {
            var profiles = await procedures.QueryAsync(UserLoginProcedure.Name,
                parameters => UserLoginProcedure.Bind(parameters, userId), UserLoginProcedure.Map, cancellationToken);
            if (profiles.Count > 1) throw new DataAccessException("The user profile result is ambiguous.");
            return profiles.SingleOrDefault();
        }
        catch (InvalidOperationException)
        {
            // Includes absent/invalid Oracle connection configuration; never expose its contents.
            throw new DataAccessException("The login profile could not be retrieved.");
        }
    }
}
