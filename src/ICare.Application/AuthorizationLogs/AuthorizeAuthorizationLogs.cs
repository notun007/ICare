using ICare.Application.Exceptions;

namespace ICare.Application.AuthorizationLogs;

public sealed record AuthorizationLogAuthorizationRecord(string? BranchId, string? QueueId, string? UserId);

public sealed record AuthorizationLogAuthorizationRequest(
    string? FunctionId, IReadOnlyList<AuthorizationLogAuthorizationRecord?>? Records);

public sealed record AuthorizationLogAuthorizationCommand(
    string FunctionId, string BranchId, string QueueId, string UserId, string AuthorizerId);

public sealed record AuthorizationLogAuthorizationOutcome(
    string QueueId, bool Success, string Message, int? ErrorCode = null, string? Status = null,
    string? GrantQueueId = null, string? GrantStage = null, string? GrantCode = null);

public sealed record AuthorizationLogAuthorizationResult(IReadOnlyList<AuthorizationLogAuthorizationOutcome> Results)
{
    public int Total => Results.Count;
    public int Succeeded => Results.Count(result => result.Success);
    public int Failed => Results.Count(result => !result.Success);
}

public interface IAuthorizationLogAuthorizationRepository
{
    Task<AuthorizationLogAuthorizationOutcome> AuthorizeAsync(
        AuthorizationLogAuthorizationCommand command, CancellationToken cancellationToken);
}

public sealed class AuthorizeAuthorizationLogs(
    IAuthorizationLogAuthorizationRepository repository, GetAuthorizationLogs authorizationLogs)
{
    public const int MaximumBatchSize = 100;
    private static readonly HashSet<string> SupportedFunctions = ["0633010", "0633011"];

    public async Task<AuthorizationLogAuthorizationResult> ExecuteAsync(
        AuthorizationLogAuthorizationRequest request, string? authorizerId, string? homeBranchId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        var functionId = request.FunctionId?.Trim();
        var authorizer = authorizerId?.Trim();
        var homeBranch = homeBranchId?.Trim();
        var records = request.Records;
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrEmpty(functionId) || !SupportedFunctions.Contains(functionId))
            errors["functionId"] = ["Use a supported authorization function."];
        if (string.IsNullOrEmpty(authorizer) || authorizer.Length > 128)
            errors["authorizerId"] = ["An authenticated authorizer is required."];
        if (string.IsNullOrEmpty(homeBranch) || homeBranch.Length > 128)
            errors["homeBranchId"] = ["An authenticated home branch is required."];
        if (records is null || records.Count is < 1 or > MaximumBatchSize)
            errors["records"] = [$"Select between 1 and {MaximumBatchSize} records."];
        if (errors.Count > 0) throw new RequestValidationException(errors);

        var commands = new List<AuthorizationLogAuthorizationCommand>(records!.Count);
        for (var index = 0; index < records.Count; index++)
        {
            var record = records[index];
            if (record is null)
            {
                errors[$"records[{index}]"] = ["An authorization record is required."];
                continue;
            }
            var branchId = record.BranchId?.Trim() ?? string.Empty;
            var queueId = record.QueueId?.Trim() ?? string.Empty;
            var userId = record.UserId?.Trim() ?? string.Empty;
            var prefix = $"records[{index}]";
            if (queueId.Length is < 1 or > 128) errors[$"{prefix}.queueId"] = ["Queue ID is required and must use at most 128 characters."];
            if (userId.Length is < 1 or > 128) errors[$"{prefix}.userId"] = ["User ID is required and must use at most 128 characters."];
            if (branchId.Length is < 1 or > 128)
                errors[$"{prefix}.branchId"] = ["Branch ID is required and must use at most 128 characters."];
            commands.Add(new(functionId!, branchId, queueId, userId, authorizer!));
        }
        if (errors.Count > 0) throw new RequestValidationException(errors);

        var duplicateKeys = commands.GroupBy(command => (command.BranchId, command.QueueId))
            .Where(group => group.Count() > 1).Select(group => $"{group.Key.BranchId}/{group.Key.QueueId}").ToArray();
        if (duplicateKeys.Length > 0)
            throw new RequestValidationException(new Dictionary<string, string[]>
                { ["records"] = ["Do not submit the same authorization record more than once."] });

        var pending = await authorizationLogs.ExecuteAsync(
            new(homeBranch!, authorizer!, functionId!, LogStatus: "U", VerificationFlag: "1"), cancellationToken);
        for (var index = 0; index < commands.Count; index++)
        {
            var command = commands[index];
            if (!pending.Items.Any(row =>
                    string.Equals(row.BranchId?.Trim(), command.BranchId, StringComparison.Ordinal)
                    && string.Equals(row.QueueId?.Trim(), command.QueueId, StringComparison.Ordinal)
                    && string.Equals(row.UserId?.Trim(), command.UserId, StringComparison.Ordinal)))
                errors[$"records[{index}]"] = ["The record is no longer pending or does not match the authorization log."];
        }
        if (errors.Count > 0) throw new RequestValidationException(errors);

        var results = new List<AuthorizationLogAuthorizationOutcome>(commands.Count);
        foreach (var command in commands)
        {
            cancellationToken.ThrowIfCancellationRequested();
            results.Add(await repository.AuthorizeAsync(command, cancellationToken));
        }
        return new(results);
    }
}
