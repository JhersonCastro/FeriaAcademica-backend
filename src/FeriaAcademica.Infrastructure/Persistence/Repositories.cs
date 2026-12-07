using FeriaAcademica.Application.Features.Events.Queries.ListEventRoles;
using FeriaAcademica.Domain.Users;
using FeriaAcademica.Domain.Audit;
using FeriaAcademica.Application.Features.Notifications.Commands.NotifyClosingStages;
using FeriaAcademica.Application.Features.Jury.Queries.ListJuryWorks;
using FeriaAcademica.Application.Features.Events.Queries.GetEventDashboard;
using FeriaAcademica.Application.Features.Audit.Queries.ListAuditLogs;
using FeriaAcademica.Application.Features.Attendance.Queries.GetAttendanceSummary;
using FeriaAcademica.Application.Features.Certificates.Queries.ListMyCertificates;
using FeriaAcademica.Application.Features.Events.Queries.GetEventReport;
using FeriaAcademica.Application.Features.Events.Queries.GetEventSummary;
using FeriaAcademica.Application.Features.Events.Queries.GetMyParticipation;
using FeriaAcademica.Application.Features.Events.Queries.ListEventProfessors;
using FeriaAcademica.Application.Features.Events.Queries.ListEvents;
using FeriaAcademica.Application.Features.Events.Queries.ListEventStages;
using FeriaAcademica.Application.Features.Institutions.Queries.ListInstitutions;
using FeriaAcademica.Application.Features.Invitations.Queries.GetInvitation;
using FeriaAcademica.Application.Features.Notifications.Queries.ListMyNotifications;
using FeriaAcademica.Application.Features.Registrations;
using FeriaAcademica.Application.Features.Registrations.Queries.GetMyRegistration;
using FeriaAcademica.Application.Features.Registrations.Queries.ListEventRegistrations;
using FeriaAcademica.Application.Features.Users.Queries.GetUser;
using FeriaAcademica.Application.Features.Users.Queries.ListUsers;
using FeriaAcademica.Application.Features.Works.Queries.DownloadWorkFile;
using FeriaAcademica.Application.Features.Works.Queries.GetWork;
using FeriaAcademica.Application.Features.Works.Queries.ListAssignedWorks;
using FeriaAcademica.Application.Features.Works.Queries.ListMyWorks;
using FeriaAcademica.Application.Features.Evaluation;
using FeriaAcademica.Domain.Evaluation;
using FeriaAcademica.Domain.Events;
using FeriaAcademica.Domain.Institutions;
using FeriaAcademica.Domain.Notifications;
using FeriaAcademica.Domain.Registrations;
using FeriaAcademica.Domain.Works;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FeriaAcademica.Infrastructure.Persistence;

internal sealed class AcademicEventRepository(AppDbContext db) : IAcademicEventRepository
{
    public Task<AcademicEvent?> GetAsync(Guid id, CancellationToken ct) => db.Events.Include(e => e.Stages).FirstOrDefaultAsync(e => e.Id == id, ct);

    public Task<AcademicEvent?> GetByParticipationAsync(Guid participationId, CancellationToken ct) =>
        db.Events.Include(e => e.Stages)
            .FirstOrDefaultAsync(e => db.Participations.Any(p => p.Id == participationId && p.EventId == e.Id), ct);

    public async Task AddAsync(AcademicEvent academicEvent, CancellationToken ct) => await db.Events.AddAsync(academicEvent, ct);
}

internal sealed class EventReadModel(AppDbContext db) : IEventReadModel
{
    public async Task<IReadOnlyList<EventDto>> ListAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var rows = await db.Events.AsNoTracking()
            .Select(e => new
            {
                e.Id, e.InstitutionId, e.Name, e.Status, e.Capacity,
                e.CancellationReason,
                // The dates of the fair are those of its Event stage; without one, the earliest start and the latest end among the stages that are not removed.
                EventStart = db.EventStages.Where(s => s.EventId == e.Id && s.Type == StageType.Event && s.Status != StageStatus.Disabled).Select(s => s.StartDate).FirstOrDefault(),
                EventEnd = db.EventStages.Where(s => s.EventId == e.Id && s.Type == StageType.Event && s.Status != StageStatus.Disabled).Select(s => s.EndDate).FirstOrDefault(),
                FirstStart = db.EventStages.Where(s => s.EventId == e.Id && s.Status != StageStatus.Disabled).Min(s => s.StartDate),
                LastEnd = db.EventStages.Where(s => s.EventId == e.Id && s.Status != StageStatus.Disabled).Max(s => s.EndDate),
                SubmissionOpensAt = db.EventStages
                    .Where(s => s.EventId == e.Id && s.Type == StageType.Reception && s.Status != StageStatus.Disabled)
                    .Select(s => s.StartDate).FirstOrDefault(),
                Registered = db.Registrations.Count(r => r.EventId == e.Id && r.Status == RegistrationStatus.Registered),
                SubmissionDeadline = db.EventStages
                    .Where(s => s.EventId == e.Id && s.Type == StageType.Reception && s.Status != StageStatus.Disabled)
                    .Select(s => s.EndDate).FirstOrDefault(),
            })
            .ToListAsync(ct);

        return rows.Select(e => new { Row = e, StartDate = e.EventStart ?? e.FirstStart, EndDate = e.EventEnd ?? e.LastEnd })
            .OrderBy(e => e.StartDate).ThenBy(e => e.Row.Name)
            .Select(x => new EventDto(x.Row.Id, x.Row.InstitutionId, x.Row.Name, AcademicEvent.EffectiveStatus(x.Row.Status, x.Row.EventStart, x.Row.EventEnd, now).ToString(),
                x.StartDate, x.EndDate, x.Row.Capacity, x.Row.Registered,
                x.Row.Capacity == null ? null : Math.Max(0, x.Row.Capacity.Value - x.Row.Registered), x.Row.SubmissionDeadline, x.Row.SubmissionOpensAt, x.Row.CancellationReason))
            .ToList();
    }
}

internal sealed class InstitutionRepository(AppDbContext db) : IInstitutionRepository
{
    public Task<Institution?> GetAsync(Guid id, CancellationToken ct) => db.Institutions.FirstOrDefaultAsync(i => i.Id == id, ct);

    public async Task AddAsync(Institution institution, CancellationToken ct) => await db.Institutions.AddAsync(institution, ct);

    public Task<bool> NameExistsAsync(string name, Guid? exceptId, CancellationToken ct)
    {
        var lower = name.ToLower();
        return db.Institutions.AnyAsync(i => i.Name.ToLower() == lower && i.Id != exceptId, ct);
    }
}

