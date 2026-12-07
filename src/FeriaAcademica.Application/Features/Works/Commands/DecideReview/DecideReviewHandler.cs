using FeriaAcademica.Application.Abstractions;
using FeriaAcademica.Application.Features.Notifications.Queries.ListMyNotifications;
using FeriaAcademica.Domain.Common;
using FeriaAcademica.Domain.Events;
using FeriaAcademica.Domain.Notifications;
using FeriaAcademica.Domain.Works;
using Mediator;

namespace FeriaAcademica.Application.Features.Works.Commands.DecideReview;

internal sealed class DecideReviewHandler(
    IWorkRepository works, IParticipationRepository participations, IAcademicEventRepository events, INotificationRepository notifications, IUnitOfWork uow,
    IRealtimePublisher realtime)
    : ICommandHandler<DecideReviewCommand, Unit>
{
    public const string NotificationType = "WorkReviewed";

    public async ValueTask<Unit> Handle(DecideReviewCommand c, CancellationToken ct)
    {
        // Nullable on purpose: a request without a decision must not fall back to the enum's default, which is Approved.
        if (c.Decision is not { } decision || !Enum.IsDefined(decision)) throw new DomainException("The decision must be Approved, SendBack or Rejected.");

        var work = await works.GetAsync(c.WorkId, ct) ?? throw new DomainException("Work not found.");
        var now = DateTime.UtcNow;
        var participation = await participations.GetAsync(work.ParticipationId, ct) ?? throw new DomainException("Participation not found.");
        var academicEvent = await events.GetAsync(participation.EventId, ct) ?? throw new DomainException("Event not found.");
        academicEvent.EnsureAcceptsReviews(DateTime.UtcNow);
        work.Decide(c.ReviewerId, decision, c.Feedback?.Trim(), now, academicEvent.SubmissionDeadline);

        // The message follows the resulting status, so a closure by the rejection limit is reported as a rejection.
        var outcome = work.Status switch
        {
            WorkStatus.Admitted => "was approved",
            WorkStatus.Draft => "was sent back for correction: apply the feedback and submit it again",
            _ => "was rejected",
        };
        var notification = Notification.Create(participation.UserId, participation.EventId, NotificationType, $"Your work \"{work.Title}\" {outcome}.", now);
        await notifications.AddAsync(notification, ct);

        await uow.SaveChangesAsync(ct);
        realtime.ToUser(participation.UserId, RealtimeEvents.Notification, NotificationDto.From(notification));   // after saving, so nothing unsaved is announced
        return Unit.Value;
    }
}
