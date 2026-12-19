using ICare.Application.AuthorizationLogFunctions;
using ICare.Infrastructure.Persistence.Oracle;

namespace ICare.Infrastructure.AuthorizationLogFunctions;

public sealed class OracleAuthorizationLogFunctionRepository(OracleStoredProcedureExecutor procedures)
    : IAuthorizationLogFunctionRepository
{
    public async Task<AuthorizationLogFunctionResult> GetAsync(
        AuthorizationLogFunctionFilter filter, CancellationToken cancellationToken)
    {
        var rows = await procedures.QueryAsync(AuthorizationLogFunctionProcedure.Name,
            AuthorizationLogFunctionProcedure.Bind,
            AuthorizationLogFunctionProcedure.Map, cancellationToken);
        return new AuthorizationLogFunctionResult(rows);
    }
}
