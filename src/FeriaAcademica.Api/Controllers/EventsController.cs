using FeriaAcademica.Application.Features.Events.Commands.ArchiveEvent;
using FeriaAcademica.Application.Features.Events.Commands.AssignEventRole;
using FeriaAcademica.Application.Features.Events.Commands.CancelEvent;
using FeriaAcademica.Application.Features.Events.Commands.CloseEvent;
using FeriaAcademica.Application.Features.Events.Commands.CreateEvent;
using FeriaAcademica.Application.Features.Events.Commands.PublishEvent;
using FeriaAcademica.Application.Features.Events.Commands.RemoveEventRole;
using FeriaAcademica.Application.Features.Events.Commands.RemoveEventStage;
using FeriaAcademica.Application.Features.Events.Commands.RescheduleEventStage;
using FeriaAcademica.Application.Features.Events.Commands.SaveCertificateTemplate;
using FeriaAcademica.Application.Features.Events.Commands.SaveEventReport;
using FeriaAcademica.Application.Features.Events.Commands.ScheduleEventStage;
using FeriaAcademica.Application.Features.Events.Commands.ScheduleEventStages;
using FeriaAcademica.Application.Features.Events.Commands.SetEventCapacity;
using FeriaAcademica.Application.Features.Events.Queries.DownloadEventReport;
using FeriaAcademica.Application.Features.Events.Queries.GetCertificateTemplate;
using FeriaAcademica.Application.Features.Events.Queries.GetEventDashboard;
using FeriaAcademica.Application.Features.Events.Queries.GetEventReport;
using FeriaAcademica.Application.Features.Events.Queries.GetEventSummary;
using FeriaAcademica.Application.Features.Events.Queries.GetMyParticipation;
using FeriaAcademica.Application.Features.Events.Queries.ListEventProfessors;
using FeriaAcademica.Application.Features.Events.Queries.ListEventRoles;
using FeriaAcademica.Application.Features.Events.Queries.ListEvents;
using FeriaAcademica.Application.Features.Events.Queries.ListEventStages;
using FeriaAcademica.Application.Features.Invitations.Commands.SendInvitation;
using FeriaAcademica.Domain.Events;
using FeriaAcademica.Infrastructure.Identity;
using System.Text.Json.Serialization;
using Mediator;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FeriaAcademica.Api.Controllers;

[ApiController, Route("api/events"), Authorize]
public class EventsController(IMediator mediator) : ControllerBase
{
    /// <summary>Stages is optional: the timeline programmed in the creation form, saved with the fair.</summary>
    public sealed record CreateEventRequest(Guid InstitutionId, string Name, int? Capacity = null, IReadOnlyList<NewEventStage>? Stages = null);
    public sealed record SetCapacityRequest(int? Capacity);
    public sealed record ScheduleStageRequest(DateTime StartDate, DateTime EndDate);
    public sealed record StageChangeRequest([property: JsonConverter(typeof(JsonStringEnumConverter))] StageType Type, DateTime StartDate, DateTime EndDate);
    public sealed record ScheduleStagesRequest(IReadOnlyList<StageChangeRequest>? Stages);
    public sealed record CancelRequest(string? Reason);
    public sealed record EditStageRequest(DateTime? StartDate, DateTime? EndDate);
    public sealed record AssignRoleRequest(Guid UserId, string Role);
    public sealed record InviteRequest(string Email, string Role);
    public sealed record CertificateTemplateRequest(string? Title, string? Body, string? SignerName, string? SignerRole);
    public sealed record SaveReportRequest(string? Html);

    [HttpGet]
    public async Task<IReadOnlyList<EventDto>> List(CancellationToken ct) => await mediator.Send(new ListEventsQuery(), ct);

    /// <summary>The signed-in person's participation in the event (what a new work is created under, and who invited them); 404 if they have none.</summary>
    [HttpGet("{id:guid}/participations/me")]
    public async Task<IActionResult> GetMyParticipation(Guid id, CancellationToken ct) =>
        await mediator.Send(new GetMyParticipationQuery(id, User.UserId()), ct) is { } participation ? Ok(participation) : NotFound();

    /// <summary>The event's professors (people with the Teacher role in it), from whom an author picks the reviewer of a work.</summary>
    [HttpGet("{id:guid}/professors")]
    public async Task<IReadOnlyList<ProfessorDto>> ListProfessors(Guid id, CancellationToken ct) => await mediator.Send(new ListEventProfessorsQuery(id), ct);

    [HttpPost, Authorize(Policy = AppClaims.CoordinatorPolicy)]
    public async Task<IActionResult> Create(CreateEventRequest r, CancellationToken ct)
    {
        var id = await mediator.Send(new CreateEventCommand(r.InstitutionId, r.Name, User.UserId(), r.Capacity, r.Stages), ct);
        return Created($"/api/events/{id}", new { id });
    }

