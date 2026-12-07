using Mediator;

namespace FeriaAcademica.Application.Features.Events.Queries.ListEventRoles;

public sealed record EventMemberDto(Guid UserId, string FullName, string Email, string Role);

/// <summary>Null when the event does not exist.</summary>
public sealed record ListEventRolesQuery(Guid EventId) : IQuery<IReadOnlyList<EventMemberDto>?>;

public interface IEventRoleReadModel { Task<IReadOnlyList<EventMemberDto>?> ListAsync(Guid eventId, CancellationToken ct); }

internal sealed class ListEventRolesHandler(IEventRoleReadModel readModel) : IQueryHandler<ListEventRolesQuery, IReadOnlyList<EventMemberDto>?>
{
    public async ValueTask<IReadOnlyList<EventMemberDto>?> Handle(ListEventRolesQuery q, CancellationToken ct) => await readModel.ListAsync(q.EventId, ct);
}
