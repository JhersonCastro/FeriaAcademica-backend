namespace FeriaAcademica.Domain.Events;

/// <summary>Persistence of the roles people hold in events; implemented in Infrastructure.</summary>
public interface IRoleAssignmentRepository
{
    Task<IReadOnlyList<EventRole>> GetRolesAsync(Guid userId, Guid eventId, CancellationToken ct);
    Task AddAsync(RoleAssignment assignment, CancellationToken ct);
    Task<RoleAssignment?> GetAsync(Guid userId, Guid eventId, EventRole role, CancellationToken ct);
    /// <summary>Whether someone depends on this assignment (see <see cref="RoleAssignment.EnsureCanBeRemoved"/>).</summary>
    Task<bool> IsInUseAsync(RoleAssignment assignment, DateTime now, CancellationToken ct);
    void Remove(RoleAssignment assignment);
}
