using System.Data;
using System.Security.Claims;
using ICare.Api.Controllers;
using ICare.Application.AuthorizationLogs;
using ICare.Application.Exceptions;
using ICare.Infrastructure.AuthorizationLogs;
using ICare.Infrastructure.Persistence.Oracle;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Oracle.ManagedDataAccess.Client;

namespace ICare.Tests;

public sealed class AuthorizationLogAuthorizationTests
{
    [Fact]
    public void Function_0633011_binds_the_exact_authorization_decision_contract()
    {
        var command = Command("0633011");
        using var connection = new OracleConnection();
        using var oracle = new OracleProcedureCommandFactory(Options.Create(new OracleProcedureOptions()))
            .Create(connection, AuthorizationDecisionProcedure.Name,
                parameters => AuthorizationDecisionProcedure.Bind(parameters, command));

        Assert.Equal("is_admin.authorize_is_sms_nft_auth_dec", oracle.CommandText);
        Assert.Equal(7, oracle.Parameters.Count);
        AssertParameter(oracle, "puser_id", OracleDbType.Varchar2, "signed-in.authorizer");
        AssertParameter(oracle, "pbranch_id", OracleDbType.Varchar2, "0001");
        AssertParameter(oracle, "pqueue_id", OracleDbType.Varchar2, "QUEUE-1");
        AssertParameter(oracle, "pauthdecln", OracleDbType.Char, "A");
        AssertParameter(oracle, "puserid2", OracleDbType.Varchar2, "signed-in.authorizer");
        Assert.Equal(ParameterDirection.Output, oracle.Parameters["perrorcode"].Direction);
        Assert.Equal(OracleDbType.Decimal, oracle.Parameters["perrorcode"].OracleDbType);
        Assert.Equal(ParameterDirection.Output, oracle.Parameters["perrormsg"].Direction);
        oracle.Parameters["perrorcode"].Value = 0;
        oracle.Parameters["perrormsg"].Value = "Authorized";
        Assert.True(AuthorizationDecisionProcedure.Map(oracle.Parameters, command).Success);
    }

    [Fact]
    public void Function_0633010_binds_both_admins_to_the_authorizer_and_uses_all_trx()
    {
        var command = Command("0633010");
        using var connection = new OracleConnection();
        using var oracle = new OracleProcedureCommandFactory(Options.Create(new OracleProcedureOptions()))
            .Create(connection, GrantRolesAuthorizationProcedure.Name,
                parameters => GrantRolesAuthorizationProcedure.Bind(parameters, command));

        Assert.Equal("IS_SECURITY.fsp_sms_grant_roles_auto_auth_i", oracle.CommandText);
        Assert.Equal(7, oracle.Parameters.Count);
        AssertParameter(oracle, "psecu_admin_id1", OracleDbType.NVarchar2, "signed-in.authorizer");
        AssertParameter(oracle, "psecu_admin_id2", OracleDbType.NVarchar2, "signed-in.authorizer");
        AssertParameter(oracle, "puser_id", OracleDbType.NVarchar2, "target.user");
        AssertParameter(oracle, "prole_name", OracleDbType.NVarchar2, "ALL_TRX");
        AssertParameter(oracle, "pverification_flag", OracleDbType.NVarchar2, "1");
        AssertParameter(oracle, "pqueue_id", OracleDbType.Varchar2, "QUEUE-1");
        Assert.Equal(ParameterDirection.Output, oracle.Parameters["pstatus"].Direction);
        oracle.Parameters["pstatus"].Value = 1;
        Assert.True(GrantRolesAuthorizationProcedure.Map(oracle.Parameters, command).Success);
    }

    [Fact]
    public async Task Batch_validates_first_then_processes_every_record_in_order()
    {
        var repository = new RecordingAuthorizationRepository();
        var useCase = UseCase(repository, Command("0633011") with { UserId = "target.one" },
            Command("0633011") with { BranchId = "0002", QueueId = "QUEUE-2", UserId = "target.two" });
        var request = new AuthorizationLogAuthorizationRequest(" 0633011 ",
        [
            new(" 0001 ", " QUEUE-1 ", " target.one "),
            new("0002", "QUEUE-2", "target.two")
        ]);

        var result = await useCase.ExecuteAsync(request, " signed-in.authorizer ", " 0001 ");

        Assert.Equal(2, result.Total);
        Assert.Equal(1, result.Succeeded);
        Assert.Equal(1, result.Failed);
        Assert.Collection(repository.Commands,
            first => Assert.Equal(Command("0633011") with { UserId = "target.one" }, first),
            second => Assert.Equal(Command("0633011") with
                { BranchId = "0002", QueueId = "QUEUE-2", UserId = "target.two" }, second));
    }

