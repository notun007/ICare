namespace ICare.Application.AuthorizationLogs;

public sealed class GetAuthorizationLogs(IAuthorizationLogRepository repository)
{
    public async Task<AuthorizationLogResult> ExecuteAsync(AuthorizationLogFilter filter, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = await repository.GetAsync(filter.NormalizeAndValidate(), cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        var items = result.Items.Select(row => row with
        {
            UserId = AuthorizationLogRemarks.ExtractUserId(row.Remarks),
            AccountNumber = AuthorizationLogRemarks.ExtractAccountNumber(row.Remarks) ?? row.Recipient?.Account
        }).ToArray();

        return result with { Items = items };
    }
}
