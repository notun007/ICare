using ICare.Application.AuthorizationLogs;

namespace ICare.Infrastructure.AuthorizationLogs;

public sealed class SampleAuthorizationLogAuthorizationRepository : IAuthorizationLogAuthorizationRepository
{
    public Task<AuthorizationLogAuthorizationOutcome> GrantAsync(
        AuthorizationLogAuthorizationCommand command, CancellationToken cancellationToken) =>
        AuthorizeAsync(command, cancellationToken);

    public Task<AuthorizationLogAuthorizationOutcome> AuthorizeAsync(
        AuthorizationLogAuthorizationCommand command, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new AuthorizationLogAuthorizationOutcome(
            command.QueueId, true, "Sample record authorized successfully."));
    }
}
