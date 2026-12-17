using System.ComponentModel.DataAnnotations;
using DocumentRAG.Services.Auth;
using DocumentRAG.Services.FlowPilot;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace DocumentRAG.Controllers;

public record RegisterRequest(
    [Required, StringLength(40)] string UserName,
    [StringLength(80)] string? DisplayName,
    [Required, StringLength(100)] string Password);

public record LoginRequest([Required, StringLength(40)] string UserName, [Required, StringLength(100)] string Password);

public record RefreshRequest([Required, StringLength(200)] string RefreshToken);

public record RolesRequest([Required] List<string> Roles);

/// <summary>Step 1: register, login, refresh, logout, and the admin's role management.</summary>
[ApiController]
[Route("auth")]
public class AuthController : ControllerBase
{
    private readonly AuthService _auth;

    public AuthController(AuthService auth)
    {
        _auth = auth;
    }

    [HttpPost("register")]
    [EnableRateLimiting(FlowPilotRegistration.AuthRateLimit)]
    public async Task<ActionResult<AuthResult>> Register(RegisterRequest request, CancellationToken ct)
    {
        var outcome = await _auth.RegisterAsync(request.UserName, request.DisplayName ?? "", request.Password, ct);

        if (outcome.Result == null)
        {
            return BadRequest(new { error = outcome.Error });
        }

        return outcome.Result;
    }

    [HttpPost("login")]
    [EnableRateLimiting(FlowPilotRegistration.AuthRateLimit)]
    public async Task<ActionResult<AuthResult>> Login(LoginRequest request, CancellationToken ct)
    {
        var outcome = await _auth.LoginAsync(request.UserName, request.Password, ct);
        return ToResponse(outcome);
    }

    [HttpPost("refresh")]
    [EnableRateLimiting(FlowPilotRegistration.AuthRateLimit)]
    public async Task<ActionResult<AuthResult>> Refresh(RefreshRequest request, CancellationToken ct)
    {
        var outcome = await _auth.RefreshAsync(request.RefreshToken, ct);
        return ToResponse(outcome);
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(RefreshRequest request, CancellationToken ct)
    {
        await _auth.LogoutAsync(request.RefreshToken, ct);
        return NoContent();
    }

    /// <summary>Who am I, according to my token.</summary>
    [HttpGet("me")]
    [Authorize]
    public IActionResult Me()
    {
        var roles = new List<string>();

        foreach (var claim in User.FindAll("role"))
        {
            roles.Add(claim.Value);
        }

        return Ok(new UserInfo
        {
            Id = User.FindFirst("sub")?.Value ?? "",
            DisplayName = User.FindFirst("name")?.Value ?? "",
            Roles = roles
        });
    }

    [HttpGet("users")]
    [Authorize(Roles = "admin")]
    public async Task<ActionResult<List<UserInfo>>> Users(CancellationToken ct)
    {
        return await _auth.ListUsersAsync(ct);
    }

    [HttpPut("users/{id}/roles")]
    [Authorize(Roles = "admin")]
    public async Task<IActionResult> SetRoles(string id, RolesRequest request, CancellationToken ct)
    {
        var error = await _auth.SetRolesAsync(id, request.Roles, ct);

        if (error != null)
        {
            return BadRequest(new { error });
        }

        return NoContent();
    }

    private ActionResult<AuthResult> ToResponse(AuthOutcome outcome)
    {
        if (outcome.Result == null)
        {
            return Unauthorized(new { error = outcome.Error });
        }

        return outcome.Result;
    }
}
