using ICare.Application.Exceptions;
using ICare.Application.AuthorizationLogs;
using ICare.Infrastructure.Persistence.Oracle;

namespace ICare.Infrastructure.AuthorizationLogs;

public sealed class OracleAuthorizationLogAuthorizationRepository(IOracleProcedureExecutor procedures)
    : IAuthorizationLogAuthorizationRepository
{
    public Task<AuthorizationLogAuthorizationOutcome> AuthorizeAsync(
        AuthorizationLogAuthorizationCommand command, CancellationToken cancellationToken) => command.FunctionId switch
        {
            "0633011" => AuthorizeAndGrantAsync(command, cancellationToken),
            "0633010" => GrantAsync(command, cancellationToken),
            _ => throw new InvalidOperationException("The authorization function is not supported.")
        };

    private async Task<AuthorizationLogAuthorizationOutcome> GrantAsync(
        AuthorizationLogAuthorizationCommand command, CancellationToken cancellationToken)
    {
        var grant = command.FunctionId == "0633011"
            ? command with { QueueId = Guid.NewGuid().ToString("D") } : command;
        try
        {
            var result = await procedures.ExecuteAsync(GrantRolesAuthorizationProcedure.Name,
                parameters => GrantRolesAuthorizationProcedure.Bind(parameters, grant),
                parameters => GrantRolesAuthorizationProcedure.Map(parameters, grant), cancellationToken);
            return result with { QueueId = command.QueueId };
        }
        catch (RoleGrantException failure)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new(command.QueueId, false, failure.Message, GrantQueueId: grant.QueueId,
                GrantStage: failure.Stage, GrantCode: failure.Code);
        }
        catch (DataAccessException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new(command.QueueId, false, "Could not confirm the role grant.", GrantQueueId: grant.QueueId);
        }
    }

    private async Task<AuthorizationLogAuthorizationOutcome> AuthorizeAndGrantAsync(
        AuthorizationLogAuthorizationCommand command, CancellationToken cancellationToken)
    {
        AuthorizationLogAuthorizationOutcome? decision = null;
        try
        {
            decision = await procedures.ExecuteAsync(AuthorizationDecisionProcedure.Name,
                parameters => AuthorizationDecisionProcedure.Bind(parameters, command),
                parameters => AuthorizationDecisionProcedure.Map(parameters, command), cancellationToken);
            // A successful ADD may leave perrorcode null. Verify both null and zero against the original queue.
            if (decision.ErrorCode is not (null or 0)) return decision;

            cancellationToken.ThrowIfCancellationRequested();
            var verified = await procedures.ExecuteAsync(AuthorizationLogVerificationProcedure.Name,
                parameters => AuthorizationLogVerificationProcedure.Bind(parameters, command),
                AuthorizationLogVerificationProcedure.IsAuthorized, cancellationToken);
            if (!verified)
                return new(command.QueueId, false, "No confirmed primary authorization. Role grant skipped.", decision.ErrorCode);

            cancellationToken.ThrowIfCancellationRequested();
            var grant = await GrantAsync(command, cancellationToken);
            return grant with
            {
                ErrorCode = decision.ErrorCode,
                Message = grant.Success ? grant.Message : "Profile authorized. " + grant.Message
            };
        }
        catch (DataAccessException exception)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new(command.QueueId, false, decision is null
                ? exception.AuthorizationFailure ?? "Could not confirm authorization."
                : "Unable to verify the authorization log. Role grant skipped.", decision?.ErrorCode);
        }
    }
}
