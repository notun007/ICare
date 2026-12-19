namespace ICare.Application.AuthorizationLogs;

public sealed record AuthorizationLogResult(IReadOnlyList<AuthorizationLogRow> Items, bool IsSampleData = false)
{
    public int TotalCount => Items.Count;
}
