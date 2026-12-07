using FeriaAcademica.Application.Abstractions;
using FeriaAcademica.Domain.Common;
using FeriaAcademica.Domain.Events;
using Mediator;

namespace FeriaAcademica.Application.Features.Events.Commands.RemoveEventRole;

public sealed record RemoveEventRoleCommand(Guid EventId, Guid UserId, string Role) : ICommand<Unit>;

internal sealed class RemoveEventRoleHandler(IRoleAssignmentRepository roles, IUnitOfWork uow) : ICommandHandler<RemoveEventRoleCommand, Unit>
{
    public async ValueTask<Unit> Handle(RemoveEventRoleCommand c, CancellationToken ct)
    {
        if (!Enum.TryParse<EventRole>(c.Role, ignoreCase: true, out var role)) throw new DomainException($"Unknown role '{c.Role}'.");
        var assignment = await roles.GetAsync(c.UserId, c.EventId, role, ct) ?? throw new DomainException("The user does not have that role in this event.");
        assignment.EnsureCanBeRemoved(await roles.IsInUseAsync(assignment, DateTime.UtcNow, ct));

        roles.Remove(assignment);
        await uow.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
