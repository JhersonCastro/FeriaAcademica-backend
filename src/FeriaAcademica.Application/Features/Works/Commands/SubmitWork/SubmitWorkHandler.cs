using FeriaAcademica.Application.Abstractions;
using FeriaAcademica.Application.Features.Notifications.Queries.ListMyNotifications;
using FeriaAcademica.Domain.Common;
using FeriaAcademica.Domain.Events;
using FeriaAcademica.Domain.Notifications;
using FeriaAcademica.Domain.Works;
using Mediator;

namespace FeriaAcademica.Application.Features.Works.Commands.SubmitWork;

internal sealed class SubmitWorkHandler(IWorkRepository works, IParticipationRepository participations, IAcademicEventRepository events, INotificationRepository notifications, IUnitOfWork uow,
    IRealtimePublisher realtime)
    : ICommandHandler<SubmitWorkCommand, Unit>
{
    public const string NotificationType = "WorkSubmitted";

    public async ValueTask<Unit> Handle(SubmitWorkCommand c, CancellationToken ct)
    {
        var work = await works.GetAsync(c.WorkId, ct) ?? throw new DomainException("Work not found.");
        var participation = await participations.GetAsync(work.ParticipationId, ct) ?? throw new DomainException("Participation not found.");
        participation.EnsureOwnedBy(c.ActorId);
        var academicEvent = await events.GetAsync(participation.EventId, ct) ?? throw new DomainException("Event not found.");
        var now = DateTime.UtcNow;
        academicEvent.EnsureAcceptsWorks(now);
        work.Submit(c.ActorId, now, academicEvent.SubmissionDeadline);
        // The reviewer is told about a first submission and about every corrected version (the attempt grows each time a work is sent back).
        var text = work.CurrentAttempt > 1 ? $"A corrected version of \"{work.Title}\" was submitted for your review." : $"The work \"{work.Title}\" was submitted for your review.";
        var notification = Notification.Create(work.ProfessorId, participation.EventId, NotificationType, text, now);
        await notifications.AddAsync(notification, ct);
        await uow.SaveChangesAsync(ct);
        realtime.ToUser(work.ProfessorId, RealtimeEvents.Notification, NotificationDto.From(notification));
        return Unit.Value;
    }
}
