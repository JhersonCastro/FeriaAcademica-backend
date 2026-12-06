using FeriaAcademica.Application.Features.Attendance.Commands.ScanAttendance;
using FeriaAcademica.Application.Features.Attendance.Queries.GetAttendanceSummary;
using FeriaAcademica.Application.Features.Registrations;
using FeriaAcademica.Application.Features.Registrations.Commands.RegisterForEvent;
using FeriaAcademica.Application.Features.Registrations.Queries.GetMyRegistration;
using FeriaAcademica.Application.Features.Registrations.Queries.ListEventRegistrations;
using FeriaAcademica.Api.Realtime;
using FeriaAcademica.Infrastructure.Realtime;
using Mediator;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FeriaAcademica.Api.Controllers;

/// <summary>Registration with a personal QR, and attendance taken by scanning it at the door.</summary>
[ApiController, Route("api/events/{eventId:guid}"), Authorize]
public class AttendanceController(IMediator mediator) : ControllerBase
{
    /// <summary>QrToken is the content the frontend read from the scanned QR code.</summary>
    public sealed record ScanRequest(string QrToken);

    /// <summary>Registers the signed-in user and returns the QR content to draw. Calling it again returns the same QR.</summary>
    [HttpPost("registrations")]
    public async Task<IActionResult> Register(Guid eventId, CancellationToken ct) =>
        User.IsSuperAdmin()
            ? StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails { Title = "Forbidden", Detail = "A super admin cannot register as an attendee or get an attendance QR.", Status = 403 })
            : Ok(await mediator.Send(new RegisterForEventCommand(eventId, User.UserId()), ct));

    /// <summary>Everyone registered for the event, with their status and when they entered. Super admin, coordinators and teachers of the event only.</summary>
    [HttpGet("registrations")]
    public async Task<IReadOnlyList<EventRegistrationDto>> List(Guid eventId, CancellationToken ct) =>
        await mediator.Send(new ListEventRegistrationsQuery(eventId, User.UserId(), User.IsSuperAdmin()), ct);

    /// <summary>The signed-in user's registration, with the QR content to draw and whether they already entered.</summary>
    [HttpGet("registrations/me")]
    public async Task<RegistrationDto> MyRegistration(Guid eventId, CancellationToken ct) =>
        await mediator.Send(new GetMyRegistrationQuery(eventId, User.UserId()), ct);

    /// <summary>Takes attendance from a scanned QR: Valid, AlreadyEntered or Invalid. Super admin, coordinators and teachers of the event only.</summary>
    [HttpPost("attendance/scan")]
    public async Task<ScanResultDto> Scan(Guid eventId, ScanRequest r, CancellationToken ct) =>
        await mediator.Send(new ScanAttendanceCommand(eventId, r.QrToken, User.UserId(), User.IsSuperAdmin()), ct);

    /// <summary>Registered, entered and pending counts; the frontend polls it to follow the turnout.</summary>
    [HttpGet("attendance/summary")]
    public async Task<AttendanceSummaryDto> Summary(Guid eventId, CancellationToken ct) =>
        await mediator.Send(new GetAttendanceSummaryQuery(eventId, User.UserId(), User.IsSuperAdmin()), ct);

    /// <summary>
    /// Server-Sent Events for the turnout of the event: <c>entered</c> (an <c>EventRegistrationDto</c>, sent first) and <c>summary</c>
    /// (an <c>AttendanceSummaryDto</c>) after each valid check-in, and <c>summary</c> alone when someone registers. Same access as
    /// <c>attendance/summary</c>. Authenticated by the session cookie. The client loads the current state over REST when it connects.
    /// </summary>
    [HttpGet("attendance/stream")]
    public async Task Stream(Guid eventId, [FromServices] RealtimeHub hub)
    {
        // Asking for the summary applies the access rule (and fails for an unknown event) before the connection is opened.
        await mediator.Send(new GetAttendanceSummaryQuery(eventId, User.UserId(), User.IsSuperAdmin()), HttpContext.RequestAborted);

        using var subscription = hub.SubscribeToEvent(eventId);
        await SseResponse.WriteAsync(HttpContext, subscription, hub.HeartbeatInterval);
    }
}
