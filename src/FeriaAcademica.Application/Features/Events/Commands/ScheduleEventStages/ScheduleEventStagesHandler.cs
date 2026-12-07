using FeriaAcademica.Application.Abstractions;
using FeriaAcademica.Domain.Common;
using FeriaAcademica.Domain.Events;
using Mediator;

namespace FeriaAcademica.Application.Features.Events.Commands.ScheduleEventStages;

internal sealed class ScheduleEventStagesHandler(IAcademicEventRepository events, IUnitOfWork uow) : ICommandHandler<ScheduleEventStagesCommand, Unit>
{
    public async ValueTask<Unit> Handle(ScheduleEventStagesCommand c, CancellationToken ct)
    {
        if (c.Stages is not { Count: > 0 }) throw new DomainException("Send at least one stage.");
        var academicEvent = await events.GetAsync(c.EventId, ct) ?? throw new DomainException("Event not found.");
        academicEvent.ScheduleStages(c.Stages.Select(s => (s.Type, s.StartDate.ToUniversalTime(), s.EndDate.ToUniversalTime())).ToList());
        await uow.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
