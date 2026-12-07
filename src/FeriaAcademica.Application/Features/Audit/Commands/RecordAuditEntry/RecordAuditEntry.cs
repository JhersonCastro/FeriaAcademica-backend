using FeriaAcademica.Application.Abstractions;
using FeriaAcademica.Domain.Audit;
using Mediator;

namespace FeriaAcademica.Application.Features.Audit.Commands.RecordAuditEntry;

public sealed record RecordAuditEntryCommand(Guid? UserId, string Method, string Route, string Resource, Guid? ResourceId, int StatusCode) : ICommand<Unit>;

internal sealed class RecordAuditEntryHandler(IAuditLogRepository logs, IUnitOfWork uow) : ICommandHandler<RecordAuditEntryCommand, Unit>
{
    public async ValueTask<Unit> Handle(RecordAuditEntryCommand c, CancellationToken ct)
    {
        await logs.AddAsync(AuditLog.Create(c.UserId, c.Method, c.Route, c.Resource, c.ResourceId, c.StatusCode, DateTime.UtcNow), ct);
        await uow.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
