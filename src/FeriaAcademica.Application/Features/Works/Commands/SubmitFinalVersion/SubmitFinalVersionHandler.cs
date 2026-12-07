using FeriaAcademica.Application.Abstractions;
using FeriaAcademica.Application.Features.Notifications.Queries.ListMyNotifications;
using FeriaAcademica.Application.Features.Works.Commands.AddArtifact;
using FeriaAcademica.Domain.Common;
using FeriaAcademica.Domain.Events;
using FeriaAcademica.Domain.Notifications;
using FeriaAcademica.Domain.Works;
using Mediator;

namespace FeriaAcademica.Application.Features.Works.Commands.SubmitFinalVersion;

internal sealed class SubmitFinalVersionHandler(IWorkRepository works, IParticipationRepository participations, INotificationRepository notifications, IFileStorage storage, IUnitOfWork uow, IRealtimePublisher realtime, IAcademicEventRepository events)
    : ICommandHandler<SubmitFinalVersionCommand, AddedArtifact>
{
    public const string NotificationType = "FinalVersionSubmitted";

    public async ValueTask<AddedArtifact> Handle(SubmitFinalVersionCommand c, CancellationToken ct)
    {
        var work = await works.GetAsync(c.WorkId, ct) ?? throw new DomainException("Work not found.");
        var participation = await participations.GetAsync(work.ParticipationId, ct) ?? throw new DomainException("Participation not found.");
        participation.EnsureOwnedBy(c.ActorId);
        var academicEvent = await events.GetAsync(participation.EventId, ct) ?? throw new DomainException("Event not found.");
        academicEvent.EnsureAcceptsFinalVersion();

        var now = DateTime.UtcNow;
        var fileId = Guid.NewGuid();
        var artifact = work.SubmitFinalVersion(WorkFileLocation.Url(work.Id, fileId), c.FileName, c.SizeBytes, now);   // validates before anything is stored

        var notification = Notification.Create(work.ProfessorId, participation.EventId, NotificationType, $"The final version of \"{work.Title}\" was submitted.", now);
        await notifications.AddAsync(notification, ct);
        await storage.SaveAsync(WorkFileLocation.Key(work.Id, fileId) + Path.GetExtension(c.FileName.Trim()).ToLowerInvariant(), c.Content, ct);
        await uow.SaveChangesAsync(ct);
        realtime.ToUser(work.ProfessorId, RealtimeEvents.Notification, NotificationDto.From(notification));   // after saving, so nothing unsaved is announced
        return new AddedArtifact(artifact.Id, artifact.Version);
    }
}
