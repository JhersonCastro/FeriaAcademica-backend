using FeriaAcademica.Application.Features.Audit.Queries.ListAuditLogs;
using FeriaAcademica.Application.Features.Users.Queries.ListUsers;
using FeriaAcademica.Infrastructure.Identity;
using Mediator;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FeriaAcademica.Api.Controllers;

[ApiController, Route("api/audit-logs"), Authorize(Policy = AppClaims.SuperAdminPolicy)]
public class AuditLogsController(IMediator mediator) : ControllerBase
{
    /// <summary>Newest first. <paramref name="resource"/> is Events, Works, Auth and so on; dates are UTC.</summary>
    [HttpGet]
    public async Task<PagedResult<AuditLogDto>> List(Guid? userId, string? resource, string? method, DateTime? from, DateTime? to,
        CancellationToken ct, int page = 1, int pageSize = 20) =>
        await mediator.Send(new ListAuditLogsQuery(new AuditFilter(userId, resource, method, from?.ToUniversalTime(), to?.ToUniversalTime()), page, pageSize), ct);
}
