using CompanyDocs.Application.Dtos;
using CompanyDocs.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace CompanyDocs.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(IAuthService auth) : ControllerBase
{
    [HttpPost("login"), AllowAnonymous, EnableRateLimiting("auth")]
    [ProducesResponseType<AuthResponse>(200)]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request, CancellationToken ct) =>
        await auth.LoginAsync(request, ct);

    [HttpPost("refresh"), AllowAnonymous, EnableRateLimiting("auth")]
    public async Task<ActionResult<AuthResponse>> Refresh(RefreshRequest request, CancellationToken ct) =>
        await auth.RefreshAsync(request, ct);

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(RefreshRequest request, CancellationToken ct)
    {
        await auth.LogoutAsync(request, ct);
        return NoContent();
    }

    [HttpGet("me")]
    public async Task<ActionResult<UserDto>> Me(CancellationToken ct) => await auth.GetCurrentAsync(ct);

    /// <summary>Завершение регистрации по приглашению (токен выдаётся при создании приглашения).</summary>
    [HttpPost("accept-invitation"), AllowAnonymous, EnableRateLimiting("auth")]
    public async Task<ActionResult<UserDto>> AcceptInvitation(AcceptInvitationRequest request, CancellationToken ct) =>
        CreatedAtAction(nameof(Me), await auth.AcceptInvitationAsync(request, ct));
}
