using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ReliableChatServer.DTOs.Auth;
using ReliableChatServer.Extensions;
using ReliableChatServer.Services.Interfaces;

namespace ReliableChatServer.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class AuthController(IAuthService authService) : ControllerBase
{
[AllowAnonymous]
[HttpPost("register")]
public async Task<ActionResult<AuthResponse>> Register(
RegisterRequest request,
CancellationToken cancellationToken)
{
var response = await authService.RegisterAsync(
request, cancellationToken);

    return Ok(response);
}

[AllowAnonymous]
[HttpPost("login")]
public async Task<ActionResult<AuthResponse>> Login(
    LoginRequest request,
    CancellationToken cancellationToken)
{
    var response = await authService.LoginAsync(
        request, cancellationToken);

    if (response is null)
        return Unauthorized(new
        {
            message = "Invalid username/email or password."
        });

    return Ok(response);
}

[Authorize]
[HttpGet("me")]
public IActionResult GetCurrentUser()
{
    var userId = User.GetUserId();
    return Ok(new { userId });
}
}
