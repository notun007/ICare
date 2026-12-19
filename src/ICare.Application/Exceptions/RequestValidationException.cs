namespace ICare.Application.Exceptions;

public sealed class RequestValidationException(IReadOnlyDictionary<string, string[]> errors)
    : Exception("One or more request values are invalid.")
{
    public IReadOnlyDictionary<string, string[]> Errors { get; } = errors;
}