internal sealed class InstitutionReadModel(AppDbContext db) : IInstitutionReadModel
{
    public async Task<IReadOnlyList<InstitutionDto>> ListAsync(CancellationToken ct) =>
        await db.Institutions.AsNoTracking().OrderBy(i => i.Name)
            .Select(i => new InstitutionDto(i.Id, i.Name, i.Acronym, i.IsActive, db.Events.Count(e => e.InstitutionId == i.Id)))
            .ToListAsync(ct);
}

internal sealed class RoleAssignmentRepository(AppDbContext db) : IRoleAssignmentRepository
{
    public async Task<IReadOnlyList<EventRole>> GetRolesAsync(Guid userId, Guid eventId, CancellationToken ct) =>
        await db.RoleAssignments.Where(r => r.UserId == userId && r.EventId == eventId).Select(r => r.Role).ToListAsync(ct);

    public async Task AddAsync(RoleAssignment assignment, CancellationToken ct) => await db.RoleAssignments.AddAsync(assignment, ct);

    public Task<RoleAssignment?> GetAsync(Guid userId, Guid eventId, EventRole role, CancellationToken ct) =>
        db.RoleAssignments.FirstOrDefaultAsync(r => r.UserId == userId && r.EventId == eventId && r.Role == role, ct);

    public async Task<bool> IsInUseAsync(RoleAssignment a, DateTime now, CancellationToken ct)
    {
        var participations = db.Participations.Where(p => p.EventId == a.EventId);
        if (a.Role == EventRole.Jury)
            return await db.JuryScores.AnyAsync(s => s.JuryId == a.UserId && db.Works.Any(w => w.Id == s.WorkId && participations.Any(p => p.Id == w.ParticipationId)), ct);

        // A pending invitation counts too: accepting it makes this teacher the student's reviewer.
        return await db.Works.AnyAsync(w => w.ProfessorId == a.UserId && participations.Any(p => p.Id == w.ParticipationId), ct)
            || await db.Invitations.AnyAsync(i => i.EventId == a.EventId && i.SenderId == a.UserId && i.Role == EventRole.Participant
                && (i.Status == InvitationStatus.Accepted || (i.Status == InvitationStatus.Pending && i.ExpiresAt > now)), ct);
    }

    public void Remove(RoleAssignment assignment) => db.RoleAssignments.Remove(assignment);
}

internal sealed class InvitationRepository(AppDbContext db) : IInvitationRepository
{
    public Task<Invitation?> GetAsync(Guid id, CancellationToken ct) => db.Invitations.FirstOrDefaultAsync(i => i.Id == id, ct);
    public Task<Invitation?> GetByTokenAsync(string token, CancellationToken ct) => db.Invitations.FirstOrDefaultAsync(i => i.Token == token, ct);
    public async Task AddAsync(Invitation invitation, CancellationToken ct) => await db.Invitations.AddAsync(invitation, ct);
}

internal sealed class InvitationReadModel(AppDbContext db) : IInvitationReadModel
{
    public async Task<InvitationDto?> GetByTokenAsync(string token, DateTime now, CancellationToken ct)
    {
        var i = await db.Invitations.AsNoTracking().Where(x => x.Token == token)
            .Join(db.Events, x => x.EventId, e => e.Id, (x, e) => new
            {
                x.EventId, EventName = e.Name, x.Email, x.Role, x.Status, x.ExpiresAt,
                HasAccount = db.Users.Any(u => u.NormalizedEmail == x.Email.ToUpper()),
            })
            .FirstOrDefaultAsync(ct);
        if (i is null) return null;

        var status = i.Status == InvitationStatus.Pending && now >= i.ExpiresAt ? InvitationStatus.Expired : i.Status;
        return new InvitationDto(i.EventId, i.EventName, i.Email, i.Role.ToString(), status.ToString(), i.ExpiresAt, i.HasAccount);
    }
}

internal sealed class UserReadModel(AppDbContext db) : IUserReadModel, IUserListReadModel
{
    public async Task<UserDto?> GetAsync(Guid id, CancellationToken ct)
    {
        var u = await db.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (u is null) return null;

        var roles = await db.RoleAssignments.AsNoTracking().Where(r => r.UserId == id)
            .Join(db.Events, r => r.EventId, e => e.Id, (r, e) => new { r.EventId, e.Name, r.Role })
            .OrderBy(x => x.Name)
            .ToListAsync(ct);

        return new UserDto(u.Id, u.Email!, u.FullName, u.PhoneNumber, u.BirthDate, u.GuardianName, u.GuardianEmail, u.IsSuperAdmin, u.IsCoordinator,
            u.Status.ToString(), u.CreatedAt, roles.Select(r => new EventRoleDto(r.EventId, r.Name, r.Role.ToString())).ToList());
    }

    public async Task<PagedResult<UserSummaryDto>> ListAsync(UserFilter filter, int page, int pageSize, CancellationToken ct)
    {
        var query = db.Users.AsNoTracking();
        if (filter.Search is { } search)
        {
            var pattern = "%" + search.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_") + "%";
            query = query.Where(u => EF.Functions.ILike(u.FullName, pattern) || EF.Functions.ILike(u.Email!, pattern));
        }
        if (filter.SuperAdminsOnly) query = query.Where(u => u.IsSuperAdmin);
        if (filter.Role == EventRole.Coordinator) query = query.Where(u => u.IsCoordinator);
        else if (filter.Role is { } role) query = query.Where(u => db.RoleAssignments.Any(r => r.UserId == u.Id && r.Role == role));
        if (filter.Status is { } status) query = query.Where(u => u.Status == status);

        var total = await query.CountAsync(ct);
        var rows = await query.OrderBy(u => u.FullName).ThenBy(u => u.Email)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(u => new { u.Id, u.Email, u.FullName, u.IsSuperAdmin, u.IsCoordinator, u.Status })
            .ToListAsync(ct);

        // Roles of the users on this page only, in one query (no correlated subquery per row).
        var ids = rows.Select(u => u.Id).ToList();
        var roles = (await db.RoleAssignments.AsNoTracking().Where(r => ids.Contains(r.UserId)).Select(r => new { r.UserId, r.Role }).Distinct().ToListAsync(ct))
            .ToLookup(r => r.UserId, r => r.Role.ToString());

        var items = rows.Select(u => new UserSummaryDto(u.Id, u.Email!, u.FullName, u.IsSuperAdmin, u.IsCoordinator, u.Status.ToString(), roles[u.Id].Order().ToList())).ToList();
        return new PagedResult<UserSummaryDto>(items, page, pageSize, total);
    }
}

