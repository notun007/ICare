using System.Data;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Oracle.ManagedDataAccess.Client;

namespace ICare.Infrastructure.Persistence.Oracle;

public sealed partial class OracleProcedureCommandFactory(IOptions<OracleProcedureOptions> options)
{
    public OracleCommand Create(OracleConnection connection, string procedureName,
        Action<OracleParameterCollection>? bindParameters = null)
    {
        ArgumentNullException.ThrowIfNull(connection);
        if (string.IsNullOrWhiteSpace(procedureName) || !ProcedureNamePattern().IsMatch(procedureName))
            throw new ArgumentException("Use a procedure name, optionally qualified by schema and package.", nameof(procedureName));

        var timeout = options.Value.CommandTimeoutSeconds;
        if (timeout is < 1 or > 300)
            throw new InvalidOperationException("Oracle command timeout must be between 1 and 300 seconds.");

        var command = connection.CreateCommand();
        try
        {
            command.CommandText = procedureName;
            command.CommandType = CommandType.StoredProcedure;
            command.BindByName = true;
            command.CommandTimeout = timeout;
            bindParameters?.Invoke(command.Parameters);
            return command;
        }
        catch
        {
            command.Dispose();
            throw;
        }
    }

    // Restrict this helper to ordinary Oracle identifiers; never accept SQL or PL/SQL blocks.
    [GeneratedRegex(@"\A[A-Za-z][A-Za-z0-9_$#]{0,127}(?:\.[A-Za-z][A-Za-z0-9_$#]{0,127}){0,2}\z", RegexOptions.CultureInvariant)]
    private static partial Regex ProcedureNamePattern();
}
