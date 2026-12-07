using FeriaAcademica.Api;
using FeriaAcademica.Application;
using FeriaAcademica.Domain.Common;
using FeriaAcademica.Infrastructure;
using FeriaAcademica.Infrastructure.Identity;
using FeriaAcademica.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

builder.Services.AddControllers();
builder.Services.AddOpenApi();
// Open sign-up is limited per client address so it cannot be used to create accounts in bulk.
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy(FeriaAcademica.Api.Controllers.AuthController.RegisterRateLimit, ctx => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromHours(1) }));
});
builder.Services.AddApplication();
builder.Services.AddInfrastructure(config);
if (config.GetValue("Reminders:Enabled", true)) builder.Services.AddHostedService<StageReminderService>();

// Cookie-based auth through ASP.NET Core Identity.
builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme)
    .AddIdentityCookies(c => c.ApplicationCookie?.Configure(o =>
    {
        o.Cookie.Name = "feria.auth";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;        // localhost:4200 and the API on another localhost port are same-site
        o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
        o.ExpireTimeSpan = TimeSpan.FromHours(8);
        o.SlidingExpiration = true;
        // API: answer 401/403 instead of redirecting to a login page.
        o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
        o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
    }));

// Global roles: super admin and coordinator; every other role belongs to an event.
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(AppClaims.SuperAdminPolicy, p => p.RequireAuthenticatedUser().RequireClaim(AppClaims.SuperAdmin, "true"))
    .AddPolicy(AppClaims.CoordinatorPolicy, p => p.RequireAuthenticatedUser().RequireClaim(AppClaims.Coordinator, "true"))
    .AddPolicy(AppClaims.StaffPolicy, p => p.RequireAuthenticatedUser().RequireAssertion(c => c.User.HasClaim(AppClaims.SuperAdmin, "true") || c.User.HasClaim(AppClaims.Coordinator, "true")));
// Only the configured frontend may call the API with the session cookie, so production can point it at its HTTPS address.
var frontendOrigin = (config["Frontend:BaseUrl"] ?? "http://localhost:4200").TrimEnd('/');
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(frontendOrigin).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

var app = builder.Build();

// First, so it sees the final status, rule violations included.
app.UseAuditLog();

// Domain rule violations -> 400 ProblemDetails.
app.Use(async (ctx, next) =>
{
    try { await next(); }
    catch (DomainException ex)
    {
        ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
        await ctx.Response.WriteAsJsonAsync(new ProblemDetails { Title = "Business rule violation", Detail = ex.Message, Status = 400 });
    }
});

if (app.Environment.IsDevelopment()) app.MapOpenApi();
else app.UseHsts();

// Development always migrates; elsewhere only when asked (Database:MigrateOnStartup), e.g. the single-VM deployment.
if (app.Environment.IsDevelopment() || config.GetValue<bool>("Database:MigrateOnStartup"))
{
    using var scope = app.Services.CreateScope();
    scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.Migrate();
}

await app.Services.SeedSuperAdminAsync(config);

app.UseHttpsRedirection();
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
await app.RunAsync();

public partial class Program;   // lets the integration tests start the API
