using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ReliableChatServer.DTOs.Auth;
using ReliableChatServer.Extensions;
using ReliableChatServer.Services.Interfaces;

namespace ReliableChatServer.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class AuthController : ControllerBase
{
private readonly IAuthService _authService;

public AuthController(IAuthService authService)
{
    _authService = authService;
}

[HttpPost("register")]
public async Task<ActionResult<AuthResponse>> Register(
    RegisterRequest request,
    CancellationToken cancellationToken)
{
    var response = await _authService.RegisterAsync(
        request, cancellationToken);

    return Ok(response);
}

[HttpPost("login")]
public async Task<ActionResult<AuthResponse>> Login(
    LoginRequest request,
    CancellationToken cancellationToken)
{
    var response = await _authService.LoginAsync(
        request, cancellationToken);

    if (response is null)
        return Unauthorized(new { message = "Invalid username/email or password." });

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
