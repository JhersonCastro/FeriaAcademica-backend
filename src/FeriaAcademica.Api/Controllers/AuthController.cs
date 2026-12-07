using FeriaAcademica.Application.Features.Auth.Commands.ForgotPassword;
using FeriaAcademica.Application.Features.Auth.Commands.Register;
using FeriaAcademica.Application.Features.Auth.Commands.ResetPassword;
using FeriaAcademica.Application.Features.Auth.Commands.SignIn;
using FeriaAcademica.Application.Features.Auth.Commands.SignOut;
using FeriaAcademica.Application.Features.Users.Queries.GetUser;
using Mediator;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FeriaAcademica.Api.Controllers;

[ApiController, Route("api/auth")]
public class AuthController(IMediator mediator) : ControllerBase
{
    public sealed record LoginRequest(string Email, string Password, bool Remember = false);
    public sealed record ForgotPasswordRequest(string Email);
    public sealed record ResetPasswordRequest(Guid UserId, string Token, string NewPassword);

    public sealed record RegisterRequest(string? FullName, string? Email, string? Password);

    /// <summary>
    /// Open sign-up, limited per IP. The account is active and has no roles (they arrive by invitation or from the super admin).
    /// It does not sign the person in: they use <c>login</c> afterwards.
    /// </summary>
    [HttpPost("register"), EnableRateLimiting(RegisterRateLimit)]
    public async Task<IActionResult> Register(RegisterRequest r, CancellationToken ct)
    {
        var id = await mediator.Send(new RegisterCommand(r.FullName, r.Email, r.Password), ct);
        return Created($"/api/users/{id}", new { id });
    }

    public const string RegisterRateLimit = "register";

    [HttpPost("login")]
    public async Task<UserDto> Login(LoginRequest r, CancellationToken ct)
    {
            var user = await mediator.Send(new SignInCommand(r.Email, r.Password, r.Remember), ct);
        HttpContext.Items[AuditMiddleware.UserIdItem] = user.Id;
        return user;
    }

    [HttpPost("logout"), Authorize]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        await mediator.Send(new SignOutCommand(), ct);
        return NoContent();
    }

    /// <summary>The session's user, with super admin flag and roles per event, so the frontend can build the menu.</summary>
    [HttpGet("me"), Authorize]
    public async Task<UserDto> Me(CancellationToken ct) => await mediator.Send(new GetUserQuery(User.UserId()), ct);

    [HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordRequest r, CancellationToken ct)
    {
        await mediator.Send(new ForgotPasswordCommand(r.Email), ct);
        return NoContent();
    }

    /// <summary>Used both to recover a password and to set the first one of an account created by the super admin.</summary>
    [HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest r, CancellationToken ct)
    {
        await mediator.Send(new ResetPasswordCommand(r.UserId, r.Token, r.NewPassword), ct);
        return NoContent();
    }
}
