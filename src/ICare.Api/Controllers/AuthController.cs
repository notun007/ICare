using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using ICare.Application.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ICare.Api.Controllers;

[ApiController]
[Route("api/auth")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AuthController(LoginUser login) : ControllerBase
{
    [HttpPost("login")]
    [AllowAnonymous]
    [RequestSizeLimit(8192)]
    [ProducesResponseType<SignedInUser>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<SignedInUser>> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        if (!IsAppRequest()) return BadRequest();
        var user = await login.ExecuteAsync(request.UserId, request.Password, cancellationToken);
        if (user is null) return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "User Id or password is incorrect.");
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.UserId), new(ClaimTypes.Name, user.UserName),
            new(ClaimTypes.AuthenticationMethod, user.IsProfilePreview ? "profile-preview" : "password"),
        };
        if (user.HomeBranchId is not null) claims.Add(new("home_branch_id", user.HomeBranchId));
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)),
            new AuthenticationProperties { IsPersistent = false });
        return Ok(user);
    }

    [HttpGet("session")]
    [Authorize]
    public ActionResult<SignedInUser> Session() => Ok(new SignedInUser(
        User.FindFirstValue(ClaimTypes.NameIdentifier)!, User.Identity!.Name!, User.FindFirstValue("home_branch_id"),
        User.HasClaim(ClaimTypes.AuthenticationMethod, "profile-preview")));

    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout()
    {
        if (!IsAppRequest()) return BadRequest();
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return NoContent();
    }

    // Cross-site HTML forms cannot supply this header. Keep CORS restricted to the intended frontend.
    private bool IsAppRequest() => Request.Headers["X-ICare-Request"] == "1";
}

public sealed class LoginRequest
{
    [Required, StringLength(200)] public string UserId { get; init; } = "";
    [Required, StringLength(256)] public string Password { get; init; } = "";
}
