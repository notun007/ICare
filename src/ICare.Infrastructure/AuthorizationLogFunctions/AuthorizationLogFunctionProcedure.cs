using System.Data;
using System.Data.Common;
using System.Globalization;
using ICare.Application.AuthorizationLogFunctions;
using ICare.Application.Exceptions;
using Oracle.ManagedDataAccess.Client;
using Oracle.ManagedDataAccess.Types;

namespace ICare.Infrastructure.AuthorizationLogFunctions;

public static class AuthorizationLogFunctionProcedure
{
    public const string Name = "is_admin.get_is_nft_auth_log_func_ibu";

    public static void Bind(OracleParameterCollection parameters)
    {
        // Temporary fixed values requested for the function-list procedure.
        parameters.Add("PBRANCH_ID", OracleDbType.NVarchar2, 128).Value = "0001";
        parameters.Add("PUSER_ID", OracleDbType.NVarchar2, 128).Value = "nazifa.islam";
        parameters.Add("PVERIFICATION_FLAG", OracleDbType.NVarchar2, 128).Value = "1";
        parameters.Add("PAUTHORZ_LOG_FUNC_CURSOR", OracleDbType.RefCursor).Direction = ParameterDirection.Output;
    }

    public static AuthorizationLogFunction Map(DbDataReader row)
    {
        try
        {
            return new AuthorizationLogFunction(Text(row, "FUNCTION_ID"), Text(row, "FUNCTION_NM"));
        }
        catch (Exception exception) when (exception is IndexOutOfRangeException or ArgumentException or InvalidCastException or FormatException)
        {
            throw new DataAccessException("The authorization-log function result does not match the expected cursor contract.");
        }
    }

    private static string Text(DbDataReader row, string name)
    {
        var index = row.GetOrdinal(name);
        if (row.IsDBNull(index)) return string.Empty;
        var value = row is OracleDataReader oracle ? oracle.GetOracleValue(index) : row.GetValue(index);
        return value switch
        {
            OracleString text => text.IsNull ? string.Empty : text.Value,
            OracleDecimal number => number.IsNull ? string.Empty : number.ToString(),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty
        };
    }
}
