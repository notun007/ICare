using ICare.Application.AuthorizationLogs;
using ICare.Infrastructure.Persistence.Oracle;

namespace ICare.Infrastructure.AuthorizationLogs;

public sealed class OracleAuthorizationLogRepository(OracleStoredProcedureExecutor procedures) : IAuthorizationLogRepository
{
    public async Task<AuthorizationLogResult> GetAsync(AuthorizationLogFilter filter, CancellationToken cancellationToken)
    {
        var rows = await procedures.QueryAsync(AuthorizationLogProcedure.Name,
            parameters => AuthorizationLogProcedure.Bind(parameters, filter), AuthorizationLogProcedure.Map, cancellationToken);
        return new AuthorizationLogResult(rows);
    }
}