internal sealed class RegistrationRepository(AppDbContext db) : IRegistrationRepository
{
    public Task<Registration?> GetAsync(Guid eventId, Guid userId, CancellationToken ct) =>
        db.Registrations.FirstOrDefaultAsync(r => r.EventId == eventId && r.UserId == userId, ct);

    // The QR token has a unique index, so this is a single index lookup: the scan answers well under the 2 seconds the backlog asks for.
    public Task<Registration?> GetByQrTokenAsync(string qrToken, CancellationToken ct) =>
        db.Registrations.FirstOrDefaultAsync(r => r.QrToken == qrToken, ct);

    public Task<int> CountActiveAsync(Guid eventId, CancellationToken ct) =>
        db.Registrations.CountAsync(r => r.EventId == eventId && r.Status == RegistrationStatus.Registered, ct);

    public async Task AddAsync(Registration registration, CancellationToken ct) => await db.Registrations.AddAsync(registration, ct);
}

internal sealed class AttendanceRepository(AppDbContext db) : IAttendanceRepository
{
    public Task<Attendance?> GetByRegistrationAsync(Guid registrationId, CancellationToken ct) =>
        db.Attendances.AsNoTracking().FirstOrDefaultAsync(a => a.RegistrationId == registrationId, ct);

    public async Task<bool> TryAddAsync(Attendance attendance, CancellationToken ct)
    {
        await db.Attendances.AddAsync(attendance, ct);
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // The unique index on RegistrationId let another scan win the race.
            db.Entry(attendance).State = EntityState.Detached;
            return false;
        }
    }
}

internal sealed class RegistrationReadModel(AppDbContext db) : IRegistrationReadModel
{
    public async Task<RegistrationDto?> GetAsync(Guid eventId, Guid userId, CancellationToken ct)
    {
        var r = await db.Registrations.AsNoTracking().Where(x => x.EventId == eventId && x.UserId == userId)
            .Select(x => new
            {
                x.Id, x.EventId, x.QrToken, x.Status,
                User = db.Users.Where(u => u.Id == x.UserId).Select(u => new { u.FullName, u.Email }).First(),
                EnteredAt = db.Attendances.Where(a => a.RegistrationId == x.Id).Select(a => (DateTime?)a.At).FirstOrDefault(),
            })
            .FirstOrDefaultAsync(ct);
        return r is null ? null : new RegistrationDto(r.Id, r.EventId, r.QrToken, r.Status.ToString(), r.EnteredAt, r.User.FullName, r.User.Email!);
    }
}

internal sealed class EventRegistrationReadModel(AppDbContext db) : IEventRegistrationReadModel
{
    public async Task<IReadOnlyList<EventRegistrationDto>> ListAsync(Guid eventId, CancellationToken ct)
    {
        var rows = await (
                from r in db.Registrations.AsNoTracking()
                join u in db.Users on r.UserId equals u.Id
                where r.EventId == eventId
                select new
                {
                    r.Id, r.UserId, u.FullName, u.Email, r.Status,
                    EnteredAt = db.Attendances.Where(a => a.RegistrationId == r.Id).Select(a => (DateTime?)a.At).FirstOrDefault(),
                })
            .ToListAsync(ct);

        return rows.OrderBy(r => r.FullName).ThenBy(r => r.Email)
            .Select(r => new EventRegistrationDto(r.Id, r.UserId, r.FullName, r.Email!, r.Status.ToString(), r.EnteredAt))
            .ToList();
    }
}

internal sealed class AttendanceReadModel(AppDbContext db) : IAttendanceReadModel
{
    public async Task<AttendanceSummaryDto> GetSummaryAsync(Guid eventId, CancellationToken ct)
    {
        var active = db.Registrations.AsNoTracking().Where(r => r.EventId == eventId && r.Status == RegistrationStatus.Registered);
        var registered = await active.CountAsync(ct);
        var entries = db.Attendances.AsNoTracking().Where(a => active.Any(r => r.Id == a.RegistrationId));
        var entered = await entries.CountAsync(ct);
        var last = await entries.MaxAsync(a => (DateTime?)a.At, ct);
        return new AttendanceSummaryDto(eventId, registered, entered, registered - entered, last);
    }
}

internal sealed class WorkRepository(AppDbContext db) : IWorkRepository
{
    public Task<Work?> GetAsync(Guid id, CancellationToken ct) =>
        db.Works.Include(w => w.Artifacts).Include(w => w.ReviewQueue).FirstOrDefaultAsync(w => w.Id == id, ct);

    public Task<Work?> GetWithFinalVersionAsync(Guid eventId, Guid userId, CancellationToken ct) =>
        db.Works.Include(w => w.Artifacts)
            .Where(w => w.Artifacts.Any(a => a.IsFinal) && db.Participations.Any(p => p.Id == w.ParticipationId && p.EventId == eventId && p.UserId == userId))
            .OrderBy(w => w.Title)
            .FirstOrDefaultAsync(ct);

    public async Task AddAsync(Work work, CancellationToken ct) => await db.Works.AddAsync(work, ct);
}

/// <summary>Where each submitted work stands in its professor's queue: 1 is the oldest one waiting, by the date the current attempt was queued.</summary>
internal static class QueuePositions
{
    public static async Task<Dictionary<Guid, int>> ListAsync(AppDbContext db, IReadOnlyCollection<Guid> professorIds, CancellationToken ct)
    {
        var queued = await db.Works.AsNoTracking()
            .Where(w => w.Status == WorkStatus.Submitted && professorIds.Contains(w.ProfessorId))
            .Select(w => new { w.Id, w.ProfessorId, EnqueuedAt = w.ReviewQueue.Where(q => q.Attempt == w.CurrentAttempt).Select(q => (DateTime?)q.EnqueuedAt).FirstOrDefault() })
            .ToListAsync(ct);
        return queued.GroupBy(x => x.ProfessorId)
            .SelectMany(g => g.OrderBy(x => x.EnqueuedAt).ThenBy(x => x.Id).Select((x, i) => (x.Id, Position: i + 1)))
            .ToDictionary(x => x.Id, x => x.Position);
    }
}

