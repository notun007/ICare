using ICare.Infrastructure.AuthorizationLogs;
using System.Data;
using System.Data.Common;
using ICare.Application.Exceptions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Oracle.ManagedDataAccess.Client;

namespace ICare.Infrastructure.Persistence.Oracle;

public interface IOracleProcedureExecutor
{
    Task<T> ExecuteAsync<T>(string procedureName, Action<OracleParameterCollection>? bindParameters,
        Func<OracleParameterCollection, T> mapOutput, CancellationToken cancellationToken = default);
}

// Used only by infrastructure repositories. Application contracts return typed DTOs/domain models.
public sealed class OracleStoredProcedureExecutor(
    IOracleConnectionFactory connections,
    OracleProcedureCommandFactory commands,
    IOptions<OracleProcedureOptions> options,
    ILogger<OracleStoredProcedureExecutor> logger) : IOracleProcedureExecutor
{
    public async Task ExecuteAsync(string procedureName,
        Action<OracleParameterCollection>? bindParameters = null, CancellationToken cancellationToken = default)
    {
        _ = await ExecuteAsync(procedureName, bindParameters, _ => true, cancellationToken);
    }

    // Map OUT/IN OUT values while the command and connection are alive. Repository mappings
    // must return plain application/domain values, not Oracle provider objects.
    public async Task<T> ExecuteAsync<T>(string procedureName,
        Action<OracleParameterCollection>? bindParameters, Func<OracleParameterCollection, T> mapOutput,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mapOutput);
        cancellationToken.ThrowIfCancellationRequested();
        await using var connection = connections.CreateConnection();
        await using var command = commands.Create(connection, procedureName, bindParameters);
        try
        {
            await connection.OpenAsync(cancellationToken);
            await command.ExecuteNonQueryAsync(cancellationToken);
            return mapOutput(command.Parameters);
        }
        catch (OracleException exception)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (procedureName == GrantRolesAuthorizationProcedure.Name)
            {
                var failure = RoleGrantException.FromOracle(exception.Number, exception.Message);
                logger.LogWarning("Role grant {GrantQueueId} failed at {Stage} with {Code}",
                    command.Parameters["pqueue_id"].Value, failure.Stage, failure.Code);
                throw failure;
            }
            if (exception.Number == 20000 && procedureName == AuthorizationDecisionProcedure.Name)
            {
                var reason = AuthorizationDecisionProcedure.DescribeRejection(exception.Message);
                logger.LogWarning("Oracle procedure {ProcedureName} failed with ORA-20000. {Reason}", procedureName, reason);
                throw new DataAccessException { AuthorizationFailure = reason };
            }
            var codes = System.Text.RegularExpressions.Regex.Matches(exception.Message, @"ORA-\d{5}").Select(match => match.Value).Distinct();
            logger.LogWarning("Oracle procedure {ProcedureName} failed with code {OracleErrorCode}. Oracle stack codes: {Codes}",
                procedureName, exception.Number, string.Join(", ", codes));
            throw new DataAccessException();
        }
    }
    // Reads the first result set (including a single OUT SYS_REFCURSOR). Bound output values
    // remain provider-specific and must be mapped to application DTOs inside the repository.
    public async Task<IReadOnlyList<T>> QueryAsync<T>(string procedureName,
        Action<OracleParameterCollection> bindParameters, Func<DbDataReader, T> map,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bindParameters);
        ArgumentNullException.ThrowIfNull(map);
        cancellationToken.ThrowIfCancellationRequested();
        var maxRows = options.Value.MaxRows;
        if (maxRows is < 1 or > 100_000)
            throw new InvalidOperationException("Oracle maximum rows must be between 1 and 100000.");
        await using var connection = connections.CreateConnection();
        await using var command = commands.Create(connection, procedureName, bindParameters);
        try
        {
            await connection.OpenAsync(cancellationToken);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            var results = new List<T>();
            while (await reader.ReadAsync(cancellationToken))
            {
                if (results.Count >= maxRows)
                    throw new DataAccessException("The database result exceeded the configured row limit. Use a paginated procedure.");
                results.Add(map(reader));
            }
            return results;
        }
        catch (OracleException exception)
        {
            cancellationToken.ThrowIfCancellationRequested();
            logger.LogWarning("Oracle stored procedure query failed with code {OracleErrorCode}", exception.Number);
            throw new DataAccessException();
        }
    }
}