    [HttpPost("{id:guid}/publish"), Authorize(Policy = AppClaims.CoordinatorPolicy)]
    public async Task<IActionResult> Publish(Guid id, CancellationToken ct)
    {
        await mediator.Send(new PublishEventCommand(id), ct);
        return NoContent();
    }

    /// <summary>Ends a published or ongoing event: certificates become available and registrations stop.</summary>
    [HttpPost("{id:guid}/close"), Authorize(Policy = AppClaims.CoordinatorPolicy)]
    public async Task<IActionResult> Close(Guid id, CancellationToken ct)
    {
        await mediator.Send(new CloseEventCommand(id), ct);
        return NoContent();
    }

    /// <summary>Cancels a fair that has not closed yet; the reason is required.</summary>
    [HttpPost("{id:guid}/cancel"), Authorize(Policy = AppClaims.CoordinatorPolicy)]
    public async Task<IActionResult> Cancel(Guid id, CancelRequest r, CancellationToken ct)
    {
        await mediator.Send(new CancelEventCommand(id, r.Reason), ct);
        return NoContent();
    }

    /// <summary>Archives a closed fair.</summary>
    [HttpPost("{id:guid}/archive"), Authorize(Policy = AppClaims.CoordinatorPolicy)]
    public async Task<IActionResult> Archive(Guid id, CancellationToken ct)
    {
        await mediator.Send(new ArchiveEventCommand(id), ct);
        return NoContent();
    }

    /// <summary>Sets the seats for registrations (null removes the limit); it cannot go below the people already registered.</summary>
    [HttpPut("{id:guid}/capacity"), Authorize(Policy = AppClaims.CoordinatorPolicy)]
    public async Task<IActionResult> SetCapacity(Guid id, SetCapacityRequest r, CancellationToken ct)
    {
        await mediator.Send(new SetEventCapacityCommand(id, r.Capacity), ct);
        return NoContent();
    }

    /// <summary>Sets the dates of several stages at once; the timeline rules are checked after all of them are applied, and nothing is saved if one fails.</summary>
    [HttpPut("{id:guid}/stages"), Authorize(Policy = AppClaims.CoordinatorPolicy)]
    public async Task<IActionResult> ScheduleStages(Guid id, ScheduleStagesRequest r, CancellationToken ct)
    {
        await mediator.Send(new ScheduleEventStagesCommand(id, (r.Stages ?? []).Select(s => new StageChange(s.Type, s.StartDate, s.EndDate)).ToList()), ct);
        return NoContent();
    }

    /// <summary>Sets a stage's dates; the end of the Reception stage is the submission deadline.</summary>
    [HttpPut("{id:guid}/stages/{type}"), Authorize(Policy = AppClaims.CoordinatorPolicy)]
    public async Task<IActionResult> ScheduleStage(Guid id, StageType type, ScheduleStageRequest r, CancellationToken ct)
    {
        await mediator.Send(new ScheduleEventStageCommand(id, type, r.StartDate, r.EndDate), ct);
        return NoContent();
    }

    /// <summary>Changes only the dates that are sent (start, end or both) of a stage in the timeline; a stage without dates needs both.</summary>
    [HttpPatch("{id:guid}/stages/{type}"), Authorize(Policy = AppClaims.CoordinatorPolicy)]
    public async Task<IActionResult> EditStage(Guid id, StageType type, EditStageRequest r, CancellationToken ct)
    {
        await mediator.Send(new RescheduleEventStageCommand(id, type, r.StartDate, r.EndDate), ct);
        return NoContent();
    }

    /// <summary>The stages in the event's timeline, in date order, with their order in the natural sequence. A stage that was removed does not appear. Anyone signed in can read it.</summary>
    [HttpGet("{id:guid}/stages")]
    public async Task<IActionResult> ListStages(Guid id, CancellationToken ct) =>
        await mediator.Send(new ListEventStagesQuery(id), ct) is { } stages ? Ok(stages) : NotFound();

    /// <summary>Takes a stage out of the timeline (it is not deleted: scheduling it again with the PUT brings it back). A published event keeps at least one active stage.</summary>
    [HttpDelete("{id:guid}/stages/{type}"), Authorize(Policy = AppClaims.CoordinatorPolicy)]
    public async Task<IActionResult> RemoveStage(Guid id, StageType type, CancellationToken ct)
    {
        await mediator.Send(new RemoveEventStageCommand(id, type), ct);
        return NoContent();
    }

