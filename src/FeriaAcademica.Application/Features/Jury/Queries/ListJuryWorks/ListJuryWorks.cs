using FeriaAcademica.Application.Features.Works.Queries.ListAssignedWorks;
using FeriaAcademica.Domain.Common;
using FeriaAcademica.Domain.Events;
using Mediator;

namespace FeriaAcademica.Application.Features.Jury.Queries.ListJuryWorks;

public sealed record ListJuryWorksQuery(Guid EventId, Guid UserId) : IQuery<JuryWorksDto>;

/// <param name="CanScore">True while the evaluation of the fair is open.</param>
public sealed record JuryWorksDto(Guid EventId, bool CanScore, DateTime? EvaluationStart, DateTime? EvaluationEnd, IReadOnlyList<JuryWorkDto> Works);

public sealed record JuryWorkDto(Guid WorkId, string Title, string? Summary, string AuthorName, bool IsOwnWork, bool IsReviewer, int? MyScore, IReadOnlyList<ArtifactDto> Artifacts);

public interface IJuryReadModel { Task<IReadOnlyList<JuryWorkDto>> ListAsync(Guid eventId, Guid juryId, CancellationToken ct); }

internal sealed class ListJuryWorksHandler(IAcademicEventRepository events, IRoleAssignmentRepository roles, IJuryReadModel works)
    : IQueryHandler<ListJuryWorksQuery, JuryWorksDto>
{
    public async ValueTask<JuryWorksDto> Handle(ListJuryWorksQuery q, CancellationToken ct)
    {
        var academicEvent = await events.GetAsync(q.EventId, ct) ?? throw new DomainException("Event not found.");
        if (!(await roles.GetRolesAsync(q.UserId, q.EventId, ct)).Contains(EventRole.Jury))
            throw new DomainException("Only a jury member of the event can score its works.");

        var stage = academicEvent.Stages.FirstOrDefault(s => s.Type == StageType.Evaluation && s.Status != StageStatus.Disabled);
        return new JuryWorksDto(q.EventId, academicEvent.IsEvaluationOpenAt(DateTime.UtcNow), stage?.StartDate, stage?.EndDate,
            await works.ListAsync(q.EventId, q.UserId, ct));
    }
}