internal sealed class WorkReadModel(AppDbContext db) : IWorkReadModel
{
    public async Task<WorkDto?> GetAsync(Guid id, Guid authorId, CancellationToken ct)
    {
        var w = await (
                from x in db.Works.AsNoTracking()
                join p in db.Participations on x.ParticipationId equals p.Id
                join e in db.Events on p.EventId equals e.Id
                where x.Id == id && p.UserId == authorId
                select new
                {
                    x.Id, x.ParticipationId, EventId = e.Id, EventName = e.Name, x.ProfessorId, x.Title, x.Summary, x.Status, x.CurrentAttempt,
                    x.RejectionCount, x.MaxRejections, x.SubmittedAt,
                    SubmissionDeadline = db.EventStages
                        .Where(s => s.EventId == e.Id && s.Type == StageType.Reception && s.Status != StageStatus.Disabled)
                        .Select(s => s.EndDate).FirstOrDefault(),
                    x.Closure, x.ClosureReason, x.ClosedAt,
                    EventStatus = e.Status,
                    EventStart = db.EventStages.Where(s => s.EventId == e.Id && s.Type == StageType.Event && s.Status != StageStatus.Disabled).Select(s => s.StartDate).FirstOrDefault(),
                    EventEnd = db.EventStages.Where(s => s.EventId == e.Id && s.Type == StageType.Event && s.Status != StageStatus.Disabled).Select(s => s.EndDate).FirstOrDefault(),
                    Artifacts = x.Artifacts.OrderBy(a => a.Attempt).ThenBy(a => a.Type).ThenBy(a => a.Version)
                        .Select(a => new { a.Id, a.Type, a.Version, a.Attempt, a.FileUrl, a.LinkUrl, a.UploadedAt, a.IsFinal, a.FileName, a.SizeBytes }).ToList(),
                    Reviews = x.ReviewQueue.Where(q => q.Result != null).OrderBy(q => q.Attempt)
                        .Select(q => new { q.Attempt, q.Result, q.Observations, q.ResolvedAt }).ToList(),
                })
            .FirstOrDefaultAsync(ct);

        return w is null ? null : new WorkDto(w.Id, w.ParticipationId, w.EventId, w.EventName, w.ProfessorId, w.Title, w.Summary, w.Status.ToString(),
            w.CurrentAttempt, w.RejectionCount, w.MaxRejections, w.SubmittedAt, w.SubmissionDeadline, w.Closure?.ToString(), w.ClosureReason, w.ClosedAt,
            w.Artifacts.Select(a => new WorkArtifactDto(a.Id, a.Type.ToString(), a.Version, a.Attempt, a.FileUrl, a.LinkUrl, a.UploadedAt, a.IsFinal, a.FileName, a.SizeBytes)).ToList(),
            w.Reviews.Select(r => new WorkReviewDto(r.Attempt, r.Result!.Value.ToString(), r.Observations, r.ResolvedAt)).ToList(),
            AcademicEvent.EffectiveStatus(w.EventStatus, w.EventStart, w.EventEnd, DateTime.UtcNow).ToString(),
            (await QueuePositions.ListAsync(db, [w.ProfessorId], ct)).GetValueOrDefault(w.Id) is var position and > 0 ? position : null);
    }
}

internal sealed class MyWorkReadModel(AppDbContext db) : IMyWorkReadModel
{
    public async Task<IReadOnlyList<MyWorkDto>> ListAsync(Guid authorId, CancellationToken ct)
    {
        var rows = await (
                from w in db.Works.AsNoTracking()
                join p in db.Participations on w.ParticipationId equals p.Id
                join e in db.Events on p.EventId equals e.Id
                where p.UserId == authorId
                select new
                {
                    w.Id, w.ProfessorId, EventId = e.Id, EventName = e.Name, w.Title, w.Status, w.CurrentAttempt, w.RejectionCount, w.MaxRejections, w.SubmittedAt,
                    SubmissionDeadline = db.EventStages
                        .Where(s => s.EventId == e.Id && s.Type == StageType.Reception && s.Status != StageStatus.Disabled)
                        .Select(s => s.EndDate).FirstOrDefault(),
                    LastReview = w.ReviewQueue.Where(q => q.Result != null).OrderByDescending(q => q.Attempt)
                        .Select(q => new { q.Result, q.Observations }).FirstOrDefault(),
                })
            .ToListAsync(ct);

        var positions = await QueuePositions.ListAsync(db, rows.Where(r => r.Status == WorkStatus.Submitted).Select(r => r.ProfessorId).Distinct().ToList(), ct);
        return rows.OrderBy(r => r.EventName).ThenBy(r => r.Title)
            .Select(r => new MyWorkDto(r.Id, r.EventId, r.EventName, r.Title, r.Status.ToString(), r.CurrentAttempt, r.RejectionCount, r.MaxRejections,
                r.SubmittedAt, r.SubmissionDeadline, r.LastReview?.Result?.ToString(), r.LastReview?.Observations,
                positions.TryGetValue(r.Id, out var position) ? position : null))
            .ToList();
    }
}

internal sealed class AssignedWorkReadModel(AppDbContext db) : IAssignedWorkReadModel
{
    private static readonly WorkStatus[] Pending = [WorkStatus.Submitted, WorkStatus.InReview];
    private static readonly WorkStatus[] Approved = [WorkStatus.Admitted, WorkStatus.Evaluated];

    // Oldest in the queue first.
    public async Task<IReadOnlyList<AssignedWorkDto>> ListAsync(Guid reviewerId, CancellationToken ct) =>
        (await QueryAsync(reviewerId, Pending, ct)).OrderBy(r => r.Work.EnqueuedAt).Select(r => r.Work).ToList();

    // Most recently decided first; a work with no recorded decision falls back to its submission date.
    public async Task<IReadOnlyList<AssignedWorkDto>> ListApprovedAsync(Guid reviewerId, CancellationToken ct) =>
        (await QueryAsync(reviewerId, Approved, ct)).OrderByDescending(r => r.DecidedAt ?? r.SubmittedAt).Select(r => r.Work).ToList();

