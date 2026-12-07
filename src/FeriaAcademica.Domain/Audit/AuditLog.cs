using FeriaAcademica.Domain.Common;

namespace FeriaAcademica.Domain.Audit;

/// <summary>One write request to the API. It holds no request bodies, addresses or tokens: only who, what kind of thing and the outcome.</summary>
public sealed class AuditLog : Entity
{
    public DateTime At { get; private set; }
    public Guid? UserId { get; private set; }   // no foreign key: the trail outlives whatever happens to the account
    public string Method { get; private set; } = default!;
    public string Route { get; private set; } = default!;   // the route template, never the address that was called
    public string Resource { get; private set; } = default!;
    public Guid? ResourceId { get; private set; }
    public int StatusCode { get; private set; }

    private AuditLog() { } // EF Core

    public static AuditLog Create(Guid? userId, string method, string route, string resource, Guid? resourceId, int statusCode, DateTime now) =>
        new() { At = now, UserId = userId, Method = method, Route = route, Resource = resource, ResourceId = resourceId, StatusCode = statusCode };
}

public interface IAuditLogRepository { Task AddAsync(AuditLog entry, CancellationToken ct); }
