using System.Data;
using ICare.Application.AuthorizationLogFunctions;
using ICare.Application.Exceptions;
using ICare.Infrastructure.AuthorizationLogFunctions;
using ICare.Infrastructure.Persistence.Oracle;
using Microsoft.Extensions.Options;
using Oracle.ManagedDataAccess.Client;

namespace ICare.Tests;

public sealed class AuthorizationLogFunctionTests
{
    [Fact]
    public void Exact_procedure_signature_uses_three_inputs_and_named_output_cursor()
    {
        using var connection = new OracleConnection();
        var factory = new OracleProcedureCommandFactory(Options.Create(new OracleProcedureOptions()));
        using var command = factory.Create(connection, AuthorizationLogFunctionProcedure.Name,
            AuthorizationLogFunctionProcedure.Bind);

        Assert.Equal("is_admin.get_is_nft_auth_log_func_ibu", command.CommandText);
        Assert.Equal(CommandType.StoredProcedure, command.CommandType);
        Assert.True(command.BindByName);
        Assert.Equal(4, command.Parameters.Count);
        AssertParameter(command, "PBRANCH_ID", "0001");
        AssertParameter(command, "PUSER_ID", "nazifa.islam");
        AssertParameter(command, "PVERIFICATION_FLAG", "1");
        var cursor = command.Parameters["PAUTHORZ_LOG_FUNC_CURSOR"];
        Assert.Equal(OracleDbType.RefCursor, cursor.OracleDbType);
        Assert.Equal(ParameterDirection.Output, cursor.Direction);
    }

    [Fact]
    public void Cursor_mapping_uses_function_id_as_value_and_function_name_as_text()
    {
        using var table = new DataTable();
        table.Columns.Add("FUNCTION_ID", typeof(string));
        table.Columns.Add("FUNCTION_NM", typeof(string));
        table.Columns.Add("FAST_PATH_NO", typeof(string));
        table.Rows.Add("0633011", "Authorization Log", "42");
        using var reader = table.CreateDataReader();
        Assert.True(reader.Read());

        Assert.Equal(new AuthorizationLogFunction("0633011", "Authorization Log"),
            AuthorizationLogFunctionProcedure.Map(reader));
    }

    [Fact]
    public async Task Filters_are_trimmed_validated_and_forwarded()
    {
        var repository = new RecordingRepository();
        var query = new GetAuthorizationLogFunctions(repository);
        await query.ExecuteAsync(new(" 0001 ", " nazifa.islam ", " 1 "));
        Assert.Equal(new AuthorizationLogFunctionFilter(), repository.Filter);

        repository.Filter = null;
        await Assert.ThrowsAsync<RequestValidationException>(() =>
            query.ExecuteAsync(new(UserId: " ")));
        Assert.Null(repository.Filter);
    }

    [Fact]
    public async Task Sample_list_is_marked_and_uses_function_id_and_name()
    {
        var repository = new SampleAuthorizationLogFunctionRepository();
        var result = await repository.GetAsync(new(), default);
        Assert.True(result.IsSampleData);
        Assert.Equal(new AuthorizationLogFunction("0633011", "Sample authorization function"),
            Assert.Single(result.Items));
        Assert.Empty((await repository.GetAsync(new(BranchId: "9999"), default)).Items);
    }

    private static void AssertParameter(OracleCommand command, string name, string value)
    {
        var parameter = command.Parameters[name];
        Assert.Equal(OracleDbType.NVarchar2, parameter.OracleDbType);
        Assert.Equal(ParameterDirection.Input, parameter.Direction);
        Assert.Equal(value, parameter.Value);
    }

    private sealed class RecordingRepository : IAuthorizationLogFunctionRepository
    {
        public AuthorizationLogFunctionFilter? Filter { get; set; }

        public Task<AuthorizationLogFunctionResult> GetAsync(
            AuthorizationLogFunctionFilter filter, CancellationToken cancellationToken)
        {
            Filter = filter;
            return Task.FromResult(new AuthorizationLogFunctionResult([]));
        }
    }
}
