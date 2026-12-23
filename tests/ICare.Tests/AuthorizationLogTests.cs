using System.Data;
using System.Security.Claims;
using System.Text.Json;
using ICare.Api.Controllers;
using ICare.Application.AuthorizationLogs;
using ICare.Application.AuthorizationLogFunctions;
using ICare.Application.Exceptions;
using ICare.Infrastructure;
using ICare.Infrastructure.AuthorizationLogs;
using ICare.Infrastructure.AuthorizationLogFunctions;
using ICare.Infrastructure.Persistence.Oracle;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Oracle.ManagedDataAccess.Client;
using Oracle.ManagedDataAccess.Types;

namespace ICare.Tests;

public sealed class AuthorizationLogTests
{
    [Fact]
    public void Exact_procedure_signature_uses_nvarchar_inputs_and_named_output_cursor()
    {
        using var connection = new OracleConnection();
        var factory = new OracleProcedureCommandFactory(Options.Create(new OracleProcedureOptions()));
        using var command = factory.Create(connection, AuthorizationLogProcedure.Name,
            parameters => AuthorizationLogProcedure.Bind(parameters, new AuthorizationLogFilter()));
        Assert.Equal("is_admin.get_is_sms_nft_authorz_log_ibu", command.CommandText);
        Assert.Equal(CommandType.StoredProcedure, command.CommandType);
        Assert.True(command.BindByName);
        Assert.Equal(ConnectionState.Closed, connection.State);
        string[] names = ["pbranch_id", "puser_id", "pfunction", "plog_status", "pVERIFICATION_FLAG"];
        string[] values = ["0001", "nazifa.islam", "0633011", "U", "1"];
        Assert.Equal(6, command.Parameters.Count);
        for (var index = 0; index < names.Length; index++)
        {
            var parameter = command.Parameters[names[index]];
            Assert.Equal(OracleDbType.NVarchar2, parameter.OracleDbType);
            Assert.Equal(ParameterDirection.Input, parameter.Direction);
            Assert.Equal(values[index], parameter.Value);
        }
        var cursor = command.Parameters["psms_nft_authorz_log_cursor"];
        Assert.Equal(OracleDbType.RefCursor, cursor.OracleDbType);
        Assert.Equal(ParameterDirection.Output, cursor.Direction);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Cursor_mapping_covers_all_23_columns_and_preserves_null_dates_and_large_identifiers(bool includeRecipient)
    {
        var date = new DateTime(2026, 12, 1, 12, 34, 56, DateTimeKind.Unspecified);
        using var table = new DataTable();
        string[] columns = ["branch_id", "queue_id", "function_id", "table_name", "table_rowid", "column_name",
            "data_type", "old_value", "new_value", "action_status", "remarks", "make_by", "make_dt",
            "auth_1st_by", "auth_2nd_by", "auth_1st_dt", "auth_2nd_dt", "primary_table_flag", "log_status",
            "target_path", "function_nm", "menu_id", "app_method_id"];
        foreach (var column in columns) table.Columns.Add(column.ToUpperInvariant(), typeof(object));
        table.Rows.Add("0001", new OracleDecimal("12345678901234567890123456789012345678"), "0633011", "TEST_TABLE", "TEST_ROW",
            "TEST_COLUMN", "NVARCHAR2", DBNull.Value, "বাংলা <script>not executable</script>", "M", "Test remark", "maker",
            date, "checker", DBNull.Value, date, DBNull.Value, "Y", "U", "/test/path", "Test function", 12m, "01");
        if (includeRecipient)
        {
            foreach (var name in new[] { "PROFILE_USER_ID", "ACC_NO", "EMAIL_ADDRESS", "IS_USER_CREATION_EMAIL_SENT" })
                table.Columns.Add(name, typeof(object));
            table.Rows[0]["PROFILE_USER_ID"] = "test13";
            table.Rows[0]["ACC_NO"] = "00123456789";
            table.Rows[0]["EMAIL_ADDRESS"] = "private-ciphertext";
            table.Rows[0]["IS_USER_CREATION_EMAIL_SENT"] = 0;
        }
        using var reader = table.CreateDataReader();
        Assert.True(reader.Read());
        var result = AuthorizationLogProcedure.Map(reader);
        if (includeRecipient)
        {
            Assert.Equal("private-ciphertext", result.Recipient!.EncryptedEmail);
            Assert.False(result.Recipient.AlreadySent);
            Assert.DoesNotContain("private-ciphertext", System.Text.Json.JsonSerializer.Serialize(result));
            result = result with { Recipient = null };
        }
        Assert.Equal(new AuthorizationLogRow
        {
            BranchId = "0001", QueueId = "12345678901234567890123456789012345678", FunctionId = "0633011",
            TableName = "TEST_TABLE", TableRowid = "TEST_ROW", ColumnName = "TEST_COLUMN", DataType = "NVARCHAR2",
            OldValue = null, NewValue = "বাংলা <script>not executable</script>", ActionStatus = "M", Remarks = "Test remark",
            MakeBy = "maker", MakeDt = date, Auth1stBy = "checker", Auth2ndBy = null, Auth1stDt = date, Auth2ndDt = null,
            PrimaryTableFlag = "Y", LogStatus = "U", TargetPath = "/test/path", FunctionNm = "Test function", MenuId = "12", AppMethodId = "01"
        }, result);
        Assert.Equal(DateTimeKind.Unspecified, result.MakeDt!.Value.Kind);
    }

    [Fact]
    public void Missing_cursor_columns_fail_without_leaking_provider_errors()
    {
        using var table = new DataTable();
        table.Columns.Add("BRANCH_ID", typeof(string));
        table.Rows.Add("0001");
        using var reader = table.CreateDataReader();
        reader.Read();
        var exception = Assert.Throws<DataAccessException>(() => AuthorizationLogProcedure.Map(reader));
        Assert.Null(exception.InnerException);
    }

    [Theory]
    [InlineData("User Id: sample22 Account No: 00000012345", "sample22", "00000012345")]
    [InlineData("User ID: sample.user, Account No: 000012345678", "sample.user", "000012345678")]
    [InlineData("ACC_NO=000123; USER_ID=sample-user", "sample-user", "000123")]
    [InlineData("UserId: 'sample@example.test'; A/C No. - 0001-2345", "sample@example.test", "0001-2345")]
    [InlineData("Account Number: 000001", null, "000001")]
    [InlineData("User ID: sample.user", "sample.user", null)]
    [InlineData("Queue 123456; made by sample.user", null, null)]
    [InlineData("Account No: 123ABC", null, null)]
    [InlineData(null, null, null)]
    public async Task Grid_query_extracts_labeled_identifiers_and_preserves_original_remarks(string? remarks, string? userId, string? accountNumber)
    {
        var repository = new RecordingRepository
        {
            Result = new AuthorizationLogResult([new AuthorizationLogRow { Remarks = remarks }])
        };
        var result = await new GetAuthorizationLogs(repository).ExecuteAsync(new());
        var row = Assert.Single(result.Items);
        Assert.Equal(userId, row.UserId);
        Assert.Equal(accountNumber, row.AccountNumber);
        Assert.Equal(remarks, row.Remarks);

        using var json = JsonDocument.Parse(JsonSerializer.Serialize(row, JsonSerializerOptions.Web));
        Assert.Equal(userId, json.RootElement.GetProperty("userId").GetString());
        Assert.Equal(accountNumber, json.RootElement.GetProperty("accountNumber").GetString());
        Assert.Equal(remarks, json.RootElement.GetProperty("remarks").GetString());
    }

    [Theory]
    [InlineData("0001", " ", "valid", "U", "1")]
    [InlineData("0001", "valid", "", "U", "1")]
    [InlineData("0001", "valid", "valid", "", "1")]
    [InlineData("0001", "valid", "valid", "U", " ")]
    public async Task Invalid_filters_never_reach_the_repository(string branch, string user, string function, string status, string flag)
    {
        var repository = new RecordingRepository();
        await Assert.ThrowsAsync<RequestValidationException>(() => new GetAuthorizationLogs(repository)
            .ExecuteAsync(new(branch, user, function, status, flag)));
        Assert.Null(repository.Filter);
    }

    [Fact]
    public async Task Oversized_filter_is_rejected_and_trimmed_defaults_are_forwarded_with_cancellation()
    {
        var repository = new RecordingRepository();
        var query = new GetAuthorizationLogs(repository);
        await Assert.ThrowsAsync<RequestValidationException>(() => query.ExecuteAsync(new(BranchId: new string('b', 129))));
        await Assert.ThrowsAsync<RequestValidationException>(() => query.ExecuteAsync(new(UserId: new string('a', 129))));
        using var cancellation = new CancellationTokenSource();
        var result = await query.ExecuteAsync(new(" 0001 ", " nazifa.islam ", " 0633011 ", " U ", " 1 "), cancellation.Token);
        Assert.Equal(new AuthorizationLogFilter(), repository.Filter);
        Assert.Equal(cancellation.Token, repository.Token);
        Assert.Empty(result.Items);
        Assert.Equal(0, result.TotalCount);
        cancellation.Cancel();
        repository.Filter = null;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => query.ExecuteAsync(new(), cancellation.Token));
        Assert.Null(repository.Filter);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(" ", null)]
    [InlineData("0002", "0002")]
    [InlineData(" 0002 ", "0002")]
    public async Task Grid_passes_authenticated_home_branch_and_filters_the_results_by_selection(string? inputBranch, string? expectedBranch)
    {
        var repository = new RecordingRepository
        {
            Result = new AuthorizationLogResult([new() { BranchId = "0001" }, new() { BranchId = "0002" }])
        };
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim("user_id", "signed-in.user"), new Claim("home_branch_id", "0001")], "Bearer"))
        };
        context.Request.QueryString = new QueryString("?userId=ignored&logStatus=A&verificationFlag=0");
        var controller = new AuthorizationLogsController(new GetAuthorizationLogs(repository))
            { ControllerContext = new ControllerContext { HttpContext = context } };

        var response = Assert.IsType<OkObjectResult>((await controller.Get("0042", inputBranch, default)).Result);
        var result = Assert.IsType<AuthorizationLogResult>(response.Value);
        if (expectedBranch is null) Assert.Equal(2, result.TotalCount);
        else Assert.Equal(expectedBranch, Assert.Single(result.Items).BranchId);
        var filter = Assert.IsType<AuthorizationLogFilter>(repository.Filter);
        Assert.Equal(new AuthorizationLogFilter("0001", "signed-in.user", "0042", "U", "1"), filter);
        using var command = new OracleCommand();
        AuthorizationLogProcedure.Bind(command.Parameters, filter);
        Assert.Equal("0001", command.Parameters["pbranch_id"].Value);
    }

    [Fact]
    public async Task Grid_requires_authenticated_home_branch_even_when_a_branch_is_selected()
    {
        var repository = new RecordingRepository();
        var controller = new AuthorizationLogsController(new GetAuthorizationLogs(repository))
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("user_id", "signed-in.user")], "Bearer"))
                }
            }
        };
        Assert.IsType<ForbidResult>((await controller.Get("0042", "0001", default)).Result);
        Assert.Null(repository.Filter);
    }

    [Fact]
    public async Task Sample_data_is_marked_and_nonmatching_filters_return_empty_results()
    {
        var repository = new SampleAuthorizationLogRepository();
        var result = await repository.GetAsync(new(), default);
        Assert.True(result.IsSampleData);
        Assert.Equal(3, result.TotalCount);
        Assert.All(result.Items, row => Assert.StartsWith("SAMPLE-", row.QueueId));
        var empty = await repository.GetAsync(new(BranchId: "9999"), default);
        Assert.True(empty.IsSampleData);
        Assert.Empty(empty.Items);
    }

    [Fact]
    public void Sample_mode_is_explicit_and_rejected_outside_development()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>
            { ["AuthorizationLogs:UseSampleData"] = "true" }).Build();
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddInfrastructure(configuration));
        using var sample = new ServiceCollection().AddLogging().AddInfrastructure(configuration, allowSampleData: true).BuildServiceProvider();
        using var sampleScope = sample.CreateScope();
        Assert.IsType<SampleAuthorizationLogRepository>(sampleScope.ServiceProvider.GetRequiredService<IAuthorizationLogRepository>());
        Assert.IsType<SampleAuthorizationLogFunctionRepository>(sampleScope.ServiceProvider.GetRequiredService<IAuthorizationLogFunctionRepository>());
        Assert.IsType<SampleAuthorizationLogAuthorizationRepository>(sampleScope.ServiceProvider.GetRequiredService<IAuthorizationLogAuthorizationRepository>());
        using var real = new ServiceCollection().AddLogging().AddInfrastructure(new ConfigurationBuilder().Build()).BuildServiceProvider();
        using var realScope = real.CreateScope();
        Assert.IsType<OracleAuthorizationLogRepository>(realScope.ServiceProvider.GetRequiredService<IAuthorizationLogRepository>());
        Assert.IsType<OracleAuthorizationLogFunctionRepository>(realScope.ServiceProvider.GetRequiredService<IAuthorizationLogFunctionRepository>());
        Assert.IsType<OracleAuthorizationLogAuthorizationRepository>(realScope.ServiceProvider.GetRequiredService<IAuthorizationLogAuthorizationRepository>());
    }

    private sealed class RecordingRepository : IAuthorizationLogRepository
    {
        public AuthorizationLogResult Result { get; init; } = new([]);
        public AuthorizationLogFilter? Filter { get; set; }
        public CancellationToken Token { get; private set; }
        public Task<AuthorizationLogResult> GetAsync(AuthorizationLogFilter filter, CancellationToken cancellationToken)
        {
            Filter = filter; Token = cancellationToken;
            return Task.FromResult(Result);
        }
    }
}
