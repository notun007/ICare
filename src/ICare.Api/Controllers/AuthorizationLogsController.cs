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
        var homeBranchId = User.FindFirst("home_branch_id")?.Value;
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(homeBranchId)) return Forbid();

        var selectedBranch = branchId?.Trim();
        if (selectedBranch is { Length: > 128 })
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["branchId"] = ["Use at most 128 characters."]
            }));

        // Oracle requires the user's home branch to open the cursor. Verification flag 1
        // returns authorized results across branches, so apply the optional selection afterward.
        var result = await query.ExecuteAsync(new(homeBranchId, userId, functionId, LogStatus: "U", VerificationFlag: "1"),
            cancellationToken);
        if (!string.IsNullOrEmpty(selectedBranch))
            result = result with { Items = result.Items.Where(row =>
                string.Equals(row.BranchId?.Trim(), selectedBranch, StringComparison.Ordinal)).ToArray() };

        return Ok(result);
    }
}
