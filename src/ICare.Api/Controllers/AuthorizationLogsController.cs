using System.ComponentModel.DataAnnotations;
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
        [FromQuery, Required] string functionId, [FromQuery] string? branchId, CancellationToken cancellationToken)
    {
        var userId = User.FindFirst("user_id")?.Value;
        if (string.IsNullOrWhiteSpace(userId)) return Forbid();
        return Ok(await query.ExecuteAsync(new(branchId, userId, functionId, LogStatus: "U", VerificationFlag: "1"),
            cancellationToken));
    }
}
