using ICare.Application.AuthorizationLogFunctions;

namespace ICare.Infrastructure.AuthorizationLogFunctions;

public sealed class SampleAuthorizationLogFunctionRepository : IAuthorizationLogFunctionRepository
{
    public Task<AuthorizationLogFunctionResult> GetAsync(
        AuthorizationLogFunctionFilter filter, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<AuthorizationLogFunction> items = filter == new AuthorizationLogFunctionFilter()
            ? [new("0633011", "Sample authorization function")]
            : [];
        return Task.FromResult(new AuthorizationLogFunctionResult(items, IsSampleData: true));
    }
}