    [Fact]
    public async Task Invalid_or_unsupported_batches_never_reach_the_repository()
    {
        var repository = new RecordingAuthorizationRepository();
        var useCase = UseCase(repository);
        await Assert.ThrowsAsync<RequestValidationException>(() => useCase.ExecuteAsync(
            new("0633012", [new("0001", "QUEUE-1", "target.user")]), "authorizer", "0001"));
        await Assert.ThrowsAsync<RequestValidationException>(() => useCase.ExecuteAsync(
            new("0633011", [new(null, "QUEUE-1", null)]), "authorizer", "0001"));
        Assert.Empty(repository.Commands);
    }

    [Fact]
    public async Task Controller_uses_the_authenticated_user_as_authorizer()
    {
        var repository = new RecordingAuthorizationRepository();
        var controller = new AuthorizationLogAuthorizationsController(UseCase(repository, Command("0633010") with
            { AuthorizerId = "session.authorizer" }))
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                        [new Claim("user_id", "session.authorizer"), new Claim("home_branch_id", "0001")], "Bearer"))
                }
            }
        };
        var response = Assert.IsType<OkObjectResult>((await controller.Post(
            new("0633010", [new("0001", "QUEUE-1", "target.user")]), default)).Result);
        Assert.IsType<AuthorizationLogAuthorizationResult>(response.Value);
        Assert.Equal("session.authorizer", Assert.Single(repository.Commands).AuthorizerId);
    }

    [Fact]
    public async Task Function_0633011_grants_only_after_verification_and_continues_after_failures()
    {
        var executor = new DecisionExecutor();
        var pending = Enumerable.Range(1, 11).Select(i => Command("0633011") with { QueueId = $"QUEUE-{i}" }).ToArray();
        var service = UseCase(new OracleAuthorizationLogAuthorizationRepository(executor), pending);
        var result = await service.ExecuteAsync(new("0633011", pending.Select(row =>
            new AuthorizationLogAuthorizationRecord(row.BranchId, row.QueueId, row.UserId)).ToArray()),
            "signed-in.authorizer", "0001");

        Assert.Equal(pending.Select(row => row.QueueId), result.Results.Select(row => row.QueueId));
        Assert.Equal(new[] { false, false, false, false, false, false, true, false, false, false, true }, result.Results.Select(row => row.Success));
        Assert.Equal(5, executor.GrantIds.Count);
        var duplicate = result.Results[5];
        Assert.Equal("ORA-00001", duplicate.GrantCode);
        Assert.Equal("Insert role", duplicate.GrantStage);
        Assert.Contains(Guid.Parse(duplicate.GrantQueueId!), executor.GrantIds);
        Assert.DoesNotContain("PRIVATE", duplicate.Message);
        Assert.True(result.Results[6].Success);
        Assert.Equal(new[] { 2, 4, 5, 6, 7, 8, 9, 10, 11 }, executor.Checks);
        Assert.Null(result.Results[^1].ErrorCode);
        Assert.Contains("Unable to verify", result.Results[9].Message);
        Assert.Equal(5, result.Results[0].ErrorCode);
        Assert.Equal(0, result.Results[3].ErrorCode);
        Assert.Equal("1", result.Results[^1].Status);
    }

    private sealed class DecisionExecutor : IOracleProcedureExecutor
    {
        public HashSet<Guid> GrantIds { get; } = [];
        public List<int> Checks { get; } = [];
        private int row;

        public Task<T> ExecuteAsync<T>(string procedureName, Action<OracleParameterCollection>? bindParameters,
            Func<OracleParameterCollection, T> mapOutput, CancellationToken cancellationToken = default)
        {
            using var oracle = new OracleCommand();
            var parameters = oracle.Parameters;
            bindParameters!(parameters);
            if (procedureName == AuthorizationDecisionProcedure.Name)
            {
                row++;
                Assert.Equal($"QUEUE-{row}", parameters["pqueue_id"].Value);
                parameters["perrorcode"].Value = row switch
                {
                    1 => 5, 2 or 11 => DBNull.Value, 3 => throw new DataAccessException(), _ => 0
                };
            }
            else if (procedureName == "IS_ADMIN.fsp_check_sms_log_authorized")
            {
                Checks.Add(row);
                Assert.Equal(5, parameters.Count);
                AssertParameter(oracle, "pbranch_id", OracleDbType.NVarchar2, "0001");
                AssertParameter(oracle, "pqueue_id", OracleDbType.NVarchar2, $"QUEUE-{row}");
                AssertParameter(oracle, "pfunction_id", OracleDbType.NVarchar2, "0633011");
                Assert.Equal(1, parameters["pprimary_table_flag"].Value);
                Assert.Equal(OracleDbType.Decimal, parameters["pprimary_table_flag"].OracleDbType);
                Assert.Equal(OracleDbType.Decimal, parameters["pstatus"].OracleDbType);
                Assert.Equal(ParameterDirection.Output, parameters["pstatus"].Direction);
                parameters["pstatus"].Value = row switch
                {
                    2 => 0, 8 => DBNull.Value, 9 => 2, 10 => throw new DataAccessException(),
                    _ => new Oracle.ManagedDataAccess.Types.OracleDecimal(1)
                };
            }
            else
            {
                Assert.Equal(row, Checks.Last());
                Assert.True(row is 4 or 5 or 6 or 7 or 11);
                Assert.Equal("IS_SECURITY.fsp_sms_grant_roles_auto_auth_i", procedureName);
                AssertParameter(oracle, "psecu_admin_id1", OracleDbType.NVarchar2, "signed-in.authorizer");
                AssertParameter(oracle, "psecu_admin_id2", OracleDbType.NVarchar2, "signed-in.authorizer");
                AssertParameter(oracle, "puser_id", OracleDbType.NVarchar2, "target.user");
                AssertParameter(oracle, "prole_name", OracleDbType.NVarchar2, "ALL_TRX");
                AssertParameter(oracle, "pverification_flag", OracleDbType.NVarchar2, "1");
                Assert.Equal(OracleDbType.Varchar2, parameters["pqueue_id"].OracleDbType);
                Assert.True(GrantIds.Add(Guid.Parse((string)parameters["pqueue_id"].Value)));
                Assert.Equal(OracleDbType.Decimal, parameters["pstatus"].OracleDbType);
                Assert.Equal(ParameterDirection.Output, parameters["pstatus"].Direction);
                parameters["pstatus"].Value = row switch
                {
                    4 => 0, 5 => DBNull.Value, 6 => throw RoleGrantException.FromOracle(20871, "ORA-20871: ICARE_GRANT|INSERT_ROLE|-1|NULL| PRIVATE"),
                    _ => new Oracle.ManagedDataAccess.Types.OracleDecimal(1)
                };
            }
            return Task.FromResult(mapOutput(parameters));
        }
    }

    [Theory]
    [InlineData("Maker and checker can not be the same person.", "different authorized checker")]
    [InlineData("unique constraint (PRIVATE)", "duplicate record")]
    [InlineData("invalid ROWID", "invalid database row reference")]
    [InlineData("no data found", "could not locate")]
    [InlineData("unexpected PRIVATE", "Role grant skipped")]
    public void Decision_rejections_only_expose_known_descriptions(string raw, string expected)
    {
        var result = AuthorizationDecisionProcedure.DescribeRejection("ORA-20000: " + raw + " PRIVATE");
        Assert.Contains(expected, result);
        Assert.DoesNotContain("PRIVATE", result);
    }

    private static AuthorizationLogAuthorizationCommand Command(string functionId) =>
        new(functionId, "0001", "QUEUE-1", "target.user", "signed-in.authorizer");

    private static AuthorizeAuthorizationLogs UseCase(IAuthorizationLogAuthorizationRepository repository,
        params AuthorizationLogAuthorizationCommand[] pending) => new(repository,
            new GetAuthorizationLogs(new PendingLogRepository(pending)));

    private static void AssertParameter(OracleCommand command, string name, OracleDbType type, string value)
    {
        var parameter = command.Parameters[name];
        Assert.Equal(type, parameter.OracleDbType);
        Assert.Equal(ParameterDirection.Input, parameter.Direction);
        Assert.Equal(value, parameter.Value);
    }

    private sealed class RecordingAuthorizationRepository : IAuthorizationLogAuthorizationRepository
    {
        public List<AuthorizationLogAuthorizationCommand> Commands { get; } = [];

        public Task<AuthorizationLogAuthorizationOutcome> AuthorizeAsync(
            AuthorizationLogAuthorizationCommand command, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Commands.Add(command);
            var success = Commands.Count % 2 == 1;
            return Task.FromResult(new AuthorizationLogAuthorizationOutcome(
                command.QueueId, success, success ? "Authorized" : "Rejected"));
        }
    }

    private sealed class PendingLogRepository(IReadOnlyList<AuthorizationLogAuthorizationCommand> commands)
        : IAuthorizationLogRepository
    {
        public Task<AuthorizationLogResult> GetAsync(AuthorizationLogFilter filter, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            IReadOnlyList<AuthorizationLogRow> rows = commands.Select(command => new AuthorizationLogRow
            {
                BranchId = command.BranchId,
                QueueId = command.QueueId,
                FunctionId = command.FunctionId,
                Remarks = $"User Id: {command.UserId}"
            }).ToArray();
            return Task.FromResult(new AuthorizationLogResult(rows));
        }
    }
}
