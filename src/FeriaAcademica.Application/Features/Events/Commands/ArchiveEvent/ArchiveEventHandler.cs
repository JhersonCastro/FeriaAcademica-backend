using FeriaAcademica.Application.Abstractions;
using FeriaAcademica.Domain.Common;
using FeriaAcademica.Domain.Events;
using Mediator;

namespace FeriaAcademica.Application.Features.Events.Commands.ArchiveEvent;

internal sealed class ArchiveEventHandler(IAcademicEventRepository events, IUnitOfWork uow) : ICommandHandler<ArchiveEventCommand, Unit>
{
    public async ValueTask<Unit> Handle(ArchiveEventCommand c, CancellationToken ct)
    {
        var academicEvent = await events.GetAsync(c.EventId, ct) ?? throw new DomainException("Event not found.");
        academicEvent.Archive();
        await uow.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
