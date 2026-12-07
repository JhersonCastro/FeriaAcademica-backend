using FeriaAcademica.Application.Abstractions;
using FeriaAcademica.Domain.Notifications;
using Mediator;

namespace FeriaAcademica.Application.Features.Notifications.Commands.MarkAllNotificationsAsRead;

internal sealed class MarkAllNotificationsAsReadHandler(INotificationRepository notifications, IUnitOfWork uow)
    : ICommandHandler<MarkAllNotificationsAsReadCommand, Unit>
{
    public async ValueTask<Unit> Handle(MarkAllNotificationsAsReadCommand c, CancellationToken ct)
    {
        foreach (var notification in await notifications.ListUnreadAsync(c.UserId, ct)) notification.MarkAsRead(c.UserId);
        await uow.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
