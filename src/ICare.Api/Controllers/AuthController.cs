using System.ComponentModel.DataAnnotations;
using ICare.Api.Authentication;
using ICare.Application.Authentication;
using ICare.Application.Branches;
using ICare.Application.Exceptions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ICare.Api.Controllers;

[ApiController]
[Route("api/auth")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AuthController(LoginUser login, IBranchDirectory branches, JwtSessionService sessions) : ControllerBase
{
    [HttpPost("login")]
    [AllowAnonymous]
    [RequestSizeLimit(8192)]
    [ProducesResponseType<AuthenticatedSessionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<AuthenticatedSessionResponse>> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        if (!IsAppRequest()) return BadRequest();
        var user = await login.ExecuteAsync(request.UserId, request.Password, cancellationToken);
        if (user is null) return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "User Id or password is incorrect.");
        var branchName = await ResolveBranchNameAsync(user.HomeBranchId!, cancellationToken);
        var previous = await HttpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        sessions.Revoke(previous.Principal);
        var session = sessions.Create(user, branchName);
        try
        {
            var response = sessions.Issue(session);
            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
                JwtSessionService.CreateCookiePrincipal(session, CookieAuthenticationDefaults.AuthenticationScheme),
                new AuthenticationProperties { IsPersistent = false, ExpiresUtc = session.ExpiresAtUtc, AllowRefresh = false });
            return Ok(response);
        }
        catch
        {
            sessions.Revoke(session);
            throw;
        }
    }

    [HttpGet("session")]
    [Authorize(AuthenticationSchemes = CookieAuthenticationDefaults.AuthenticationScheme)]
    public ActionResult<AuthenticatedSessionResponse> Session()
    {
        var session = sessions.Find(User);
        return session is null ? Unauthorized() : Ok(sessions.Issue(session));
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout()
    {
        if (!IsAppRequest()) return BadRequest();
        sessions.Revoke(User);
        var cookie = await HttpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        sessions.Revoke(cookie.Principal);
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return NoContent();
    }

    // Cross-site HTML forms cannot supply this header. Keep CORS restricted to the intended frontend.
    private bool IsAppRequest() => Request.Headers["X-ICare-Request"] == "1";

    private async Task<string?> ResolveBranchNameAsync(string branchId, CancellationToken cancellationToken)
    {
        try
        {
            var result = await branches.GetAsync(cancellationToken);
            var name = result.Items.FirstOrDefault(branch => branch.BranchId == branchId)?.BranchName.Trim();
            if (string.IsNullOrWhiteSpace(name) || name == branchId) return null;
            if (name.StartsWith(branchId, StringComparison.Ordinal))
            {
                var suffix = name[branchId.Length..].TrimStart();
                if (suffix.StartsWith('-')) return suffix[1..].TrimStart();
            }
            return name;
        }
        catch (BranchDirectoryUnavailableException)
        {
            return null;
        }
    }
}

public sealed class LoginRequest
{
    [Required, StringLength(200)] public string UserId { get; init; } = "";
    [Required, StringLength(256)] public string Password { get; init; } = "";
}
