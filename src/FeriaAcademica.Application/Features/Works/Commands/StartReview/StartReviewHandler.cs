using FeriaAcademica.Application.Abstractions;
using FeriaAcademica.Domain.Common;
using FeriaAcademica.Domain.Events;
using FeriaAcademica.Domain.Works;
using Mediator;

namespace FeriaAcademica.Application.Features.Works.Commands.StartReview;

internal sealed class StartReviewHandler(IWorkRepository works, IParticipationRepository participations, IAcademicEventRepository events, IUnitOfWork uow) : ICommandHandler<StartReviewCommand, Unit>
{
    public async ValueTask<Unit> Handle(StartReviewCommand c, CancellationToken ct)
    {
        var work = await works.GetAsync(c.WorkId, ct) ?? throw new DomainException("Work not found.");
        var participation = await participations.GetAsync(work.ParticipationId, ct) ?? throw new DomainException("Participation not found.");
        var academicEvent = await events.GetAsync(participation.EventId, ct) ?? throw new DomainException("Event not found.");
        academicEvent.EnsureAcceptsReviews(DateTime.UtcNow);
        work.StartReview(c.ReviewerId, DateTime.UtcNow);
        await uow.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
