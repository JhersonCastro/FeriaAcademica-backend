using FeriaAcademica.Application.Abstractions;
using FeriaAcademica.Domain.Common;
using FeriaAcademica.Domain.Evaluation;
using FeriaAcademica.Domain.Events;
using FeriaAcademica.Domain.Works;
using Mediator;

namespace FeriaAcademica.Application.Features.Jury.Commands.ScoreWork;

public sealed record ScoreWorkCommand(Guid EventId, Guid WorkId, Guid UserId, int? Score) : ICommand<Unit>;

internal sealed class ScoreWorkHandler(IAcademicEventRepository events, IWorkRepository works, IParticipationRepository participations,
    IRoleAssignmentRepository roles, IJuryScoreRepository scores, IUnitOfWork uow) : ICommandHandler<ScoreWorkCommand, Unit>
{
    public async ValueTask<Unit> Handle(ScoreWorkCommand c, CancellationToken ct)
    {
        var score = c.Score ?? throw new DomainException("The score is required.");
        var academicEvent = await events.GetAsync(c.EventId, ct) ?? throw new DomainException("Event not found.");
        var work = await works.GetAsync(c.WorkId, ct) ?? throw new DomainException("Work not found.");
        var author = await participations.GetAsync(work.ParticipationId, ct);
        if (author is null || author.EventId != c.EventId) throw new DomainException("Work not found.");

        var now = DateTime.UtcNow;
        JuryScore.EnsureCanScore(academicEvent, await roles.GetRolesAsync(c.UserId, c.EventId, ct), work, author.UserId == c.UserId, work.ProfessorId == c.UserId, now);

        if (await scores.GetAsync(c.WorkId, c.UserId, ct) is { } existing) existing.Change(score, now);
        else await scores.AddAsync(JuryScore.Create(c.WorkId, c.UserId, score, now), ct);
        await uow.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