    private async Task<List<(AssignedWorkDto Work, DateTime? DecidedAt, DateTime? SubmittedAt)>> QueryAsync(Guid reviewerId, WorkStatus[] statuses, CancellationToken ct)
    {
        var rows = await (
                from w in db.Works.AsNoTracking()
                join p in db.Participations on w.ParticipationId equals p.Id
                join e in db.Events on p.EventId equals e.Id
                where w.ProfessorId == reviewerId && statuses.Contains(w.Status)
                select new
                {
                    w.Id, EventId = e.Id, EventName = e.Name, EventStatus = e.Status, w.Title, w.Summary, w.Status, w.CurrentAttempt, w.RejectionCount, w.MaxRejections, w.SubmittedAt,
                    EnqueuedAt = w.ReviewQueue.Where(q => q.Attempt == w.CurrentAttempt).Select(q => (DateTime?)q.EnqueuedAt).FirstOrDefault(),
                    DecidedAt = w.ReviewQueue.Where(q => q.ResolvedAt != null).OrderByDescending(q => q.Attempt).Select(q => q.ResolvedAt).FirstOrDefault(),
                    Artifacts = w.Artifacts.Select(a => new ArtifactDto(a.Id, a.Type.ToString(), a.Version, a.Attempt, a.FileUrl, a.LinkUrl, a.UploadedAt, a.FileName, a.SizeBytes, a.IsFinal)).ToList(),
                })
            .ToListAsync(ct);

        var now = DateTime.UtcNow;
        var eventIds = rows.Select(r => r.EventId).Distinct().ToList();
        var stages = await db.EventStages.AsNoTracking()
            .Where(s => eventIds.Contains(s.EventId) && (s.Type == StageType.Reception || s.Type == StageType.Event) && s.Status != StageStatus.Disabled)
            .ToListAsync(ct);
        var positions = await QueuePositions.ListAsync(db, [reviewerId], ct);
        return rows.Select(r =>
        {
            var deadline = stages.FirstOrDefault(s => s.EventId == r.EventId && s.Type == StageType.Reception)?.EndDate;
            var eventStage = stages.FirstOrDefault(s => s.EventId == r.EventId && s.Type == StageType.Event);
            var status = AcademicEvent.EffectiveStatus(r.EventStatus, eventStage?.StartDate, eventStage?.EndDate, now);
            return (
                new AssignedWorkDto(r.Id, r.EventId, r.EventName, r.Title, r.Summary, r.Status.ToString(),
                    r.CurrentAttempt, r.RejectionCount, r.MaxRejections, r.EnqueuedAt,
                    Work.CanSendBack(now, deadline, status is EventStatus.Published or EventStatus.InProgress),
                    r.Artifacts.Where(a => a.Attempt == r.CurrentAttempt || a.IsFinal).OrderBy(a => a.Type).ThenBy(a => a.Version).ToList(),
                    status.ToString(), positions.TryGetValue(r.Id, out var position) ? position : null),
                r.DecidedAt, r.SubmittedAt);
        }).ToList();
    }
}

internal sealed class WorkFileReadModel(AppDbContext db) : IWorkFileReadModel
{
    public async Task<WorkFileInfo?> FindAsync(Guid workId, string fileUrl, CancellationToken ct)
    {
        var row = await (
                from a in db.Artifacts.AsNoTracking()
                join w in db.Works on a.WorkId equals w.Id
                join p in db.Participations on w.ParticipationId equals p.Id
                where w.Id == workId && a.FileUrl == fileUrl
                select new
                {
                    a.Type, a.Version, a.FileName, p.EventId, AuthorId = p.UserId, ReviewerId = w.ProfessorId,
                    w.Status,
                })
            .FirstOrDefaultAsync(ct);

        return row is null ? null : new WorkFileInfo(row.Type.ToString(), row.Version, row.FileName, row.EventId, row.AuthorId, row.ReviewerId, row.Status is WorkStatus.Admitted or WorkStatus.Evaluated);
    }
}

internal sealed class ParticipationRepository(AppDbContext db) : IParticipationRepository
{
    public Task<Participation?> GetAsync(Guid id, CancellationToken ct) => db.Participations.FirstOrDefaultAsync(p => p.Id == id, ct);

    public Task<Participation?> GetByEventAndUserAsync(Guid eventId, Guid userId, CancellationToken ct) =>
        db.Participations.FirstOrDefaultAsync(p => p.EventId == eventId && p.UserId == userId, ct);

    public async Task AddAsync(Participation participation, CancellationToken ct) => await db.Participations.AddAsync(participation, ct);
}

internal sealed class ParticipationReadModel(AppDbContext db) : IParticipationReadModel
{
    public Task<ParticipationDto?> GetAsync(Guid eventId, Guid userId, CancellationToken ct) =>
        (from p in db.Participations.AsNoTracking()
         where p.EventId == eventId && p.UserId == userId
         select new ParticipationDto(p.Id, p.EventId, db.Invitations.Where(i => i.Id == p.InvitationId).Select(i => i.SenderId).FirstOrDefault()))
        .FirstOrDefaultAsync(ct);
}

internal sealed class EventProfessorReadModel(AppDbContext db) : IEventProfessorReadModel
{
    public async Task<IReadOnlyList<ProfessorDto>> ListAsync(Guid eventId, CancellationToken ct) =>
        await (from r in db.RoleAssignments.AsNoTracking()
               join u in db.Users on r.UserId equals u.Id
               where r.EventId == eventId && r.Role == EventRole.Teacher
               orderby u.FullName
               select new ProfessorDto(u.Id, u.FullName))
            .ToListAsync(ct);
}

internal sealed class EventRoleReadModel(AppDbContext db) : IEventRoleReadModel
{
    public async Task<IReadOnlyList<EventMemberDto>?> ListAsync(Guid eventId, CancellationToken ct)
    {
        if (!await db.Events.AnyAsync(e => e.Id == eventId, ct)) return null;
        var rows = await (from r in db.RoleAssignments.AsNoTracking()
                          join u in db.Users on r.UserId equals u.Id
                          where r.EventId == eventId && r.Role != EventRole.Coordinator
                          orderby u.FullName
                          select new { u.Id, u.FullName, u.Email, r.Role })
            .ToListAsync(ct);
        return rows.Select(r => new EventMemberDto(r.Id, r.FullName, r.Email!, r.Role.ToString())).ToList();
    }
}

internal sealed class NotificationRepository(AppDbContext db) : INotificationRepository
{
    public Task<Notification?> GetAsync(Guid id, CancellationToken ct) => db.Notifications.FirstOrDefaultAsync(n => n.Id == id, ct);
    public async Task<IReadOnlyList<Notification>> ListUnreadAsync(Guid userId, CancellationToken ct) =>
        await db.Notifications.Where(n => n.UserId == userId && !n.IsRead).ToListAsync(ct);
    public async Task AddAsync(Notification notification, CancellationToken ct) => await db.Notifications.AddAsync(notification, ct);
}

internal sealed class NotificationReadModel(AppDbContext db) : INotificationReadModel
{
    public async Task<IReadOnlyList<NotificationDto>> ListAsync(Guid userId, bool unreadOnly, CancellationToken ct) =>
        await db.Notifications.AsNoTracking().Where(n => n.UserId == userId && (!unreadOnly || !n.IsRead))
            .OrderByDescending(n => n.CreatedAt)
            .Select(n => new NotificationDto(n.Id, n.EventId, n.Type, n.Message, n.IsRead, n.CreatedAt))
            .ToListAsync(ct);
}

internal sealed class EventReportRepository(AppDbContext db) : IEventReportRepository
{
    public Task<EventReport?> GetByEventAsync(Guid eventId, CancellationToken ct) => db.EventReports.FirstOrDefaultAsync(r => r.EventId == eventId, ct);
    public async Task AddAsync(EventReport report, CancellationToken ct) => await db.EventReports.AddAsync(report, ct);
}

