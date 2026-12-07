using Mediator;

namespace FeriaAcademica.Application.Features.Users.Commands.SetCoordinator;

public sealed record SetCoordinatorCommand(Guid UserId, bool IsCoordinator) : ICommand<Unit>;
