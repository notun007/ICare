using ICare.Application.AuthorizationLogs;
using Microsoft.AspNetCore.Mvc;

namespace ICare.Api.Controllers;

[ApiController]
[Route("api/authorization-logs")]
public sealed class AuthorizationLogsController(GetAuthorizationLogs query) : ControllerBase
{
    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType<AuthorizationLogResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<AuthorizationLogResult>> Get(
        [FromQuery] string branchId = "0001", [FromQuery] string userId = "nazifa.islam",
        [FromQuery] string functionId = "0633011", [FromQuery] string logStatus = "U",
        [FromQuery] string verificationFlag = "1", CancellationToken cancellationToken = default)
        => Ok(await query.ExecuteAsync(new(branchId, userId, functionId, logStatus, verificationFlag), cancellationToken));
}