internal sealed class CertificateTemplateRepository(AppDbContext db) : ICertificateTemplateRepository
{
    public Task<CertificateTemplate?> GetByEventAsync(Guid eventId, CancellationToken ct) => db.CertificateTemplates.FirstOrDefaultAsync(t => t.EventId == eventId, ct);
    public async Task AddAsync(CertificateTemplate template, CancellationToken ct) => await db.CertificateTemplates.AddAsync(template, ct);
}

internal sealed class EventReportReadModel(AppDbContext db) : IEventReportReadModel
{
    public Task<EventReportDto?> GetAsync(Guid eventId, CancellationToken ct) =>
        db.EventReports.AsNoTracking().Where(r => r.EventId == eventId)
            .Join(db.Events, r => r.EventId, e => e.Id, (r, e) => new EventReportDto(r.EventId, e.Name, r.Html, r.UpdatedAt))
            .FirstOrDefaultAsync(ct);
}

internal sealed class EventStageReadModel(AppDbContext db) : IEventStageReadModel
{
    public async Task<IReadOnlyList<EventStageDto>?> ListAsync(Guid eventId, DateTime now, CancellationToken ct)
    {
        if (!await db.Events.AnyAsync(e => e.Id == eventId, ct)) return null;

        var stages = await db.EventStages.AsNoTracking().Where(s => s.EventId == eventId && s.Status != StageStatus.Disabled).ToListAsync(ct);
        // Sorted here: the type is stored as text, so the database would sort it alphabetically instead of in stage order.
        return stages.OrderBy(s => s.StartDate ?? DateTime.MaxValue).ThenBy(s => s.Type)
            .Select(s => new EventStageDto(s.Type.ToString(), s.Order, s.StatusAt(now).ToString(), s.StartDate, s.EndDate, s.IsRequired)).ToList();
    }
}

