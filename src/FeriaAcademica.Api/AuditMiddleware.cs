using FeriaAcademica.Api.Controllers;
using FeriaAcademica.Application.Features.Audit.Commands.RecordAuditEntry;
using Mediator;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace FeriaAcademica.Api;

/// <summary>Records every POST, PUT, PATCH and DELETE that reaches a controller, sign-ins included. It never reads a body or the address.</summary>
internal static class AuditMiddleware
{
    /// <summary>Where the sign-in leaves the user id: on that request there is no session yet.</summary>
    public const string UserIdItem = "audit:userId";

    public static IApplicationBuilder UseAuditLog(this IApplicationBuilder app) => app.Use(async (HttpContext ctx, RequestDelegate next) =>
    {
        var method = ctx.Request.Method;
        if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method))
        {
            await next(ctx);
            return;
        }

        var failed = true;
        try
        {
            await next(ctx);
            failed = false;
        }
        finally
        {
            await RecordAsync(ctx, failed ? StatusCodes.Status500InternalServerError : ctx.Response.StatusCode);
        }
    });

    private static async Task RecordAsync(HttpContext ctx, int status)
    {
        if (ctx.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>() is not { } action) return;
        try
        {
            // A scope of its own: after a rejected request the request's DbContext may hold changes that must not be saved.
            using var scope = ctx.RequestServices.GetRequiredService<IServiceScopeFactory>().CreateScope();
            var userId = ctx.Items[UserIdItem] as Guid? ?? ctx.User.UserIdOrNull();
            await scope.ServiceProvider.GetRequiredService<IMediator>().Send(new RecordAuditEntryCommand(
                userId, ctx.Request.Method, action.AttributeRouteInfo?.Template ?? action.ControllerName, action.ControllerName, ResourceId(ctx), status));
        }
        catch (Exception ex)
        {
            ctx.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(AuditMiddleware)).LogError(ex, "The audit entry could not be saved.");
        }
    }

    // A creation names the new id in Location; otherwise it is the most specific id of the route. Tokens are not ids and are never read.
    private static Guid? ResourceId(HttpContext ctx)
    {
        if (Guid.TryParse(ctx.Response.Headers.Location.ToString().Split('/')[^1], out var created)) return created;
        foreach (var key in (string[])["workId", "id", "eventId"])
            if (Guid.TryParse(ctx.Request.RouteValues.GetValueOrDefault(key)?.ToString(), out var id)) return id;
        return null;
    }
}
