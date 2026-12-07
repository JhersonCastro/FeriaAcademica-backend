using Mediator;

namespace FeriaAcademica.Application.Features.Users.Commands.SetCoordinator;

internal sealed class SetCoordinatorHandler(IUserAccounts accounts) : ICommandHandler<SetCoordinatorCommand, Unit>
{
    public async ValueTask<Unit> Handle(SetCoordinatorCommand c, CancellationToken ct)
    {
        await accounts.SetCoordinatorAsync(c.UserId, c.IsCoordinator, ct);
        return Unit.Value;
    }
}
