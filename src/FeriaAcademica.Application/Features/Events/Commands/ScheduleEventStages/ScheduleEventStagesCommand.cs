using FeriaAcademica.Domain.Events;
using Mediator;

namespace FeriaAcademica.Application.Features.Events.Commands.ScheduleEventStages;

public sealed record StageChange(StageType Type, DateTime StartDate, DateTime EndDate);

/// <summary>Schedules several stages together; the timeline rules are checked once all of them are applied.</summary>
public sealed record ScheduleEventStagesCommand(Guid EventId, IReadOnlyList<StageChange> Stages) : ICommand<Unit>;
