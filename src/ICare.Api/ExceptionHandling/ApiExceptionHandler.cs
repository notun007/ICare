using ICare.Application.Exceptions;
using Microsoft.AspNetCore.Diagnostics;

namespace ICare.Api.ExceptionHandling;

public sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken token)
    {
        if (exception is RequestValidationException validation)
        {
            await Results.ValidationProblem(validation.Errors.ToDictionary(pair => pair.Key, pair => pair.Value))
                .ExecuteAsync(context);
            return true;
        }
        if (exception is BranchDirectoryUnavailableException)
        {
            await Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Branch list is unavailable.", detail: "Try again later or contact support.").ExecuteAsync(context);
            return true;
        }
        if (exception is LoginUnavailableException)
        {
            await Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Login is unavailable.", detail: "Contact your administrator to complete password verification setup.")
                .ExecuteAsync(context);
            return true;
        }
        if (exception is DataAccessException)
        {
            logger.LogWarning("A database operation was unavailable.");
            await Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Database data is unavailable.",
                detail: "Check database connectivity and the stored procedure configuration.")
                .ExecuteAsync(context);
            return true;
        }
        logger.LogError("Request failed with exception type {ExceptionType}", exception.GetType().Name);
        await Results.Problem(statusCode: StatusCodes.Status500InternalServerError,
            title: "The request could not be completed.",
            extensions: new Dictionary<string, object?> { ["traceId"] = context.TraceIdentifier }).ExecuteAsync(context);
        return true;
    }
}


