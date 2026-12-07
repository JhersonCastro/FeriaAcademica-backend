using FeriaAcademica.Application.Features.Users.Queries.ListUsers;
using FeriaAcademica.Domain.Common;
using Mediator;

namespace FeriaAcademica.Application.Features.Audit.Queries.ListAuditLogs;

public sealed record AuditFilter(Guid? UserId, string? Resource, string? Method, DateTime? From, DateTime? To);

public sealed record ListAuditLogsQuery(AuditFilter Filter, int Page = 1, int PageSize = 20) : IQuery<PagedResult<AuditLogDto>>;

public sealed record AuditLogDto(Guid Id, DateTime At, Guid? UserId, string? UserName, string Method, string Route, string Resource, Guid? ResourceId, int StatusCode);

public interface IAuditReadModel { Task<PagedResult<AuditLogDto>> ListAsync(AuditFilter filter, int page, int pageSize, CancellationToken ct); }

internal sealed class ListAuditLogsHandler(IAuditReadModel logs) : IQueryHandler<ListAuditLogsQuery, PagedResult<AuditLogDto>>
{
    public async ValueTask<PagedResult<AuditLogDto>> Handle(ListAuditLogsQuery q, CancellationToken ct)
    {
        if (q.Page < 1) throw new DomainException("Page must be at least 1.");
        if (q.PageSize is < 1 or > 100) throw new DomainException("Page size must be between 1 and 100.");
        return await logs.ListAsync(q.Filter, q.Page, q.PageSize, ct);
    }
}
