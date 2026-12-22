namespace ICare.Application.AuthorizationLogs;

// Read model of the supplied cursor, not a database-generated entity. Identifiers remain
// strings to preserve leading zeroes and avoid JavaScript numeric precision loss.
public sealed record AuthorizationLogRow
{
    public string? BranchId { get; init; }
    public string? QueueId { get; init; }
    public string? FunctionId { get; init; }
    public string? TableName { get; init; }
    public string? TableRowid { get; init; }
    public string? ColumnName { get; init; }
    public string? DataType { get; init; }
    public string? OldValue { get; init; }
    public string? NewValue { get; init; }
    public string? ActionStatus { get; init; }
    public string? Remarks { get; init; }
    public string? UserId { get; init; }
    public string? AccountNumber { get; init; }
    public string? MakeBy { get; init; }
    public DateTime? MakeDt { get; init; }
    public string? Auth1stBy { get; init; }
    public string? Auth2ndBy { get; init; }
    public DateTime? Auth1stDt { get; init; }
    public DateTime? Auth2ndDt { get; init; }
    public string? PrimaryTableFlag { get; init; }
    public string? LogStatus { get; init; }
    public string? TargetPath { get; init; }
    public string? FunctionNm { get; init; }
    public string? MenuId { get; init; }
    public string? AppMethodId { get; init; }
}
