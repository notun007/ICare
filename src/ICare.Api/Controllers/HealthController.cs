using ICare.Application.Health;
using Microsoft.AspNetCore.Mvc;

namespace ICare.Api.Controllers;

[ApiController]
[Route("api/health")]
public sealed class HealthController(GetApiHealth health) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<ApiHealth>(StatusCodes.Status200OK)]
    public ActionResult<ApiHealth> Get() => Ok(health.Execute());
}
