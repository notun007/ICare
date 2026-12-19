namespace ICare.Application.AuthorizationLogs;

public sealed class GetAuthorizationLogs(IAuthorizationLogRepository repository)
{
    public Task<AuthorizationLogResult> ExecuteAsync(AuthorizationLogFilter filter, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return repository.GetAsync(filter.NormalizeAndValidate(), cancellationToken);
    }
}
