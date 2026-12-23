using ICare.Application.AuthorizationLogs;
using Microsoft.AspNetCore.Mvc;

namespace ICare.Api.Controllers;

[ApiController]
[Route("api/authorization-logs/authorize")]
public sealed class AuthorizationLogAuthorizationsController(AuthorizeAuthorizationLogs authorization) : ControllerBase
{
    [HttpPost("email-preview")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<ActionResult<IReadOnlyList<EmailPreview>>> Preview(
        [FromBody] AuthorizationLogAuthorizationRequest request, CancellationToken cancellationToken)
    {
        var user = User.FindFirst("user_id")?.Value;
        var branch = User.FindFirst("home_branch_id")?.Value;
        if (string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(branch)) return Forbid();
        return Ok(await authorization.PreviewAsync(request, user, branch, cancellationToken));
    }

    [HttpPost]
    [ProducesResponseType<AuthorizationLogAuthorizationResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<AuthorizationLogAuthorizationResult>> Post(
        [FromBody] AuthorizationLogAuthorizationRequest request, CancellationToken cancellationToken)
    {
        var authorizerId = User.FindFirst("user_id")?.Value;
        var homeBranchId = User.FindFirst("home_branch_id")?.Value;
        if (string.IsNullOrWhiteSpace(authorizerId) || string.IsNullOrWhiteSpace(homeBranchId)) return Forbid();
        return Ok(await authorization.ExecuteAsync(request, authorizerId, homeBranchId, cancellationToken));
    }
}
