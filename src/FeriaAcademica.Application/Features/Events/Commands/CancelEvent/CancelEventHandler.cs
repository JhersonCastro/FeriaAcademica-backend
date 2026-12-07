using FeriaAcademica.Application.Abstractions;
using FeriaAcademica.Domain.Common;
using FeriaAcademica.Domain.Events;
using Mediator;

namespace FeriaAcademica.Application.Features.Events.Commands.CancelEvent;

internal sealed class CancelEventHandler(IAcademicEventRepository events, IUnitOfWork uow) : ICommandHandler<CancelEventCommand, Unit>
{
    public async ValueTask<Unit> Handle(CancelEventCommand c, CancellationToken ct)
    {
        var academicEvent = await events.GetAsync(c.EventId, ct) ?? throw new DomainException("Event not found.");
        academicEvent.Cancel(c.Reason);
        await uow.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