    /// <summary>Gives a user a role in this event (Teacher, Jury, Participant or Attendee).</summary>
    [HttpPost("{id:guid}/roles"), Authorize(Policy = AppClaims.CoordinatorPolicy)]
    public async Task<IActionResult> AssignRole(Guid id, AssignRoleRequest r, CancellationToken ct)
    {
        await mediator.Send(new AssignEventRoleCommand(id, r.UserId, r.Role), ct);
        return NoContent();
    }

    /// <summary>Who holds which role in this event.</summary>
    [HttpGet("{id:guid}/roles"), Authorize(Policy = AppClaims.CoordinatorPolicy)]
    public async Task<IActionResult> ListRoles(Guid id, CancellationToken ct) =>
        await mediator.Send(new ListEventRolesQuery(id), ct) is { } roles ? Ok(roles) : NotFound();

    /// <summary>Takes a teacher or jury member out of this event, while nothing depends on them.</summary>
    [HttpDelete("{id:guid}/roles/{userId:guid}/{role}"), Authorize(Policy = AppClaims.CoordinatorPolicy)]
    public async Task<IActionResult> RemoveRole(Guid id, Guid userId, string role, CancellationToken ct)
    {
        await mediator.Send(new RemoveEventRoleCommand(id, userId, role), ct);
        return NoContent();
    }

    /// <summary>A teacher of the event invites a student (Participant) or a guest (Attendee), internal or external.</summary>
    [HttpPost("{id:guid}/invitations")]
    public async Task<IActionResult> Invite(Guid id, InviteRequest r, CancellationToken ct)
    {
        var invitationId = await mediator.Send(new SendInvitationCommand(id, r.Email, r.Role, User.UserId()), ct);
        return Created($"/api/events/{id}/invitations/{invitationId}", new { id = invitationId });
    }

    /// <summary>The event's consolidated figures (works, registered people and attendees), up to date when asked for.</summary>
    [HttpGet("{id:guid}/report/summary"), Authorize(Policy = AppClaims.CoordinatorPolicy)]
    public async Task<IActionResult> GetSummary(Guid id, CancellationToken ct) =>
        await mediator.Send(new GetEventSummaryQuery(id), ct) is { } summary ? Ok(summary) : NotFound();

    /// <summary>Certificates, turnout, ranking of the works and the results of each evaluation question.</summary>
    [HttpGet("{id:guid}/dashboard"), Authorize(Policy = AppClaims.CoordinatorPolicy)]
    public async Task<IActionResult> GetDashboard(Guid id, CancellationToken ct) =>
        await mediator.Send(new GetEventDashboardQuery(id), ct) is { } dashboard ? Ok(dashboard) : NotFound();

    /// <summary>The event's certificate text; the default one when the event has none of its own.</summary>
    [HttpGet("{id:guid}/certificate-template"), Authorize(Policy = AppClaims.CoordinatorPolicy)]
    public async Task<CertificateTemplateDto> GetCertificateTemplate(Guid id, CancellationToken ct) => await mediator.Send(new GetCertificateTemplateQuery(id), ct);

    /// <summary>Saves the certificate text; it may use {nombre}, {feria}, {tipo} and {fecha}, and any other placeholder is rejected.</summary>
    [HttpPut("{id:guid}/certificate-template"), Authorize(Policy = AppClaims.CoordinatorPolicy)]
    public async Task<IActionResult> SaveCertificateTemplate(Guid id, CertificateTemplateRequest r, CancellationToken ct)
    {
        await mediator.Send(new SaveCertificateTemplateCommand(id, r.Title, r.Body, r.SignerName, r.SignerRole), ct);
        return NoContent();
    }

    /// <summary>The event's report: the HTML the administrator composed.</summary>
    [HttpGet("{id:guid}/report"), Authorize(Policy = AppClaims.CoordinatorPolicy)]
    public async Task<IActionResult> GetReport(Guid id, CancellationToken ct) =>
        await mediator.Send(new GetEventReportQuery(id), ct) is { } report ? Ok(report) : NotFound();

    /// <summary>Creates the report or replaces its content (text, styles and inline images as HTML).</summary>
    [HttpPut("{id:guid}/report"), Authorize(Policy = AppClaims.CoordinatorPolicy)]
    public async Task<IActionResult> SaveReport(Guid id, SaveReportRequest r, CancellationToken ct)
    {
        await mediator.Send(new SaveEventReportCommand(id, r.Html, User.UserId()), ct);
        return NoContent();
    }

    /// <summary>The report as a PDF, with the same content and format as the page.</summary>
    [HttpGet("{id:guid}/report/pdf"), Authorize(Policy = AppClaims.CoordinatorPolicy)]
    public async Task<IActionResult> DownloadReport(Guid id, CancellationToken ct)
    {
        var pdf = await mediator.Send(new DownloadEventReportQuery(id), ct);
        return File(pdf.Content, "application/pdf", pdf.FileName);
    }
}
