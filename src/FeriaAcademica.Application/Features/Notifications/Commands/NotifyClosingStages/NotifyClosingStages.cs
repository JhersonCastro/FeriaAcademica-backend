using System.Globalization;
using FeriaAcademica.Application.Abstractions;
using FeriaAcademica.Application.Features.Notifications.Queries.ListMyNotifications;
using FeriaAcademica.Domain.Events;
using FeriaAcademica.Domain.Notifications;
using Mediator;

namespace FeriaAcademica.Application.Features.Notifications.Commands.NotifyClosingStages;

/// <summary>Tells the people concerned about the stages that are about to close; safe to run as often as wanted.</summary>
public sealed record NotifyClosingStagesCommand : ICommand<int>;

public interface IStageReminderReadModel
{
    /// <summary>The fairs that are not closed, archived or cancelled, with their stages.</summary>
    Task<IReadOnlyList<AcademicEvent>> ListRunningAsync(CancellationToken ct);
    /// <summary>Who cares about that stage; while the fair is not published, only the coordinators.</summary>
    Task<IReadOnlyList<Guid>> RecipientsAsync(Guid eventId, StageType stage, bool published, CancellationToken ct);
    /// <summary>Who already got exactly this message about the fair.</summary>
    Task<IReadOnlyList<Guid>> NotifiedAsync(Guid eventId, string type, string message, CancellationToken ct);
}

internal sealed class NotifyClosingStagesHandler(IStageReminderReadModel reminders, INotificationRepository notifications, IUnitOfWork uow,
    IRealtimePublisher realtime) : ICommandHandler<NotifyClosingStagesCommand, int>
{
    public const string NotificationType = "StageClosing";

    public async ValueTask<int> Handle(NotifyClosingStagesCommand c, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var created = new List<Notification>();
        foreach (var academicEvent in await reminders.ListRunningAsync(ct))
        foreach (var stage in academicEvent.Stages.Where(s => s.IsClosingSoon(now)))
        {
            // The end date is part of the message, so moving the date announces it again.
            var message = $"The {stage.Type} stage closes at {stage.EndDate!.Value.ToString("yyyy-MM-ddTHH:mm:ss'Z'", CultureInfo.InvariantCulture)}.";
            var done = await reminders.NotifiedAsync(academicEvent.Id, NotificationType, message, ct);
            foreach (var userId in (await reminders.RecipientsAsync(academicEvent.Id, stage.Type, academicEvent.IsLive, ct)).Except(done))
            {
                var notification = Notification.Create(userId, academicEvent.Id, NotificationType, message, now);
                await notifications.AddAsync(notification, ct);
                created.Add(notification);
            }
        }

        if (created.Count == 0) return 0;
        await uow.SaveChangesAsync(ct);
        foreach (var n in created) realtime.ToUser(n.UserId, RealtimeEvents.Notification, NotificationDto.From(n));
        return created.Count;
    }
}
