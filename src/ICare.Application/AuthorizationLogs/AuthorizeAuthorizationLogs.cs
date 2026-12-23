using ICare.Application.Exceptions;

namespace ICare.Application.AuthorizationLogs;

public sealed record AuthorizationLogAuthorizationRecord(string? BranchId, string? QueueId, string? UserId, string? ReviewedEmail = null);

public sealed record AuthorizationLogAuthorizationRequest(
    string? FunctionId, IReadOnlyList<AuthorizationLogAuthorizationRecord?>? Records);

public sealed record AuthorizationLogAuthorizationCommand(
    string FunctionId, string BranchId, string QueueId, string UserId, string AuthorizerId, string? ReviewedEmail = null);

public sealed record AuthorizationLogAuthorizationOutcome(
    string QueueId, bool Success, string Message, int? ErrorCode = null, string? Status = null,
    string? GrantQueueId = null, string? GrantStage = null, string? GrantCode = null,
    string? EmailStatus = null, string? TokenStatus = null);

public sealed record AuthorizationLogAuthorizationResult(IReadOnlyList<AuthorizationLogAuthorizationOutcome> Results)
{
    public int Total => Results.Count;
    public int Succeeded => Results.Count(result => result.Success);
    public int Failed => Results.Count(result => !result.Success);
}

public interface IAuthorizationLogAuthorizationRepository
{
    Task<AuthorizationLogAuthorizationOutcome> GrantAsync(
        AuthorizationLogAuthorizationCommand command, CancellationToken cancellationToken);
    Task<AuthorizationLogAuthorizationOutcome> AuthorizeAsync(
        AuthorizationLogAuthorizationCommand command, CancellationToken cancellationToken);
}

public sealed record EmailPreview(string QueueId, string? Email);

public interface IEmailPreview
{
    Task<string?> ReadAsync(AuthorizationLogAuthorizationCommand command, AuthorizationLogRow row, CancellationToken token);
}

public interface ITokenRegistration
{
    Task<string> RegisterAsync(AuthorizationLogAuthorizationCommand command, AuthorizationLogRow row,
        CancellationToken cancellationToken);
}

public interface IWelcomeMail
{
    Task<string> SendAsync(AuthorizationLogAuthorizationCommand command, AuthorizationLogRow row,
        CancellationToken cancellationToken);
}

public sealed class AuthorizeAuthorizationLogs(
    IAuthorizationLogAuthorizationRepository repository, GetAuthorizationLogs authorizationLogs, IWelcomeMail? welcomeMail = null, IEmailPreview? preview = null,
    ITokenRegistration? tokenRegistration = null)
{
    public const int MaximumBatchSize = 100;
    private static readonly HashSet<string> SupportedFunctions = ["0633010", "0633011"];

    private async Task<(List<AuthorizationLogAuthorizationCommand> Commands,
        Dictionary<(string Branch, string Queue), AuthorizationLogRow> Selected)> ValidateAsync(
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
            commands.Add(new(functionId!, branchId, queueId, userId, authorizer!, record.ReviewedEmail));
        }
        if (errors.Count > 0) throw new RequestValidationException(errors);

        var duplicateKeys = commands.GroupBy(command => (command.BranchId, command.QueueId))
            .Where(group => group.Count() > 1).Select(group => $"{group.Key.BranchId}/{group.Key.QueueId}").ToArray();
        if (duplicateKeys.Length > 0)
            throw new RequestValidationException(new Dictionary<string, string[]>
                { ["records"] = ["Do not submit the same authorization record more than once."] });

        var selected = new Dictionary<(string Branch, string Queue), AuthorizationLogRow>();
        var pending = await authorizationLogs.ExecuteAsync(
            new(homeBranch!, authorizer!, functionId!, LogStatus: "U", VerificationFlag: "1"), cancellationToken);
        for (var index = 0; index < commands.Count; index++)
        {
            var command = commands[index];
            var match = pending.Items.FirstOrDefault(row =>
                    string.Equals(row.BranchId?.Trim(), command.BranchId, StringComparison.Ordinal)
                    && string.Equals(row.QueueId?.Trim(), command.QueueId, StringComparison.Ordinal)
                    && string.Equals(row.UserId?.Trim(), command.UserId, StringComparison.Ordinal));
            if (match is null)
                errors[$"records[{index}]"] = ["The record is no longer pending or does not match the authorization log."];
            else selected.Add((command.BranchId, command.QueueId), match);
        }
        if (errors.Count > 0) throw new RequestValidationException(errors);

        return (commands, selected);
    }

    public async Task<IReadOnlyList<EmailPreview>> PreviewAsync(AuthorizationLogAuthorizationRequest request,
        string authorizer, string branch, CancellationToken token)
    {
        if (request.FunctionId?.Trim() != "0633011")
            throw new RequestValidationException(new Dictionary<string, string[]> { ["functionId"] = ["Select function 0633011."] });
        var (commands, selected) = await ValidateAsync(request, authorizer, branch, token);
        var result = new List<EmailPreview>();
        foreach (var command in commands)
        {
            token.ThrowIfCancellationRequested();
            var row = selected[(command.BranchId, command.QueueId)];
            var email = preview is null ? null : await preview.ReadAsync(command, row, token);
            result.Add(new(command.QueueId, email));
        }
        return result;
    }

    public async Task<AuthorizationLogAuthorizationResult> ExecuteAsync(
        AuthorizationLogAuthorizationRequest request, string? authorizerId, string? homeBranchId,
        CancellationToken cancellationToken = default)
    {
        var (commands, selected) = await ValidateAsync(request, authorizerId, homeBranchId, cancellationToken);
        var results = new List<AuthorizationLogAuthorizationOutcome>(commands.Count);
        foreach (var command in commands)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var outcome = await repository.AuthorizeAsync(command, cancellationToken);
            if (command.FunctionId == "0633011" && outcome.Success)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var row = selected[(command.BranchId, command.QueueId)];
                var registration = tokenRegistration?.RegisterAsync(command, row, cancellationToken);
                var emailStatus = welcomeMail is null ? null : await welcomeMail.SendAsync(command, row, cancellationToken);
                var tokenStatus = registration is null ? null : await registration;
                cancellationToken.ThrowIfCancellationRequested();
                var grant = await repository.GrantAsync(command, cancellationToken);
                outcome = grant with
                {
                    ErrorCode = outcome.ErrorCode,
                    EmailStatus = emailStatus,
                    TokenStatus = tokenStatus,
                    Message = grant.Success ? grant.Message : "Profile authorized. " + grant.Message
                };
            }
            results.Add(outcome);
        }
        return new(results);
    }
}
