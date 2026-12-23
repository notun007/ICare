using System.Data;
using System.Data.Common;
using ICare.Application.AuthorizationLogs;
using ICare.Infrastructure.Persistence.Oracle;
using Microsoft.Extensions.Options;
using Oracle.ManagedDataAccess.Client;

namespace ICare.Infrastructure.WelcomeMail;

public interface IActivationRecipientReader
{
    Task<ActivationRecipient?> PendingAsync(string userId, string tableRowId, CancellationToken token);
    Task<ActivationRecipient?> FindAsync(AuthorizationLogAuthorizationCommand command, CancellationToken token);
}

public static class ActivationProfileProcedure
{
    public const string Name = "IS_SECURITY.fsp_sms_user_profile_gk";

    public static void Bind(OracleParameterCollection parameters, string userId)
    {
        parameters.Add("puser_id", OracleDbType.NVarchar2, 128).Value = userId;
        parameters.Add("presult_set_cur", OracleDbType.RefCursor).Direction = ParameterDirection.Output;
    }

    public static ActivationRecipient? Map(DbDataReader row, string expectedUserId, bool alreadySent, string? pendingRowId = null, string? homeBranchId = null)
    {
        string? Read(string name)
        {
            var ordinal = row.GetOrdinal(name);
            return row.IsDBNull(ordinal) ? null : row.GetString(ordinal).Trim();
        }

        if (Read("USER_ID") != expectedUserId) return null;
        var status = Read("AUTH_STATUS_ID");
        if (status != "A" && !(pendingRowId is not null && status == "U")) return null;
        if (pendingRowId is not null && row["ROW_ID"].ToString()?.Trim() != pendingRowId) return null;
        var account = Read("ACC_NO");
        var email = Read("EMAIL_ADDRESS");
        if (string.IsNullOrEmpty(account) || string.IsNullOrEmpty(email)) return null;
        return new(expectedUserId, account, email, alreadySent) { HomeBranchId = homeBranchId };
    }
}

public sealed class OracleActivationRecipientReader(IOracleConnectionFactory connections,
    IOptions<OracleProcedureOptions> options, OracleStoredProcedureExecutor procedures) : IActivationRecipientReader
{
    public async Task<ActivationRecipient?> PendingAsync(string userId, string tableRowId, CancellationToken token)
    {
        var profiles = await procedures.QueryAsync(ActivationProfileProcedure.Name,
            parameters => ActivationProfileProcedure.Bind(parameters, userId),
            row => ActivationProfileProcedure.Map(row, userId, false, tableRowId), token);
        return profiles.Count == 1 ? profiles[0] : null;
    }

    public async Task<ActivationRecipient?> FindAsync(AuthorizationLogAuthorizationCommand command, CancellationToken token)
    {
        if (command.FunctionId != "0633011") return null;
        var sent = await ReadDeliveryStateAsync(command, token);
        if (sent is null) return null;

        var profiles = await procedures.QueryAsync(ActivationProfileProcedure.Name,
            parameters => ActivationProfileProcedure.Bind(parameters, command.UserId),
            row => ActivationProfileProcedure.Map(row, command.UserId, sent.Value.Sent, homeBranchId: sent.Value.Branch), token);
        return profiles.Count == 1 ? profiles[0] : null;
    }

    // The profile cursor omits the sent flag and does not identify the authorized queue.
    private async Task<(bool Sent, string? Branch)?> ReadDeliveryStateAsync(AuthorizationLogAuthorizationCommand command, CancellationToken token)
    {
        await using var connection = connections.CreateConnection();
        await using var query = connection.CreateCommand();
        query.BindByName = true;
        query.CommandTimeout = options.Value.CommandTimeoutSeconds;
        query.CommandText = """
            SELECT NVL(p.is_user_creation_email_sent, 0), p.home_branch_id
              FROM sms_user_profile p
              JOIN is_sms_nft_authorz_log l ON ROWIDTOCHAR(l.table_rowid) = ROWIDTOCHAR(p.ROWID)
             WHERE p.user_id = :user_id AND p.auth_status_id = 'A'
               AND l.queue_id = :queue_id AND l.branch_id = :branch_id
               AND l.auth_1st_by = :authorizer AND l.function_id = '0633011'
               AND l.table_name = 'SMS_USER_PROFILE' AND l.primary_table_flag = 1
               AND l.action_status = 'ADD' AND l.log_status = 'A'
            """;
        query.Parameters.Add("user_id", OracleDbType.NVarchar2, 128).Value = command.UserId;
        query.Parameters.Add("queue_id", OracleDbType.NVarchar2, 128).Value = command.QueueId;
        query.Parameters.Add("branch_id", OracleDbType.NVarchar2, 128).Value = command.BranchId;
        query.Parameters.Add("authorizer", OracleDbType.Varchar2, 128).Value = command.AuthorizerId;
        await connection.OpenAsync(token);
        await using var reader = await query.ExecuteReaderAsync(token);
        if (!await reader.ReadAsync(token)) return null;
        var sent = reader.GetDecimal(0) != 0;
        var branch = reader.IsDBNull(1) ? null : reader.GetString(1).Trim();
        return await reader.ReadAsync(token) ? null : (sent, branch);
    }
}
