using FeriaAcademica.Domain.Audit;
using FeriaAcademica.Application.Features.Notifications.Commands.NotifyClosingStages;
using FeriaAcademica.Application.Features.Jury.Queries.ListJuryWorks;
using FeriaAcademica.Application.Features.Events.Queries.GetEventDashboard;
using FeriaAcademica.Application.Features.Audit.Queries.ListAuditLogs;
using FeriaAcademica.Application.Abstractions;
using FeriaAcademica.Application.Features.Auth;
using FeriaAcademica.Application.Features.Attendance.Queries.GetAttendanceSummary;
using FeriaAcademica.Application.Features.Certificates.Queries.ListMyCertificates;
using FeriaAcademica.Application.Features.Evaluation;
using FeriaAcademica.Application.Features.Events.Queries.GetEventReport;
using FeriaAcademica.Application.Features.Events.Queries.GetEventSummary;
using FeriaAcademica.Application.Features.Events.Queries.GetMyParticipation;
using FeriaAcademica.Application.Features.Events.Queries.ListEventStages;
using FeriaAcademica.Application.Features.Events.Queries.ListEventProfessors;
using FeriaAcademica.Application.Features.Events.Queries.ListEvents;
using FeriaAcademica.Application.Features.Institutions.Queries.ListInstitutions;
using FeriaAcademica.Application.Features.Invitations.Queries.GetInvitation;
using FeriaAcademica.Application.Features.Notifications.Queries.ListMyNotifications;
using FeriaAcademica.Application.Features.Registrations.Queries.GetMyRegistration;
using FeriaAcademica.Application.Features.Registrations.Queries.ListEventRegistrations;
using FeriaAcademica.Application.Features.Users;
using FeriaAcademica.Application.Features.Users.Queries.GetUser;
using FeriaAcademica.Application.Features.Users.Queries.ListUsers;
using FeriaAcademica.Application.Features.Works.Queries.DownloadWorkFile;
using FeriaAcademica.Application.Features.Works.Queries.GetWork;
using FeriaAcademica.Application.Features.Works.Queries.ListAssignedWorks;
using FeriaAcademica.Application.Features.Works.Queries.ListMyWorks;
using FeriaAcademica.Domain.Evaluation;
using FeriaAcademica.Domain.Events;
using FeriaAcademica.Domain.Institutions;
using FeriaAcademica.Domain.Notifications;
using FeriaAcademica.Domain.Registrations;
using FeriaAcademica.Domain.Works;
using FeriaAcademica.Infrastructure.Auth;
using FeriaAcademica.Infrastructure.Email;
using FeriaAcademica.Infrastructure.Identity;
using FeriaAcademica.Infrastructure.Pdf;
using FeriaAcademica.Infrastructure.Persistence;
using FeriaAcademica.Infrastructure.Realtime;
using FeriaAcademica.Infrastructure.Storage;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FeriaAcademica.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection s, IConfiguration config)
    {
        s.AddDbContext<AppDbContext>(o => o.UseNpgsql(config.GetConnectionString("Default")));
        s.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<AppDbContext>());
        s.AddScoped<IAcademicEventRepository, AcademicEventRepository>();
        s.AddScoped<IEventReadModel, EventReadModel>();
        s.AddScoped<IEventSummaryReadModel, EventSummaryReadModel>();
        s.AddScoped<IEventStageReadModel, EventStageReadModel>();
        s.AddScoped<IEventProfessorReadModel, EventProfessorReadModel>();
        s.AddScoped<IInstitutionRepository, InstitutionRepository>();
        s.AddScoped<IInstitutionReadModel, InstitutionReadModel>();
        s.AddScoped<IRoleAssignmentRepository, RoleAssignmentRepository>();
        s.AddScoped<Application.Features.Events.Queries.ListEventRoles.IEventRoleReadModel, EventRoleReadModel>();
        s.AddScoped<IInvitationRepository, InvitationRepository>();
        s.AddScoped<IInvitationReadModel, InvitationReadModel>();
        s.AddScoped<UserReadModel>();
        s.AddScoped<IUserReadModel>(sp => sp.GetRequiredService<UserReadModel>());
        s.AddScoped<IUserListReadModel>(sp => sp.GetRequiredService<UserReadModel>());
        s.AddScoped<IRegistrationRepository, RegistrationRepository>();
        s.AddScoped<IRegistrationReadModel, RegistrationReadModel>();
        s.AddScoped<IAttendanceRepository, AttendanceRepository>();
        s.AddScoped<IAttendanceReadModel, AttendanceReadModel>();
        s.AddScoped<IEventRegistrationReadModel, EventRegistrationReadModel>();
        s.AddScoped<IWorkRepository, WorkRepository>();
        s.AddScoped<IWorkReadModel, WorkReadModel>();
        s.AddScoped<IMyWorkReadModel, MyWorkReadModel>();
        s.AddScoped<IAssignedWorkReadModel, AssignedWorkReadModel>();
        s.AddScoped<IWorkFileReadModel, WorkFileReadModel>();
        s.AddScoped<IParticipationRepository, ParticipationRepository>();
        s.AddScoped<IParticipationReadModel, ParticipationReadModel>();
        s.AddSingleton<IFileStorage, LocalFileStorage>();
        s.AddScoped<INotificationRepository, NotificationRepository>();
        s.AddScoped<INotificationReadModel, NotificationReadModel>();
        s.AddScoped<IEventReportRepository, EventReportRepository>();
        s.AddScoped<ICertificateTemplateRepository, CertificateTemplateRepository>();
        s.AddScoped<IEventReportReadModel, EventReportReadModel>();
        s.AddScoped<ICertificateRepository, CertificateRepository>();
        s.AddScoped<ICertificateReadModel, CertificateReadModel>();
        s.AddScoped<IEvaluationRepository, EvaluationRepository>();
        s.AddScoped<IEvaluationReadModel, EvaluationReadModel>();
        s.AddSingleton<IPdfRenderer, PdfRenderer>();
        s.AddScoped<IJuryScoreRepository, JuryScoreRepository>();
        s.AddScoped<IJuryReadModel, JuryReadModel>();
        s.AddScoped<IDashboardReadModel, DashboardReadModel>();
        s.AddScoped<IAuditLogRepository, AuditLogRepository>();
        s.AddScoped<IAuditReadModel, AuditReadModel>();
        s.AddScoped<IStageReminderReadModel, StageReminderReadModel>();

        s.AddIdentityCore<ApplicationUser>(o =>
            {
                o.User.RequireUniqueEmail = true;
                o.Password.RequiredLength = 8;
                o.Lockout.MaxFailedAccessAttempts = 5;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddSignInManager()
            .AddClaimsPrincipalFactory<AppClaimsPrincipalFactory>()
            .AddDefaultTokenProviders();

        // Password links (set password, recovery) expire after a day.
        s.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromHours(24));
        // The cookie is re-checked against the security stamp every minute, so a deactivated user loses open sessions quickly.
        s.TryAddScoped<ISecurityStampValidator, SecurityStampValidator<ApplicationUser>>();
        s.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));

        // Real time (SSE): one in-memory hub for the whole process; see RealtimeHub for the single-instance limit.
        s.AddSingleton<RealtimeHub>();
        s.AddSingleton<IRealtimePublisher>(sp => sp.GetRequiredService<RealtimeHub>());

        s.AddScoped<IAuthService, AuthService>();
        s.AddScoped<IUserAccounts, UserAccounts>();
        s.AddScoped<IAccountEmails, AccountEmails>();
        return s;
    }
}
