using ICare.Application.Branches;
using Microsoft.AspNetCore.Mvc;

namespace ICare.Api.Controllers;

[ApiController]
[Route("api/branches")]
public sealed class BranchesController(GetBranches query) : ControllerBase
{
    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType<BranchListResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<BranchListResult>> Get(CancellationToken cancellationToken)
        => Ok(await query.ExecuteAsync(cancellationToken));
}
