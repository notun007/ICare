namespace ICare.Infrastructure.Persistence.Oracle;

public sealed class OracleProcedureOptions
{
    public const string SectionName = "Oracle";
    public int CommandTimeoutSeconds { get; set; } = 60;
    public int MaxRows { get; set; } = 1000;
}
