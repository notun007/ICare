using System.Data;
using System.Data.Common;
using ICare.Application.Authentication;
using ICare.Application.Exceptions;
using Oracle.ManagedDataAccess.Client;
using Oracle.ManagedDataAccess.Types;

namespace ICare.Infrastructure.Authentication;

public static class UserLoginProcedure
{
    public const string Name = "is_security.fsp_sms_user_profile_gk";

    public static void Bind(OracleParameterCollection parameters, string userId)
    {
        parameters.Add("puser_id", OracleDbType.NVarchar2, 200).Value = userId;
        parameters.Add("presult_set_cur", OracleDbType.RefCursor).Direction = ParameterDirection.Output;
    }

    public static UserLoginProfile Map(DbDataReader row)
    {
        try
        {
            return new UserLoginProfile
            {
                UserId = Text(row, "USER_ID") ?? throw new FormatException(),
                UserName = Text(row, "USER_NM") ?? throw new FormatException(),
                HomeBranchId = Text(row, "HOME_BRANCH_ID"),
                CustomerId = Text(row, "CUSTOMER_ID"),
                UserAddress = Text(row, "USER_ADDRESS"),
                AccountNumber = Text(row, "ACC_NO"),
                BankStaffFlag = Flag(row, "BANK_STAFF_FLAG"),
                AuthenticationTypeId = Text(row, "AUTHENTICATION_TYPE_ID"),
                StoredPassword = Text(row, "PASSWORD_STRING"),
                IsActive = Flag(row, "USER_STATUS_ACTIVE_FLAG") == 1,
                IsClosed = Flag(row, "USER_PROFILE_CLOSED_FLAG") != 0,
                RequiresPasswordChange = Flag(row, "FORCE_PASSWORD_CHANGED_FLAG") != 0,
            };
        }
        catch (Exception exception) when (exception is IndexOutOfRangeException or ArgumentException or InvalidCastException or FormatException or OverflowException)
        {
            throw new DataAccessException("The login profile result does not match the expected cursor contract.");
        }
    }

    private static object? Value(DbDataReader row, string column)
    {
        var index = row.GetOrdinal(column);
        if (row.IsDBNull(index)) return null;
        return row is OracleDataReader oracle ? oracle.GetOracleValue(index) : row.GetValue(index);
    }

    private static string? Text(DbDataReader row, string column) => Value(row, column) switch
    {
        null => null,
        OracleString value => value.IsNull ? null : value.Value,
        string value => value,
        _ => throw new FormatException(),
    };

    private static int? Flag(DbDataReader row, string column) => Value(row, column) switch
    {
        null => null,
        OracleDecimal value => value.IsNull ? null : value.ToInt32(),
        decimal value when decimal.Truncate(value) == value => decimal.ToInt32(value),
        int value => value,
        short value => value,
        long value => checked((int)value),
        byte value => value,
        _ => throw new FormatException(),
    };
}
