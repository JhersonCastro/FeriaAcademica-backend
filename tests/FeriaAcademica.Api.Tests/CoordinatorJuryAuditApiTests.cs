using System.Net;
using System.Net.Http.Json;
using FeriaAcademica.Application.Features.Notifications.Commands.NotifyClosingStages;
using FeriaAcademica.Domain.Events;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FeriaAcademica.Api.Tests;

public class CoordinatorJuryAuditApiTests : IAsyncLifetime
{
    private readonly ApiFactory _factory = new();
    private HttpClient _admin = default!;
    private Guid _adminId;

    public async Task InitializeAsync()
    {
        _admin = await _factory.LoginAsync(ApiFactory.AdminEmail);
        _adminId = await _admin.MyIdAsync();
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public async Task Only_a_named_coordinator_manages_fairs_and_the_audit_log_is_the_super_admins()
    {
        var eventId = await _factory.CreateEventAsync(_adminId, "Feria", closed: false);
        var userId = await _factory.CreateUserAsync("coord@feria.test");
        var before = await _factory.LoginAsync("coord@feria.test");
        Assert.Equal(HttpStatusCode.Forbidden, (await before.GetAsync($"/api/events/{eventId}/dashboard")).StatusCode);

        (await _admin.PutAsJsonAsync($"/api/users/{userId}/coordinator", new { isCoordinator = true })).EnsureSuccessStatusCode();
        var coordinator = await _factory.LoginAsync("coord@feria.test");

        Assert.Equal(HttpStatusCode.OK, (await coordinator.GetAsync($"/api/events/{eventId}/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await coordinator.GetAsync("/api/institutions")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await coordinator.GetAsync("/api/audit-logs")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await coordinator.PutAsJsonAsync($"/api/users/{userId}/coordinator", new { isCoordinator = true })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await coordinator.PostAsJsonAsync($"/api/events/{eventId}/roles", new { userId, role = "Coordinator" })).StatusCode);

        // A super admin who is not a coordinator no longer manages fairs.
        await _factory.Arrange(async (db, _) => { (await db.Users.SingleAsync(u => u.Id == _adminId)).IsCoordinator = false; return await db.SaveChangesAsync(); });
        var plainAdmin = await _factory.LoginAsync(ApiFactory.AdminEmail);
        Assert.Equal(HttpStatusCode.Forbidden, (await plainAdmin.GetAsync($"/api/events/{eventId}/dashboard")).StatusCode);
    }

    [Fact]
    public async Task The_jury_scores_an_approved_work_and_the_dashboard_ranks_it()
    {
        // 31 days ago: the Evaluation stage is open now.
        var eventId = await _factory.CreateEventAsync(_adminId, "Feria", closed: false, timelineStart: DateTime.UtcNow.AddDays(-31));
        var author = await _factory.CreateUserAsync("autor@feria.test", "Autora");
        var jury = await _factory.CreateUserAsync("jurado@feria.test");
        var workId = await _factory.CreateApprovedWorkAsync(eventId, author, _adminId);
        var client = await _factory.LoginAsync("jurado@feria.test");
        var url = $"/api/events/{eventId}/jury/works";

        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(url)).StatusCode);   // not jury yet
        await _factory.GiveRoleAsync(eventId, jury, EventRole.Jury);

        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync($"{url}/{workId}/score", new { score = 7 })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync($"{url}/{workId}/score", new { score = 9 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"{url}/{workId}/score", new { score = 11 })).StatusCode);

        var list = await (await client.GetAsync(url)).JsonAsync();
        Assert.True(list.GetProperty("canScore").GetBoolean());
        Assert.Equal(9, list.GetProperty("works")[0].GetProperty("myScore").GetInt32());

        var dashboard = await (await _admin.GetAsync($"/api/events/{eventId}/dashboard")).JsonAsync();
        var first = dashboard.GetProperty("ranking")[0];
        Assert.Equal(1, first.GetProperty("position").GetInt32());
        Assert.Equal(9, first.GetProperty("finalScore").GetDouble());
    }

    [Fact]
    public async Task The_coordinator_lists_and_removes_roles_that_nothing_depends_on()
    {
        var eventId = await _factory.CreateEventAsync(_adminId, "Feria", closed: false, timelineStart: DateTime.UtcNow.AddDays(-31));
        var author = await _factory.CreateUserAsync("autor@feria.test", "Autora");
        var teacher = await _factory.CreateUserAsync("profe@feria.test");
        var jury = await _factory.CreateUserAsync("jurado@feria.test");
        var idle = await _factory.CreateUserAsync("otro@feria.test");
        var workId = await _factory.CreateApprovedWorkAsync(eventId, author, teacher);
        await _factory.GiveRoleAsync(eventId, jury, EventRole.Jury);
        await _factory.GiveRoleAsync(eventId, idle, EventRole.Jury);
        var juryClient = await _factory.LoginAsync("jurado@feria.test");
        (await juryClient.PutAsJsonAsync($"/api/events/{eventId}/jury/works/{workId}/score", new { score = 8 })).EnsureSuccessStatusCode();
        var url = $"/api/events/{eventId}/roles";

        Assert.Equal(HttpStatusCode.Forbidden, (await juryClient.GetAsync(url)).StatusCode);
        Assert.Contains((await (await _admin.GetAsync(url)).JsonAsync()).EnumerateArray(),
            r => r.GetProperty("userId").GetGuid() == idle && r.GetProperty("role").GetString() == "Jury");

        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.DeleteAsync($"{url}/{jury}/Jury")).StatusCode);        // already scored
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.DeleteAsync($"{url}/{teacher}/Teacher")).StatusCode);  // reviews a work
        Assert.Equal(HttpStatusCode.NoContent, (await _admin.DeleteAsync($"{url}/{idle}/Jury")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.DeleteAsync($"{url}/{idle}/Jury")).StatusCode);        // no longer there
        Assert.Equal(HttpStatusCode.NotFound, (await _admin.GetAsync($"/api/events/{Guid.NewGuid()}/roles")).StatusCode);
    }

    [Fact]
    public async Task The_reviewer_of_a_work_does_not_score_it()
    {
        var eventId = await _factory.CreateEventAsync(_adminId, "Feria", closed: false, timelineStart: DateTime.UtcNow.AddDays(-31));
        var author = await _factory.CreateUserAsync("autor@feria.test", "Autora");
        var teacher = await _factory.CreateUserAsync("profe@feria.test");
        var workId = await _factory.CreateApprovedWorkAsync(eventId, author, teacher);
        await _factory.GiveRoleAsync(eventId, teacher, EventRole.Jury);
        var client = await _factory.LoginAsync("profe@feria.test");
        var url = $"/api/events/{eventId}/jury/works";

        Assert.True((await (await client.GetAsync(url)).JsonAsync()).GetProperty("works")[0].GetProperty("isReviewer").GetBoolean());
        var response = await client.PutAsJsonAsync($"{url}/{workId}/score", new { score = 8 });
        Assert.Equal("You cannot score a work you reviewed.", await response.ProblemDetailAsync());
    }

    [Fact]
    public async Task The_end_of_the_admission_stage_stops_reviews_and_registration_waits_for_its_start()
    {
        // 31 days ago: Admission is already over.
        var late = await _factory.CreateEventAsync(_adminId, "Feria", closed: false, timelineStart: DateTime.UtcNow.AddDays(-31));
        var teacher = await _factory.CreateUserAsync("profe@feria.test");
        var workId = await _factory.CreateApprovedWorkAsync(late, await _factory.CreateUserAsync("autor@feria.test"), teacher);
        var client = await _factory.LoginAsync("profe@feria.test");
        var review = await client.PostAsync($"/api/reviews/{workId}/start", null);
        Assert.Equal("The admission stage is over.", await review.ProblemDetailAsync());

        var early = await _factory.CreateEventAsync(_adminId, "Otra", closed: false);
        await _factory.Arrange(async (db, _) =>
        {
            var stage = await db.EventStages.SingleAsync(s => s.EventId == early && s.Type == StageType.Registration);
            db.Entry(stage).Property(s => s.StartDate).CurrentValue = DateTime.UtcNow.AddDays(1);
            db.Entry(stage).Property(s => s.EndDate).CurrentValue = DateTime.UtcNow.AddDays(2);
            return await db.SaveChangesAsync();
        });
        var registration = await client.PostAsync($"/api/events/{early}/registrations", null);
        Assert.Equal("The Registration stage has not started yet.", await registration.ProblemDetailAsync());
    }

    [Fact]
    public async Task A_cancelled_fair_takes_neither_invitations_nor_final_versions()
    {
        var eventId = await _factory.CreateEventAsync(_adminId, "Feria", closed: false);
        var author = await _factory.CreateUserAsync("autor@feria.test", "Autora");
        var workId = await _factory.CreateApprovedWorkAsync(eventId, author, _adminId);
        await _factory.Arrange(async (db, _) =>
        {
            db.Add(Invitation.Create(eventId, "nuevo@feria.test", EventRole.Attendee, InvitationOrigin.Invitation, _adminId, "token-de-prueba", DateTime.UtcNow.AddDays(1)));
            (await db.Events.FindAsync(eventId))!.Cancel("Cancelled for the test.");
            return await db.SaveChangesAsync();
        });

        var accept = await _factory.NewClient().PostAsJsonAsync("/api/invitations/token-de-prueba/accept", new { fullName = "Nueva", password = "NoImporta123!" });
        Assert.Equal("An event in state Cancelled does not accept invitations.", await accept.ProblemDetailAsync());
        Assert.False(await _factory.Arrange((db, _) => db.Users.AnyAsync(u => u.Email == "nuevo@feria.test")));

        var file = new MultipartFormDataContent { { new ByteArrayContent("%PDF-1.4"u8.ToArray()), "file", "final.pdf" } };
        var final = await (await _factory.LoginAsync("autor@feria.test")).PostAsync($"/api/works/{workId}/final-version", file);
        Assert.Equal("An event in state Cancelled does not accept the final version.", await final.ProblemDetailAsync());
    }

    [Fact]
    public async Task The_audit_log_records_sign_ins_and_rejected_writes_without_sensitive_data()
    {
        await _admin.PostAsJsonAsync("/api/invitations/secret-token-123/accept", new { fullName = "X", password = "NoImporta123!" });

        var raw = await (await _admin.GetAsync("/api/audit-logs?pageSize=100")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("secret-token-123", raw);
        Assert.DoesNotContain("NoImporta123", raw);
        Assert.DoesNotContain(ApiFactory.AdminEmail, raw);

        var items = (await (await _admin.GetAsync("/api/audit-logs?resource=Auth&method=post")).JsonAsync()).GetProperty("items");
        Assert.Equal(_adminId, items[0].GetProperty("userId").GetGuid());
        var rejected = (await (await _admin.GetAsync("/api/audit-logs?resource=Invitations")).JsonAsync()).GetProperty("items")[0];
        Assert.True(rejected.GetProperty("statusCode").GetInt32() >= 400);
    }

    [Fact]
    public async Task A_closing_stage_is_announced_once()
    {
        // 19 days into the timeline Reception (5 to 20) is in its last day.
        var eventId = await _factory.CreateEventAsync(_adminId, "Feria", closed: false, timelineStart: DateTime.UtcNow.AddDays(-19));
        var student = await _factory.CreateUserAsync("est@feria.test");
        await _factory.GiveRoleAsync(eventId, student, EventRole.Participant);

        async Task Run()
        {
            using var scope = _factory.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<IMediator>().Send(new NotifyClosingStagesCommand());
        }
        await Run();
        await Run();

        var mine = await _factory.Arrange((db, _) => db.Notifications.Where(n => n.UserId == student && n.Type == "StageClosing").ToListAsync());
        Assert.Contains("Reception", Assert.Single(mine).Message);
    }
}
