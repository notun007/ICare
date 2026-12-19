using ICare.Application.Health;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;

namespace ICare.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/health")]
public sealed class HealthController(GetApiHealth health) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<ApiHealth>(StatusCodes.Status200OK)]
    public ActionResult<ApiHealth> Get() => Ok(health.Execute());
}
