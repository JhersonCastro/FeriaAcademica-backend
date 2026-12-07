using FeriaAcademica.Domain.Events;

namespace FeriaAcademica.Domain.Works;

/// <summary>
/// Who may read the files uploaded to a work: its author, the professor who reviews it, the coordinators and, once the work reached the fair,
/// the jury members of its event.
/// </summary>
public static class WorkFileAccess
{
    public static bool CanRead(Guid userId, Guid authorId, Guid reviewerId, bool isCoordinator, IReadOnlyCollection<EventRole> eventRoles, bool isEvaluable) =>
        isCoordinator || userId == authorId || userId == reviewerId || (isEvaluable && eventRoles.Contains(EventRole.Jury));
}
