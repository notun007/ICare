using ICare.Application.AuthorizationLogFunctions;
using Microsoft.AspNetCore.Mvc;

namespace ICare.Api.Controllers;

[ApiController]
[Route("api/authorization-log-functions")]
public sealed class AuthorizationLogFunctionsController(GetAuthorizationLogFunctions query) : ControllerBase
{
    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType<AuthorizationLogFunctionResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<AuthorizationLogFunctionResult>> Get(CancellationToken cancellationToken)
        => Ok(await query.ExecuteAsync(new(), cancellationToken));
}
