# Persistence contracts

Add feature-specific repository interfaces here, using domain models or application DTOs and CancellationToken. Implement these interfaces in ICare.Infrastructure and inject them into application use cases. Keep OracleConnection, OracleParameter, OracleDbType, DbDataReader and stored procedure names out of this project.

Procedure names and database mappings belong in infrastructure repositories. The API must not accept arbitrary procedure names, SQL or database parameters from clients. No business repository has been invented before its procedure contract is supplied.
