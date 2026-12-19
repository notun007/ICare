# Adding a stored procedure feature

The following names and signatures are illustrative only. No database object or business endpoint is created by this guide. Replace them with the DBA-provided procedure contract before implementing a feature.

## Layer responsibilities

1. Add a feature DTO/repository interface in ICare.Application (and real business models/rules in Domain when needed).
2. Implement the repository in ICare.Infrastructure. Keep procedure names, Oracle types and result-column mappings here.
3. Register the implementation in AddInfrastructure.
4. Add an application use case that accepts the repository interface.
5. Add an API controller that calls that use case. Validate/authorize inputs before invoking writes.

Example application contract:

```csharp
public sealed record CustomerSummary(long Id, string? Name);

public interface ICustomerReadRepository
{
    Task<IReadOnlyList<CustomerSummary>> GetAsync(long customerId, CancellationToken token);
}
```

Example infrastructure repository method, assuming an injected OracleStoredProcedureExecutor named procedures and an actual procedure with these parameters/result columns:

```csharp
public Task<IReadOnlyList<CustomerSummary>> GetAsync(long customerId, CancellationToken token)
    => procedures.QueryAsync(
        "APP.PKG_CUSTOMER.GET_BY_ID",
        parameters =>
        {
            parameters.Add("p_customer_id", OracleDbType.Int64).Value = customerId;
            parameters.Add("p_rows", OracleDbType.RefCursor).Direction = ParameterDirection.Output;
        },
        row => new CustomerSummary(
            row.GetInt64(row.GetOrdinal("CUSTOMER_ID")),
            row.IsDBNull(row.GetOrdinal("CUSTOMER_NAME"))
                ? null : row.GetString(row.GetOrdinal("CUSTOMER_NAME"))),
        token);
```

Use explicit OracleDbType and parameter names exactly matching the procedure. Set string sizes explicitly, especially OUT/IN OUT strings. Use DBNull.Value for database NULL. Do not concatenate input into SQL, call DeriveParameters to discover contracts at runtime, or accept procedure names from HTTP clients.

## Writes and output parameters

For an existing write procedure without returned values, call ExecuteAsync with its named input parameters. For scalar output, use the generic ExecuteAsync overload:

```csharp
var message = await procedures.ExecuteAsync(
    "APP.PKG_CUSTOMER.UPDATE_NAME",
    parameters =>
    {
        parameters.Add("p_customer_id", OracleDbType.Int64).Value = customerId;
        parameters.Add("p_name", OracleDbType.Varchar2, 200).Value = (object?)name ?? DBNull.Value;
        parameters.Add("p_message", OracleDbType.Varchar2, 4000).Direction = ParameterDirection.Output;
    },
    parameters => parameters["p_message"].Value is Oracle.ManagedDataAccess.Types.OracleString value
        && !value.IsNull ? value.Value : null,
    token);
```

The output mapper runs before disposal. Convert OracleDecimal, OracleString, LOBs and nulls into plain application/domain values within the repository. Never return provider objects, readers, parameters or connections from an application repository interface. QueryAsync reads only the first result set; multiple REF CURSORs and combined cursor/scalar-output contracts need a dedicated repository implementation. Do not use the output mapper to return a live cursor/LOB to another layer.

The executor opens/disposes a connection per call and does not begin a transaction spanning calls. Confirm procedure commit/rollback behavior with the DBA. If a use case requires multiple calls in one transaction, implement that explicit transaction boundary in Infrastructure before exposing the operation. Do not automatically retry writes after uncertain connection failures.

QueryAsync throws if rows exceed Oracle:MaxRows rather than silently truncating. Pagination and filters belong in the procedure. Command timeout and CancellationToken are passed to ODP.NET. No schema generation or migration tooling is involved.

## Testing

Run dotnet test iCare.sln -c Release. Included tests construct commands on closed connections, validate layer boundaries and limits, and prove pre-cancelled calls do not acquire a connection. They do not execute procedures or verify Oracle server connectivity. Add feature use-case tests with fake application repository implementations, and approved integration tests against real procedure signatures separately.

References: [OracleCommand members](https://docs.oracle.com/en/database/oracle/oracle-database/26/odpnt/OracleCommandMembers.html), [Oracle REF CURSOR handling](https://docs.oracle.com/en/database/oracle/oracle-database/26/odpnt/featRefCursor.html).

