using System.Data;
using System.Data.Common;
using System.Globalization;
using ICare.Application.AuthorizationLogs;
using ICare.Application.Exceptions;
using Oracle.ManagedDataAccess.Client;
using Oracle.ManagedDataAccess.Types;

namespace ICare.Infrastructure.AuthorizationLogs;

public static class AuthorizationLogProcedure
{
    public const string Name = "is_admin.get_is_sms_nft_authorz_log_ibu";

    public static void Bind(OracleParameterCollection parameters, AuthorizationLogFilter filter)
    {
        parameters.Add("pbranch_id", OracleDbType.NVarchar2, 128).Value = (object?)filter.BranchId ?? DBNull.Value;
        parameters.Add("puser_id", OracleDbType.NVarchar2, 128).Value = filter.UserId;
        parameters.Add("pfunction", OracleDbType.NVarchar2, 128).Value = filter.FunctionId;
        parameters.Add("plog_status", OracleDbType.NVarchar2, 128).Value = filter.LogStatus;
        parameters.Add("pVERIFICATION_FLAG", OracleDbType.NVarchar2, 128).Value = filter.VerificationFlag;
        parameters.Add("psms_nft_authorz_log_cursor", OracleDbType.RefCursor).Direction = ParameterDirection.Output;
    }

    public static AuthorizationLogRow Map(DbDataReader row)
    {
        try
        {
            return new AuthorizationLogRow
            {
                BranchId = Text(row, "BRANCH_ID"), QueueId = Text(row, "QUEUE_ID"),
                FunctionId = Text(row, "FUNCTION_ID"), TableName = Text(row, "TABLE_NAME"),
                TableRowid = Text(row, "TABLE_ROWID"), ColumnName = Text(row, "COLUMN_NAME"),
                DataType = Text(row, "DATA_TYPE"), OldValue = Text(row, "OLD_VALUE"),
                NewValue = Text(row, "NEW_VALUE"), ActionStatus = Text(row, "ACTION_STATUS"),
                Remarks = Text(row, "REMARKS"), MakeBy = Text(row, "MAKE_BY"), MakeDt = Date(row, "MAKE_DT"),
                Auth1stBy = Text(row, "AUTH_1ST_BY"), Auth2ndBy = Text(row, "AUTH_2ND_BY"),
                Auth1stDt = Date(row, "AUTH_1ST_DT"), Auth2ndDt = Date(row, "AUTH_2ND_DT"),
                PrimaryTableFlag = Text(row, "PRIMARY_TABLE_FLAG"), LogStatus = Text(row, "LOG_STATUS"),
                TargetPath = Text(row, "TARGET_PATH"), FunctionNm = Text(row, "FUNCTION_NM"),
                MenuId = Text(row, "MENU_ID"), AppMethodId = Text(row, "APP_METHOD_ID")
            };
        }
        catch (Exception exception) when (exception is IndexOutOfRangeException or ArgumentException or InvalidCastException or FormatException or OverflowException)
        {
            throw new DataAccessException("The authorization log result does not match the expected cursor contract.");
        }
    }

    private static string? Text(DbDataReader row, string name)
    {
        var index = row.GetOrdinal(name);
        if (row.IsDBNull(index)) return null;
        // OracleDecimal preserves NUMBER values beyond decimal/JavaScript integer precision.
        var value = row is OracleDataReader oracle ? oracle.GetOracleValue(index) : row.GetValue(index);
        return value switch
        {
            OracleString text => text.IsNull ? null : text.Value,
            OracleDecimal number => number.IsNull ? null : number.ToString(),
            OracleClob clob => ReadClob(clob),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture)
        };
    }

    private static string? ReadClob(OracleClob clob)
    {
        using (clob) return clob.IsNull ? null : clob.Value;
    }

    private static DateTime? Date(DbDataReader row, string name)
    {
        var index = row.GetOrdinal(name);
        return row.IsDBNull(index) ? null : DateTime.SpecifyKind(row.GetDateTime(index), DateTimeKind.Unspecified);
    }
}


