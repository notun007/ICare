using ICare.Application.AuthorizationLogs;

namespace ICare.Infrastructure.AuthorizationLogs;

// Explicit Development-only fixture. These rows are fictional, never fallback database results.
public sealed class SampleAuthorizationLogRepository : IAuthorizationLogRepository
{
    public Task<AuthorizationLogResult> GetAsync(AuthorizationLogFilter filter, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<AuthorizationLogRow> rows = (filter with { BranchId = filter.BranchId ?? "0001" }) == new AuthorizationLogFilter()
            ? Enumerable.Range(1, 3).Select(index => new AuthorizationLogRow
            {
                BranchId = "0001", QueueId = $"SAMPLE-{index:000}", FunctionId = "0633011",
                TableName = "EXAMPLE_PROFILE", TableRowid = $"SAMPLE-ROW-{index}",
                ColumnName = index == 1 ? "NOTIFICATION_FLAG" : index == 2 ? "DISPLAY_NAME" : "CONTACT_METHOD",
                DataType = "NVARCHAR2", OldValue = index == 1 ? "N" : index == 2 ? "Sample profile" : "Email",
                NewValue = index == 1 ? "Y" : index == 2 ? "Updated sample profile" : "SMS",
                ActionStatus = "M", Remarks = $"User Id: sample.user{index} Account No: 0000000{index}", MakeBy = "sample.maker",
                MakeDt = new DateTime(2026, 12, 1, 10, index * 5, 0), Auth1stBy = index == 3 ? "sample.checker" : null,
                Auth2ndBy = null, Auth1stDt = index == 3 ? new DateTime(2026, 12, 1, 11, 0, 0) : null,
                Auth2ndDt = null, PrimaryTableFlag = "Y", LogStatus = "U", TargetPath = "/sample/authorization",
                FunctionNm = "Sample profile maintenance", MenuId = "SAMPLE-MENU", AppMethodId = "01"
            }).ToArray() : [];
        return Task.FromResult(new AuthorizationLogResult(rows, IsSampleData: true));
    }
}
