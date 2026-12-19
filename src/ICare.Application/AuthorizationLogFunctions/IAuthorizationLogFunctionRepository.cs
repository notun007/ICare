namespace ICare.Application.AuthorizationLogFunctions;

public interface IAuthorizationLogFunctionRepository
{
    Task<AuthorizationLogFunctionResult> GetAsync(
        AuthorizationLogFunctionFilter filter, CancellationToken cancellationToken);
}

public sealed class GetAuthorizationLogFunctions(IAuthorizationLogFunctionRepository repository)
{
    public Task<AuthorizationLogFunctionResult> ExecuteAsync(
        AuthorizationLogFunctionFilter filter, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return repository.GetAsync(filter.NormalizeAndValidate(), cancellationToken);
    }
}