internal sealed class EventSummaryReadModel(AppDbContext db) : IEventSummaryReadModel
{
    public async Task<EventWorkCounts?> GetWorkCountsAsync(Guid eventId, CancellationToken ct)
    {
        var academicEvent = await db.Events.AsNoTracking().Where(e => e.Id == eventId).Select(e => new { e.Name, e.Status }).FirstOrDefaultAsync(ct);
        if (academicEvent is null) return null;

        var counts = await (
                from w in db.Works.AsNoTracking()
                join p in db.Participations on w.ParticipationId equals p.Id
                where p.EventId == eventId && w.SubmittedAt != null
                group w by w.Status into g
                select new { Status = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        return new EventWorkCounts(academicEvent.Name, academicEvent.Status.ToString(), counts.ToDictionary(c => c.Status, c => c.Count));
    }
}

internal sealed class CertificateRepository(AppDbContext db) : ICertificateRepository
{
    public Task<Certificate?> GetAsync(Guid eventId, Guid userId, CertificateType type, CancellationToken ct) =>
        db.Certificates.FirstOrDefaultAsync(c => c.EventId == eventId && c.UserId == userId && c.Type == type, ct);

    public async Task AddAsync(Certificate certificate, CancellationToken ct) => await db.Certificates.AddAsync(certificate, ct);
}

internal sealed class CertificateReadModel(AppDbContext db) : ICertificateReadModel
{
    public async Task<IReadOnlyList<MyCertificateDto>> ListAsync(Guid userId, CancellationToken ct)
    {
        var attended = await (
                from r in db.Registrations.AsNoTracking()
                join a in db.Attendances on r.Id equals a.RegistrationId
                join e in db.Events on r.EventId equals e.Id
                where r.UserId == userId
                select new { EventId = e.Id, EventName = e.Name, e.Status })
            .ToListAsync(ct);

        var participated = await (
                from w in db.Works.AsNoTracking()
                join p in db.Participations on w.ParticipationId equals p.Id
                join e in db.Events on p.EventId equals e.Id
                where p.UserId == userId && w.Artifacts.Any(a => a.IsFinal)
                select new { EventId = e.Id, EventName = e.Name, e.Status, WorkId = w.Id, WorkTitle = w.Title })
            .ToListAsync(ct);

        var roles = await (
                from r in db.RoleAssignments.AsNoTracking()
                join e in db.Events on r.EventId equals e.Id
                where r.UserId == userId
                select new { EventId = e.Id, EventName = e.Name, e.Status, r.Role })
            .ToListAsync(ct);
        var recognized = roles.Where(r => CertificateEligibility.RecognizedRoles.Contains(r.Role)).DistinctBy(r => r.EventId);

        var issued = await db.Certificates.AsNoTracking().Where(c => c.UserId == userId).ToListAsync(ct);
        string? CodeOf(Guid eventId, CertificateType type) => issued.FirstOrDefault(c => c.EventId == eventId && c.Type == type)?.Code;
        static bool Finished(EventStatus status) => status is EventStatus.Closed or EventStatus.Archived;

        return attended
            .Select(x => new MyCertificateDto(x.EventId, x.EventName, nameof(CertificateType.Attendance), null, null, Finished(x.Status),
                CodeOf(x.EventId, CertificateType.Attendance)))
            .Concat(participated.Select(x => new MyCertificateDto(x.EventId, x.EventName, nameof(CertificateType.Participation), x.WorkId, x.WorkTitle,
                Finished(x.Status), CodeOf(x.EventId, CertificateType.Participation))))
            .Concat(recognized.Select(x => new MyCertificateDto(x.EventId, x.EventName, nameof(CertificateType.Recognition), null, null, Finished(x.Status),
                CodeOf(x.EventId, CertificateType.Recognition))))
            .OrderBy(c => c.EventName).ThenBy(c => c.Type)
            .ToList();
    }
}

internal sealed class EvaluationRepository(AppDbContext db) : IEvaluationRepository
{
    public Task<Instrument?> GetByEventAsync(Guid eventId, CancellationToken ct) =>
        db.Instruments.Include(i => i.Criteria).FirstOrDefaultAsync(i => i.EventId == eventId && i.IsCurrent, ct);

    public async Task AddAsync(Instrument instrument, CancellationToken ct) => await db.Instruments.AddAsync(instrument, ct);

    public Task<bool> HasResponsesAsync(Guid instrumentId, CancellationToken ct) =>
        db.Responses.AnyAsync(r => db.Criteria.Any(c => c.Id == r.CriterionId && c.InstrumentId == instrumentId), ct);

    public async Task<IReadOnlyList<Response>> GetResponsesAsync(Guid instrumentId, Guid workId, Guid evaluatorId, CancellationToken ct) =>
        await db.Responses.Where(r => r.WorkId == workId && r.EvaluatorId == evaluatorId && db.Criteria.Any(c => c.Id == r.CriterionId && c.InstrumentId == instrumentId))
            .ToListAsync(ct);

    public async Task AddResponsesAsync(IEnumerable<Response> responses, CancellationToken ct) => await db.Responses.AddRangeAsync(responses, ct);
    public void RemoveResponses(IEnumerable<Response> responses) => db.Responses.RemoveRange(responses);
    public void RemoveCriteria(IEnumerable<Criterion> criteria) => db.Criteria.RemoveRange(criteria);
}

internal sealed class EvaluationReadModel(AppDbContext db) : IEvaluationReadModel
{
    private async Task<List<EvaluationQuestionDto>> QuestionsAsync(Guid eventId, CancellationToken ct)
    {
        var rows = await db.Criteria.AsNoTracking()
            .Where(c => db.Instruments.Any(i => i.Id == c.InstrumentId && i.EventId == eventId && i.IsCurrent))
            .OrderBy(c => c.Order).ToListAsync(ct);
        return rows.Select(c => new EvaluationQuestionDto(
            c.Id, c.Order, c.Type.ToString(), c.Text, c.Type == CriterionType.Scale ? c.ScaleMin : null, c.Type == CriterionType.Scale ? c.ScaleMax : null)).ToList();
    }

    public async Task<EventEvaluationDto?> GetEventEvaluationAsync(Guid eventId, CancellationToken ct)
    {
        var academicEvent = await db.Events.AsNoTracking().Where(e => e.Id == eventId).Select(e => new { e.Name, e.Status }).FirstOrDefaultAsync(ct);
        if (academicEvent is null) return null;

        var updatedAt = await db.Instruments.AsNoTracking().Where(i => i.EventId == eventId && i.IsCurrent).Select(i => i.UpdatedAt).FirstOrDefaultAsync(ct);
        var answers = await db.Responses.AsNoTracking()
            .Where(r => db.Criteria.Any(c => c.Id == r.CriterionId && db.Instruments.Any(i => i.Id == c.InstrumentId && i.EventId == eventId)))
            .Select(r => new { r.WorkId, r.EvaluatorId }).Distinct().CountAsync(ct);
        return new EventEvaluationDto(eventId, academicEvent.Name, academicEvent.Status.ToString(), answers == 0, answers, updatedAt, await QuestionsAsync(eventId, ct));
    }

    public async Task<IReadOnlyList<PendingEvaluationDto>> ListPendingAsync(Guid userId, CancellationToken ct)
    {
        // Events the person attended, that have questions and whose evaluation is open right now.
        var now = DateTime.UtcNow;
        var candidates = await (
                from r in db.Registrations.AsNoTracking()
                join e in db.Events on r.EventId equals e.Id
                where r.UserId == userId && db.Attendances.Any(a => a.RegistrationId == r.Id)
                select new
                {
                    e.Id, e.Name, e.Status,
                    EvaluationStart = db.EventStages.Where(s => s.EventId == e.Id && s.Type == StageType.Evaluation && s.Status != StageStatus.Disabled).Select(s => s.StartDate).FirstOrDefault(),
                    EvaluationEnd = db.EventStages.Where(s => s.EventId == e.Id && s.Type == StageType.Evaluation && s.Status != StageStatus.Disabled).Select(s => s.EndDate).FirstOrDefault(),
                    Questions = db.Criteria.Count(c => db.Instruments.Any(i => i.Id == c.InstrumentId && i.EventId == e.Id && i.IsCurrent)),
                })
            .ToListAsync(ct);
        var events = candidates.Where(e => AcademicEvent.IsEvaluationOpen(e.Status, e.EvaluationStart, e.EvaluationEnd, now)).ToList();

        var result = new List<PendingEvaluationDto>();
        foreach (var e in events.Where(e => e.Questions > 0).OrderBy(e => e.Name))
        {
            var works = await (
                    from w in db.Works.AsNoTracking()
                    join p in db.Participations on w.ParticipationId equals p.Id
                    where p.EventId == e.Id && p.UserId != userId && (w.Status == WorkStatus.Admitted || w.Status == WorkStatus.Evaluated)
                    orderby w.Title
                    select new EvaluableWorkDto(w.Id, w.Title, w.Summary, db.Responses.Any(r => r.WorkId == w.Id && r.EvaluatorId == userId)))
                .ToListAsync(ct);
            result.Add(new PendingEvaluationDto(e.Id, e.Name, e.Questions, works, e.EvaluationStart is not null ? e.EvaluationEnd : null));
        }
        return result;
    }

    public async Task<MyWorkAnswersDto?> GetMyAnswersAsync(Guid eventId, Guid workId, Guid userId, CancellationToken ct)
    {
        var work = await (
                from w in db.Works.AsNoTracking()
                join p in db.Participations on w.ParticipationId equals p.Id
                join e in db.Events on p.EventId equals e.Id
                where w.Id == workId && e.Id == eventId
                select new { EventName = e.Name, w.Title, w.Summary })
            .FirstOrDefaultAsync(ct);
        if (work is null) return null;

        var rows = await db.Responses.AsNoTracking()
            .Where(r => r.WorkId == workId && r.EvaluatorId == userId && db.Criteria.Any(c => c.Id == r.CriterionId && db.Instruments.Any(i => i.Id == c.InstrumentId && i.EventId == eventId)))
            .ToListAsync(ct);
        var answers = rows.Select(r => new EvaluationAnswerDto(r.CriterionId, r.Value, r.Comment)).ToList();
        return new MyWorkAnswersDto(eventId, work.EventName, workId, work.Title, work.Summary, await QuestionsAsync(eventId, ct), answers,
            rows.Count == 0 ? null : rows.Max(r => r.At));
    }
}

internal sealed class JuryScoreRepository(AppDbContext db) : IJuryScoreRepository
{
    public Task<JuryScore?> GetAsync(Guid workId, Guid juryId, CancellationToken ct) =>
        db.JuryScores.FirstOrDefaultAsync(s => s.WorkId == workId && s.JuryId == juryId, ct);

    public async Task AddAsync(JuryScore score, CancellationToken ct) => await db.JuryScores.AddAsync(score, ct);
}

internal sealed class JuryReadModel(AppDbContext db) : IJuryReadModel
{
    public async Task<IReadOnlyList<JuryWorkDto>> ListAsync(Guid eventId, Guid juryId, CancellationToken ct)
    {
        var rows = await (
                from w in db.Works.AsNoTracking()
                join p in db.Participations on w.ParticipationId equals p.Id
                join u in db.Users on p.UserId equals u.Id
                where p.EventId == eventId && (w.Status == WorkStatus.Admitted || w.Status == WorkStatus.Evaluated)
                orderby w.Title
                select new
                {
                    w.Id, w.Title, w.Summary, w.CurrentAttempt, w.ProfessorId, AuthorId = p.UserId, u.FullName,
                    MyScore = db.JuryScores.Where(s => s.WorkId == w.Id && s.JuryId == juryId).Select(s => (int?)s.Score).FirstOrDefault(),
                    Artifacts = w.Artifacts.Select(a => new ArtifactDto(a.Id, a.Type.ToString(), a.Version, a.Attempt, a.FileUrl, a.LinkUrl, a.UploadedAt, a.FileName, a.SizeBytes, a.IsFinal)).ToList(),
                })
            .ToListAsync(ct);

        return rows.Select(r => new JuryWorkDto(r.Id, r.Title, r.Summary, r.FullName, r.AuthorId == juryId, r.ProfessorId == juryId, r.MyScore,
            r.Artifacts.Where(a => a.Attempt == r.CurrentAttempt || a.IsFinal).OrderBy(a => a.Type).ThenBy(a => a.Version).ToList())).ToList();
    }
}

internal sealed class DashboardReadModel(AppDbContext db) : IDashboardReadModel
{
    public async Task<DashboardData> GetAsync(Guid eventId, CancellationToken ct)
    {
        var works = await (
                from w in db.Works.AsNoTracking()
                join p in db.Participations on w.ParticipationId equals p.Id
                join u in db.Users on p.UserId equals u.Id
                where p.EventId == eventId && (w.Status == WorkStatus.Admitted || w.Status == WorkStatus.Evaluated)
                select new { w.Id, w.Title, u.FullName, w.SubmittedAt })
            .ToListAsync(ct);
        var ids = works.Select(w => w.Id).ToList();
        var scores = (await db.JuryScores.AsNoTracking().Where(s => ids.Contains(s.WorkId)).Select(s => new { s.WorkId, s.Score }).ToListAsync(ct))
            .ToLookup(s => s.WorkId, s => s.Score);

        var questions = await db.Criteria.AsNoTracking()
            .Where(c => db.Instruments.Any(i => i.Id == c.InstrumentId && i.EventId == eventId && i.IsCurrent))
            .OrderBy(c => c.Order)
            .Select(c => new DashboardQuestion(c.Id, c.Type, c.Text, c.ScaleMin, c.ScaleMax))
            .ToListAsync(ct);
        var questionIds = questions.Select(q => q.Id).ToList();
        var answers = await db.Responses.AsNoTracking()
            .Where(r => questionIds.Contains(r.CriterionId) && ids.Contains(r.WorkId))
            .OrderBy(r => r.At)
            .Select(r => new DashboardAnswer(r.CriterionId, r.WorkId, r.EvaluatorId, r.Value, r.Comment))
            .ToListAsync(ct);

        var certificates = await db.Certificates.AsNoTracking().Where(c => c.EventId == eventId)
            .GroupBy(c => c.Type).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        int Count(CertificateType type) => certificates.FirstOrDefault(c => c.Key == type)?.Count ?? 0;

        return new DashboardData(
            works.Select(w => new DashboardWork(w.Id, w.Title, w.FullName, w.SubmittedAt, scores[w.Id].ToList())).ToList(),
            questions, answers,
            new CertificateCountsDto(Count(CertificateType.Attendance), Count(CertificateType.Participation), Count(CertificateType.Recognition), certificates.Sum(c => c.Count)));
    }
}

internal sealed class AuditLogRepository(AppDbContext db) : IAuditLogRepository
{
    public async Task AddAsync(AuditLog entry, CancellationToken ct) => await db.AuditLogs.AddAsync(entry, ct);
}

internal sealed class AuditReadModel(AppDbContext db) : IAuditReadModel
{
    public async Task<PagedResult<AuditLogDto>> ListAsync(AuditFilter filter, int page, int pageSize, CancellationToken ct)
    {
        var query = db.AuditLogs.AsNoTracking();
        if (filter.UserId is { } userId) query = query.Where(l => l.UserId == userId);
        if (!string.IsNullOrWhiteSpace(filter.Resource)) query = query.Where(l => l.Resource == filter.Resource);
        if (!string.IsNullOrWhiteSpace(filter.Method))
        {
            var method = filter.Method.ToUpperInvariant();
            query = query.Where(l => l.Method == method);
        }
        if (filter.From is { } from) query = query.Where(l => l.At >= from);
        if (filter.To is { } to) query = query.Where(l => l.At <= to);

        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(l => l.At).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(l => new AuditLogDto(l.Id, l.At, l.UserId, db.Users.Where(u => u.Id == l.UserId).Select(u => u.FullName).FirstOrDefault(),
                l.Method, l.Route, l.Resource, l.ResourceId, l.StatusCode))
            .ToListAsync(ct);
        return new PagedResult<AuditLogDto>(items, page, pageSize, total);
    }
}

internal sealed class StageReminderReadModel(AppDbContext db) : IStageReminderReadModel
{
    public async Task<IReadOnlyList<AcademicEvent>> ListRunningAsync(CancellationToken ct) =>
        await db.Events.AsNoTracking().Include(e => e.Stages)
            .Where(e => e.Status == EventStatus.Configuration || e.Status == EventStatus.Published || e.Status == EventStatus.InProgress)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Guid>> RecipientsAsync(Guid eventId, StageType stage, bool published, CancellationToken ct)
    {
        EventRole? role = !published ? null : stage switch
        {
            StageType.Call or StageType.Admission => EventRole.Teacher,
            StageType.Nomination or StageType.Reception => EventRole.Participant,
            StageType.Registration => EventRole.Attendee,
            StageType.Evaluation => EventRole.Jury,
            _ => null,
        };
        if (role is null)
            return await db.Users.Where(u => u.IsCoordinator && u.Status == UserStatus.Active).Select(u => u.Id).ToListAsync(ct);

        var people = await db.RoleAssignments.Where(r => r.EventId == eventId && r.Role == role).Select(r => r.UserId).ToListAsync(ct);
        if (stage == StageType.Evaluation)
            people.AddRange(await db.Registrations.Where(r => r.EventId == eventId && r.Status != RegistrationStatus.Cancelled).Select(r => r.UserId).ToListAsync(ct));
        return people.Distinct().ToList();
    }

    public async Task<IReadOnlyList<Guid>> NotifiedAsync(Guid eventId, string type, string message, CancellationToken ct) =>
        await db.Notifications.Where(n => n.EventId == eventId && n.Type == type && n.Message == message).Select(n => n.UserId).ToListAsync(ct);
}
