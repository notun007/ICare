using Microsoft.Extensions.Configuration;
using Oracle.ManagedDataAccess.Client;

namespace ICare.Infrastructure.Persistence.Oracle;

public sealed class OracleConnectionFactory(IConfiguration configuration) : IOracleConnectionFactory
{
    public OracleConnection CreateConnection()
    {
        var connectionString = configuration.GetConnectionString("Oracle");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("Oracle connection is not configured. Configure ConnectionStrings:Oracle outside source control.");
        try
        {
            _ = new OracleConnectionStringBuilder(connectionString);
            return new OracleConnection(connectionString);
        }
        catch (Exception exception) when (exception is ArgumentException or OracleException)
        {
            throw new InvalidOperationException("The Oracle connection configuration is invalid.");
        }
    }
}

