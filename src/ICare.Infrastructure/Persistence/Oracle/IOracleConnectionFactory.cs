using Oracle.ManagedDataAccess.Client;

namespace ICare.Infrastructure.Persistence.Oracle;

public interface IOracleConnectionFactory
{
    // Returns a closed connection; the caller owns its lifetime.
    OracleConnection CreateConnection();
}
