using Mediator;

namespace FeriaAcademica.Application.Features.Events.Commands.ArchiveEvent;

public sealed record ArchiveEventCommand(Guid EventId) : ICommand<Unit>;
