using Mediator;

namespace FeriaAcademica.Application.Features.Notifications.Commands.MarkAllNotificationsAsRead;

public sealed record MarkAllNotificationsAsReadCommand(Guid UserId) : ICommand<Unit>;
