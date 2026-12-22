using System.Data;
using System.Globalization;
using ICare.Application.AuthorizationLogs;
using Oracle.ManagedDataAccess.Client;
using Oracle.ManagedDataAccess.Types;

namespace ICare.Infrastructure.AuthorizationLogs;

public static class AuthorizationDecisionProcedure
{
    // ERR.raise_error removes the original ORA number. Only return fixed, safe descriptions.
    public static string DescribeRejection(string message)
    {
        bool Has(string fragment) => message.Contains(fragment, StringComparison.OrdinalIgnoreCase);
        if (Has("Maker and checker can not be the same person"))
            return "The maker cannot authorize this queue. A different authorized checker is required.";
        if (Has("unique constraint")) return "A duplicate record blocked authorization.";
        if (Has("value too large") || Has("buffer too small") || Has("numeric or value error"))
            return "A database value exceeded its allowed size or format during authorization.";
        if (Has("invalid rowid"))
            return "The queue contains an invalid database row reference (ROWID). Contact database support with the queue ID before retrying.";
        if (Has("no data found"))
            return "The database could not locate a required record. Refresh the queue before proceeding.";
        if (Has("insufficient privileges")) return "The database account lacks a required permission.";
        if (Has("resource busy") || Has("deadlock detected")) return "A database lock blocked authorization.";
        if (Has("invalid identifier") || Has("table or view does not exist"))
            return "The authorization procedure could not resolve a database table or column.";
        if (Has("integrity constraint")) return "A database integrity constraint blocked authorization.";
        return "The database rejected the authorization decision (ORA-20000). Role grant skipped. Contact support with the queue ID.";
    }

    public const string Name = "is_admin.authorize_is_sms_nft_auth_dec";

    public static void Bind(OracleParameterCollection parameters, AuthorizationLogAuthorizationCommand command)
    {
        // The decision procedure records puser_id as AUTH_1ST_BY and checks it against the maker.
        parameters.Add("puser_id", OracleDbType.Varchar2, 128).Value = command.AuthorizerId;
        parameters.Add("pbranch_id", OracleDbType.Varchar2, 128).Value = command.BranchId;
        parameters.Add("pqueue_id", OracleDbType.Varchar2, 128).Value = command.QueueId;
        parameters.Add("pauthdecln", OracleDbType.Char, 1).Value = "A";
        parameters.Add("puserid2", OracleDbType.Varchar2, 128).Value = command.AuthorizerId;
        parameters.Add("perrorcode", OracleDbType.Decimal).Direction = ParameterDirection.Output;
        parameters.Add("perrormsg", OracleDbType.NVarchar2, 2000).Direction = ParameterDirection.Output;
    }

    public static AuthorizationLogAuthorizationOutcome Map(
        OracleParameterCollection parameters, AuthorizationLogAuthorizationCommand command)
    {
        var errorCode = OutputInt(parameters["perrorcode"].Value);
        var message = OutputText(parameters["perrormsg"].Value);
        if (errorCode is null) return new(command.QueueId, false, "Authorization requires log verification.");
        var success = errorCode == 0;
        return new(command.QueueId, success,
            string.IsNullOrWhiteSpace(message) ? success ? "Authorized successfully." : "Authorization failed." : message,
            errorCode);
    }

    private static int? OutputInt(object? value) => value switch
    {
        null or DBNull => null,
        OracleDecimal number when number.IsNull => null,
        OracleDecimal number => number.ToInt32(),
        _ => Convert.ToInt32(value, CultureInfo.InvariantCulture)
    };

    internal static string? OutputText(object? value) => value switch
    {
        null or DBNull => null,
        OracleString text => text.IsNull ? null : text.Value,
        _ => Convert.ToString(value, CultureInfo.InvariantCulture)?.Trim()
    };
}

public static class AuthorizationLogVerificationProcedure
{
    public const string Name = "IS_ADMIN.fsp_check_sms_log_authorized";

    public static void Bind(OracleParameterCollection parameters, AuthorizationLogAuthorizationCommand command)
    {
        parameters.Add("pbranch_id", OracleDbType.NVarchar2, 128).Value = command.BranchId;
        parameters.Add("pqueue_id", OracleDbType.NVarchar2, 128).Value = command.QueueId;
        parameters.Add("pfunction_id", OracleDbType.NVarchar2, 128).Value = command.FunctionId;
        parameters.Add("pprimary_table_flag", OracleDbType.Decimal).Value = 1;
        parameters.Add("pstatus", OracleDbType.Decimal).Direction = ParameterDirection.Output;
    }

    public static bool IsAuthorized(OracleParameterCollection parameters) =>
        parameters["pstatus"].Value switch
        {
            OracleDecimal value => !value.IsNull && value.Equals(new OracleDecimal(1)),
            int value => value == 1,
            decimal value => value == 1m,
            _ => false
        };
}

public static class GrantRolesAuthorizationProcedure
{
    public const string Name = "IS_SECURITY.fsp_sms_grant_roles_auto_auth_i";
    public const string RoleName = "ALL_TRX";
    public const string VerificationFlag = "1";

    public static void Bind(OracleParameterCollection parameters, AuthorizationLogAuthorizationCommand command)
    {
        parameters.Add("psecu_admin_id1", OracleDbType.NVarchar2, 128).Value = command.AuthorizerId;
        parameters.Add("psecu_admin_id2", OracleDbType.NVarchar2, 128).Value = command.AuthorizerId;
        parameters.Add("puser_id", OracleDbType.NVarchar2, 128).Value = command.UserId;
        parameters.Add("prole_name", OracleDbType.NVarchar2, 128).Value = RoleName;
        parameters.Add("pverification_flag", OracleDbType.NVarchar2, 128).Value = VerificationFlag;
        parameters.Add("pqueue_id", OracleDbType.Varchar2, 128).Value = command.QueueId;
        parameters.Add("pstatus", OracleDbType.Decimal).Direction = ParameterDirection.Output;
    }

    public static AuthorizationLogAuthorizationOutcome Map(
        OracleParameterCollection parameters, AuthorizationLogAuthorizationCommand command)
    {
        var value = parameters["pstatus"].Value;
        var granted = AuthorizationLogVerificationProcedure.IsAuthorized(parameters);
        var status = value is OracleDecimal { IsNull: true } ? null : AuthorizationDecisionProcedure.OutputText(value);
        return new(command.QueueId, granted, granted ? "Authorized and granted ALL_TRX."
            : "Role procedure did not confirm the grant or return an error code.",
            Status: status, GrantQueueId: command.QueueId);
    }
}
