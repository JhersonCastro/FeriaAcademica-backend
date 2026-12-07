using Mediator;

namespace FeriaAcademica.Application.Features.Events.Commands.CancelEvent;

public sealed record CancelEventCommand(Guid EventId, string? Reason) : ICommand<Unit>;
