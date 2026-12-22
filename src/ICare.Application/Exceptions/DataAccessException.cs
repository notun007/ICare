namespace ICare.Application.Exceptions;

// Provider errors, SQL and connection details must not cross the application boundary.
public sealed class DataAccessException(string message = "The database operation could not be completed.") : Exception(message)
{
    public string? AuthorizationFailure { get; init; }
}
