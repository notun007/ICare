using System.Data;
using System.Net.Mail;
using ICare.Application.AuthorizationLogs;
using ICare.Infrastructure.Authentication;
using ICare.Infrastructure.Persistence.Oracle;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Oracle.ManagedDataAccess.Client;
using Oracle.ManagedDataAccess.Types;

namespace ICare.Infrastructure.AuthorizationLogs;

public sealed class OracleTokenRegistration(IOracleConnectionFactory profiles, IConfiguration configuration,
    LegacyPasswordVerifier decryptor, ILogger<OracleTokenRegistration> logger) : ITokenRegistration
{
    public async Task<string> RegisterAsync(AuthorizationLogAuthorizationCommand command, AuthorizationLogRow row,
        CancellationToken cancellationToken)
    {
        var stage = "profile lookup";
        try
        {
            if (!configuration.GetValue<bool>("TokenRegistration:Enabled")) return "Disabled";
            var target = configuration.GetConnectionString("TokenOracle");
            if (string.IsNullOrWhiteSpace(target)) return "Not configured";
            if (command.FunctionId != "0633011" || row.UserId?.Trim() != command.UserId ||
                string.IsNullOrWhiteSpace(row.AccountNumber)) return "Profile mismatch";

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            var token = timeout.Token;
            string? customer, group, encryptedMobile, encryptedEmail;
            await using (var source = profiles.CreateConnection())
            {
                using var query = source.CreateCommand();
                query.BindByName = true;
                query.CommandTimeout = 10;
                query.CommandText = """
                    SELECT p.customer_id, p.group_id, p.mob_number, p.email_address
                      FROM sms_user_profile p
                      JOIN is_sms_nft_authorz_log l ON ROWIDTOCHAR(l.table_rowid) = ROWIDTOCHAR(p.ROWID)
                     WHERE p.user_id = :usr AND p.auth_status_id = 'A'
                       AND REPLACE(p.acc_no, '-', '') = :account
                       AND l.queue_id = :queue AND l.branch_id = :branch AND l.auth_1st_by = :checker
                       AND l.function_id = '0633011' AND l.table_name = 'SMS_USER_PROFILE'
                       AND l.primary_table_flag = 1 AND l.action_status = 'ADD' AND l.log_status = 'A'
                    """;
                query.Parameters.Add("usr", OracleDbType.NVarchar2).Value = command.UserId;
                query.Parameters.Add("account", OracleDbType.NVarchar2).Value = row.AccountNumber.Replace("-", "");
                query.Parameters.Add("queue", OracleDbType.NVarchar2).Value = command.QueueId;
                query.Parameters.Add("branch", OracleDbType.NVarchar2).Value = command.BranchId;
                query.Parameters.Add("checker", OracleDbType.Varchar2).Value = command.AuthorizerId;
                await source.OpenAsync(token);
                using var reader = await query.ExecuteReaderAsync(token);
                if (!await reader.ReadAsync(token)) return "Profile mismatch";
                string? Field(int index) => reader.IsDBNull(index) ? null : reader.GetString(index).Trim();
                (customer, group, encryptedMobile, encryptedEmail) = (Field(0), Field(1), Field(2), Field(3));
                if (await reader.ReadAsync(token)) return "Ambiguous profile";
            }

            stage = "contact verification";
            if (string.IsNullOrWhiteSpace(encryptedMobile) || string.IsNullOrWhiteSpace(encryptedEmail))
                return "Missing contact details";
            var mobile = (await decryptor.DecryptValueAsync(encryptedMobile, token))?.Trim();
            var email = (await decryptor.DecryptValueAsync(encryptedEmail, token))?.Trim();
            if (string.IsNullOrEmpty(mobile) || !mobile.All(char.IsAsciiDigit) ||
                !MailAddress.TryCreate(email, out var address) || address.Address != email)
                return "Invalid contact details";

            stage = "token connection";
            await using var connection = new OracleConnection(target);
            using var procedure = connection.CreateCommand();
            procedure.CommandType = CommandType.StoredProcedure;
            procedure.CommandText = "TOKEN_ADMIN.reg_user";
            procedure.BindByName = true;
            procedure.CommandTimeout = 10;
            Bind(procedure.Parameters, command.UserId, customer, group, mobile, email);
            await connection.OpenAsync(token);
            stage = "registration";
            await procedure.ExecuteNonQueryAsync(token);
            return IsRegistered(procedure.Parameters["out_result"].Value) ? "Registered" : "Registration failed";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception error)
        {
            logger.LogWarning("Token {Stage} failed for queue {QueueId} ({Type})", stage, command.QueueId, error.GetType().Name);
            return stage == "registration" ? "Registration unconfirmed" : "Failed during " + stage;
        }
    }

    public static bool IsRegistered(object? value) =>
        value is OracleDecimal { IsNull: false } number ? number.Value == 1 : value is 1 or 1m;

    public static void Bind(OracleParameterCollection parameters, string user, string? customer, string? group,
        string mobile, string email)
    {
        void Add(string name, int size, string? value)
        {
            if (value?.Length > size) throw new ArgumentException("Token field exceeds column size.", name);
            parameters.Add(name, OracleDbType.NVarchar2, size).Value = (object?)value ?? DBNull.Value;
        }
        Add("puser_id", 100, user);
        Add("pcust_id", 10, customer);
        Add("pgroup_id", 6, group);
        Add("pcell_no", 30, mobile);
        Add("pemail_id", 50, email);
        parameters.Add("preg_dt", OracleDbType.Date).Value = DateTime.Now;
        Add("psec_cell_no", 20, null);
        parameters.Add("out_result", OracleDbType.Decimal).Direction = ParameterDirection.Output;
    }
}
