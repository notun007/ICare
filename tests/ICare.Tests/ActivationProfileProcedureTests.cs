using System.Data;
using ICare.Infrastructure.WelcomeMail;
using Oracle.ManagedDataAccess.Client;

namespace ICare.Tests;

public sealed class ActivationProfileProcedureTests
{
    [Fact]
    public void Binds_selected_user_and_output_cursor()
    {
        using var cmd = new OracleCommand();
        ActivationProfileProcedure.Bind(cmd.Parameters, "target.user");
        Assert.Equal("IS_SECURITY.fsp_sms_user_profile_gk", ActivationProfileProcedure.Name);
        Assert.Equal(2, cmd.Parameters.Count);
        Assert.Equal("target.user", cmd.Parameters["puser_id"].Value);
        Assert.Equal(OracleDbType.NVarchar2, cmd.Parameters["puser_id"].OracleDbType);
        Assert.Equal(OracleDbType.RefCursor, cmd.Parameters["presult_set_cur"].OracleDbType);
        Assert.Equal(ParameterDirection.Output, cmd.Parameters["presult_set_cur"].Direction);
    }

    [Theory]
    [InlineData("target.user", "A", "cipher", "000123", true)]
    [InlineData("other", "A", "cipher", "000123", false)]
    [InlineData("target.user", "U", "cipher", "000123", false)]
    [InlineData("target.user", "A", null, "000123", false)]
    [InlineData("target.user", "A", "cipher", null, false)]
    public void Maps_only_matching_authorized_profile(string user, string status, string? email, string? account, bool valid)
    {
        using var table = new DataTable();
        foreach (var name in new[] { "AUTH_STATUS_ID", "EMAIL_ADDRESS_OLD", "ACC_NO", "EMAIL_ADDRESS", "USER_ID" })
            table.Columns.Add(name);
        table.Rows.Add(status, "old", account, email, user);
        using var reader = table.CreateDataReader();
        Assert.True(reader.Read());
        var result = ActivationProfileProcedure.Map(reader, "target.user", true);
        if (!valid) { Assert.Null(result); return; }
        Assert.Equal("cipher", result!.EncryptedEmail);
        Assert.Equal("000123", result.Account);
        Assert.True(result.AlreadySent);
    }
}
