namespace ICare.Application.AuthorizationLogs;

public interface IAuthorizationLogRepository
{
    Task<AuthorizationLogResult> GetAsync(AuthorizationLogFilter filter, CancellationToken cancellationToken);
}
