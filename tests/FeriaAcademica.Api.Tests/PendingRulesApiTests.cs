using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FeriaAcademica.Domain.Events;
using FeriaAcademica.Domain.Works;

namespace FeriaAcademica.Api.Tests;

/// <summary>Event state checks, batch stage edits, cancel/archive, notifications, queue position, sign-up and certificate templates.</summary>
public class PendingRulesApiTests : IAsyncLifetime
{
    private readonly ApiFactory _api = new();
    private HttpClient _admin = default!, _professor = default!;
    private Guid _adminId, _professorId;

    public async Task InitializeAsync()
    {
        _professorId = await _api.CreateUserAsync("profesor@feria.test", "Profesor");
        _admin = await _api.LoginAsync(ApiFactory.AdminEmail);
        _adminId = await _admin.MyIdAsync();
        _professor = await _api.LoginAsync("profesor@feria.test");
    }

    public async Task DisposeAsync() => await _api.DisposeAsync();

    private Task<Guid> EventAsync(bool closed = false, DateTime? timelineStart = null) => _api.CreateEventAsync(_adminId, "Feria " + Guid.NewGuid().ToString("N")[..6], closed, timelineStart: timelineStart);

    private Task<Guid> SubmittedWorkAsync(Guid eventId, Guid participantId, Guid professorId, DateTime? submittedAt = null) => _api.Arrange(async (db, _) =>
    {
        var participation = Participation.Create(eventId, participantId);
        var at = submittedAt ?? DateTime.UtcNow;
        var work = Work.Create(participation.Id, professorId, "Trabajo " + Guid.NewGuid().ToString("N")[..6], null, 3, participantId, at);
        work.AddArtifact(ArtifactType.Document, "https://files.test/v1.pdf", null, at);
        work.Submit(participantId, at);
        db.AddRange(participation, work);
        await db.SaveChangesAsync();
        return work.Id;
    });

    private static async Task<JsonElement[]> ListAsync(HttpClient client, string url) => (await (await client.GetAsync(url)).JsonAsync()).EnumerateArray().ToArray();

    private static async Task<JsonElement> EventDtoAsync(HttpClient client, Guid id) =>
        (await ListAsync(client, "/api/events")).Single(e => e.GetProperty("id").GetGuid() == id);

    // ---- A1: works, reviews and invitations depend on the state of the event ----

    [Fact]
    public async Task A_closed_event_does_not_accept_files_reviews_or_invitations()
    {
        var eventId = await EventAsync(closed: true);
        var author = await _api.CreateUserAsync("autor@feria.test", "Autora");
        var authorClient = await _api.LoginAsync("autor@feria.test");
        var draft = await _api.CreateDraftWorkAsync(eventId, author, _professorId);
        var inReview = await _api.CreateReviewedWorkAsync(eventId, await _api.CreateUserAsync("autor2@feria.test"), _professorId);
        await _api.GiveRoleAsync(eventId, _professorId, EventRole.Teacher);

        var attach = await authorClient.PostAsJsonAsync($"/api/works/{draft}/artifacts", new { type = "Document", linkUrl = "https://files.test/a.pdf" });
        var decide = await _professor.PostAsJsonAsync($"/api/reviews/{inReview}/decision", new { decision = "Approved" });
        var invite = await _professor.PostAsJsonAsync($"/api/events/{eventId}/invitations", new { email = "nuevo@feria.test", role = "Attendee" });

        Assert.Equal("An event in state Closed does not accept works.", await attach.ProblemDetailAsync());
        Assert.Equal("An event in state Closed does not accept reviews.", await decide.ProblemDetailAsync());
        Assert.Equal("An event in state Closed does not accept invitations.", await invite.ProblemDetailAsync());

        var assigned = (await ListAsync(_professor, "/api/reviews/assigned")).Single(w => w.GetProperty("id").GetGuid() == inReview);
        Assert.False(assigned.GetProperty("canSendBack").GetBoolean());
        Assert.Equal("Closed", assigned.GetProperty("eventStatus").GetString());
    }

    [Fact]
    public async Task Starting_a_review_needs_a_live_event_and_the_work_reports_the_event_state()
    {
        var eventId = await EventAsync(closed: false);
        var author = await _api.CreateUserAsync("autor@feria.test", "Autora");
        var work = await SubmittedWorkAsync(eventId, author, _professorId);

        (await _professor.PostAsync($"/api/reviews/{work}/start", null)).EnsureSuccessStatusCode();
        var authorClient = await _api.LoginAsync("autor@feria.test");
        Assert.Equal("Published", (await (await authorClient.GetAsync($"/api/works/{work}")).JsonAsync()).GetProperty("eventStatus").GetString());

        await _api.Arrange(async (db, _) => { (await db.Events.FindAsync(eventId))!.Cancel("Cancelled for the test."); await db.SaveChangesAsync(); return 0; });
        var second = await SubmittedWorkAsync(eventId, await _api.CreateUserAsync("autor2@feria.test"), _professorId);
        var start = await _professor.PostAsync($"/api/reviews/{second}/start", null);
        Assert.Equal("An event in state Cancelled does not accept reviews.", await start.ProblemDetailAsync());
    }

    [Fact]
    public async Task The_event_list_reports_the_new_fields()
    {
        var upcoming = await EventAsync();                                                 // Event stage in the future
        var running = await EventAsync(timelineStart: DateTime.UtcNow.AddDays(-30.5));   // Event stage open now

        var upcomingDto = await EventDtoAsync(_admin, upcoming);
        var runningDto = await EventDtoAsync(_admin, running);

        Assert.Equal("Published", upcomingDto.GetProperty("status").GetString());
        Assert.Equal("InProgress", runningDto.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.String, upcomingDto.GetProperty("submissionOpensAt").ValueKind);
        Assert.Equal(JsonValueKind.Null, upcomingDto.GetProperty("cancellationReason").ValueKind);
        // The dates of the fair are those of its Event stage (30 to 32 days after the timeline starts), not of the whole timeline.
        var stages = await ListAsync(_admin, $"/api/events/{upcoming}/stages");
        var eventStage = stages.Single(s => s.GetProperty("type").GetString() == "Event");
        Assert.Equal(eventStage.GetProperty("startDate").GetDateTime(), upcomingDto.GetProperty("startDate").GetDateTime());
        Assert.Equal(eventStage.GetProperty("endDate").GetDateTime().AsUtc(), upcomingDto.GetProperty("endDate").GetDateTime().AsUtc());
    }

    // ---- A3: several stages at once ----

    [Fact]
    public async Task Several_stages_move_together_and_a_failing_batch_saves_nothing()
    {
        var eventId = await EventAsync();
        var stages = await ListAsync(_admin, $"/api/events/{eventId}/stages");
        var reception = stages.Single(s => s.GetProperty("type").GetString() == "Reception");
        var admission = stages.Single(s => s.GetProperty("type").GetString() == "Admission");
        var newStart = reception.GetProperty("startDate").GetDateTime().AsUtc().AddDays(-1);

        var partial = await _admin.PutAsJsonAsync($"/api/events/{eventId}/stages", new { stages = new[] { new { type = "Reception", startDate = newStart, endDate = reception.GetProperty("endDate").GetDateTime().AsUtc() } } });
        Assert.Equal(HttpStatusCode.BadRequest, partial.StatusCode);
        Assert.Equal("Admission.start must be the same day as Reception.start.", await partial.ProblemDetailAsync());
        var unchanged = (await ListAsync(_admin, $"/api/events/{eventId}/stages")).Single(s => s.GetProperty("type").GetString() == "Reception");
        Assert.Equal(reception.GetProperty("startDate").GetDateTime(), unchanged.GetProperty("startDate").GetDateTime());

        var together = await _admin.PutAsJsonAsync($"/api/events/{eventId}/stages", new
        {
            stages = new[]
            {
                new { type = "Reception", startDate = newStart, endDate = reception.GetProperty("endDate").GetDateTime().AsUtc() },
                new { type = "Admission", startDate = newStart, endDate = admission.GetProperty("endDate").GetDateTime().AsUtc() },
            },
        });
        Assert.Equal(HttpStatusCode.NoContent, together.StatusCode);

        var repeated = await _admin.PutAsJsonAsync($"/api/events/{eventId}/stages", new { stages = new[] { new { type = "Results", startDate = newStart, endDate = newStart.AddDays(1) }, new { type = "Results", startDate = newStart, endDate = newStart.AddDays(2) } } });
        Assert.Equal("The Results stage appears more than once.", await repeated.ProblemDetailAsync());
        Assert.Equal(HttpStatusCode.Forbidden, (await _professor.PutAsJsonAsync($"/api/events/{eventId}/stages", new { stages = new[] { new { type = "Results", startDate = newStart, endDate = newStart.AddDays(1) } } })).StatusCode);
    }

    // ---- A6: cancel and archive ----

    [Fact]
    public async Task An_event_is_cancelled_with_a_reason_and_a_closed_one_is_archived()
    {
        var eventId = await EventAsync();
        var noReason = await _admin.PostAsJsonAsync($"/api/events/{eventId}/cancel", new { reason = " " });
        Assert.Equal("A cancellation reason is required.", await noReason.ProblemDetailAsync());
        Assert.Equal("Only a closed event can be archived.", await (await _admin.PostAsync($"/api/events/{eventId}/archive", null)).ProblemDetailAsync());

        Assert.Equal(HttpStatusCode.NoContent, (await _admin.PostAsJsonAsync($"/api/events/{eventId}/cancel", new { reason = "Sin presupuesto" })).StatusCode);
        var dto = await EventDtoAsync(_admin, eventId);
        Assert.Equal("Cancelled", dto.GetProperty("status").GetString());
        Assert.Equal("Sin presupuesto", dto.GetProperty("cancellationReason").GetString());
        Assert.Equal("An event in state Cancelled cannot be cancelled.", await (await _admin.PostAsJsonAsync($"/api/events/{eventId}/cancel", new { reason = "x" })).ProblemDetailAsync());

        var closed = await EventAsync(closed: true);
        Assert.Equal(HttpStatusCode.NoContent, (await _admin.PostAsync($"/api/events/{closed}/archive", null)).StatusCode);
        Assert.Equal("Archived", (await EventDtoAsync(_admin, closed)).GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await _professor.PostAsync($"/api/events/{closed}/archive", null)).StatusCode);
    }

    // ---- A5: the evaluation follows its stage ----

    [Fact]
    public async Task An_attendee_evaluates_while_the_stage_is_open_even_if_the_fair_is_not_closed()
    {
        var eventId = await EventAsync(closed: false, timelineStart: DateTime.UtcNow.AddDays(-30.5));
        var coordinator = await _api.CreateUserAsync("coordinador@feria.test", "Coordinación");
        await _api.GiveRoleAsync(eventId, coordinator, EventRole.Coordinator);
        var attendee = await _api.CreateUserAsync("asistente@feria.test", "Asistente");
        var author = await _api.CreateUserAsync("autor@feria.test", "Autora");
        await _api.RegisterAsync(eventId, attendee, attended: true);
        var work = await _api.CreateApprovedWorkAsync(eventId, author, _professorId);
        var coordinatorClient = await _api.LoginAsync("coordinador@feria.test");
        var attendeeClient = await _api.LoginAsync("asistente@feria.test");
        (await coordinatorClient.PutAsJsonAsync($"/api/events/{eventId}/evaluation", new { questions = new[] { new { id = (Guid?)null, type = "Scale", text = "Clarity", scaleMin = 1, scaleMax = 5 } } })).EnsureSuccessStatusCode();

        var pending = Assert.Single(await ListAsync(attendeeClient, "/api/evaluations/pending"));
        Assert.Equal(eventId, pending.GetProperty("eventId").GetGuid());
        Assert.Equal(JsonValueKind.String, pending.GetProperty("evaluationEndsAt").ValueKind);

        var questions = (await (await attendeeClient.GetAsync($"/api/events/{eventId}/evaluation/works/{work}/answers/me")).JsonAsync()).GetProperty("questions");
        var questionId = questions[0].GetProperty("id").GetGuid();
        var answer = await attendeeClient.PutAsJsonAsync($"/api/events/{eventId}/evaluation/works/{work}/answers/me", new { answers = new[] { new { questionId, value = 4.0, text = (string?)null } } });
        Assert.True(answer.IsSuccessStatusCode);
    }

    // ---- B1, B2, B3 ----

    [Fact]
    public async Task Marking_everything_as_read_touches_only_the_callers_notifications()
    {
        var eventId = await EventAsync();
        var author = await _api.CreateUserAsync("autor@feria.test", "Autora");
        var authorClient = await _api.LoginAsync("autor@feria.test");
        var draft = await _api.CreateDraftWorkAsync(eventId, author, _professorId);
        (await authorClient.PostAsJsonAsync($"/api/works/{draft}/artifacts", new { type = "Document", linkUrl = "https://files.test/a.pdf" })).EnsureSuccessStatusCode();
        (await authorClient.PostAsync($"/api/works/{draft}/submit", null)).EnsureSuccessStatusCode();   // notifies the professor
        Assert.Single(await ListAsync(_professor, "/api/notifications?unreadOnly=true"));

        Assert.Equal(HttpStatusCode.NoContent, (await authorClient.PostAsync("/api/notifications/read-all", null)).StatusCode);   // nothing of theirs
        Assert.Single(await ListAsync(_professor, "/api/notifications?unreadOnly=true"));

        Assert.Equal(HttpStatusCode.NoContent, (await _professor.PostAsync("/api/notifications/read-all", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _professor.PostAsync("/api/notifications/read-all", null)).StatusCode);   // twice is fine
        Assert.Empty(await ListAsync(_professor, "/api/notifications?unreadOnly=true"));
        Assert.Single(await ListAsync(_professor, "/api/notifications"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.CreateClient().PostAsync("/api/notifications/read-all", null)).StatusCode);
    }

    [Theory]
    [InlineData("\"Poster\"")]
    [InlineData("1")]
    public async Task An_artifact_type_can_be_sent_by_name_or_by_number(string type)
    {
        var eventId = await EventAsync();
        var author = await _api.CreateUserAsync("autor@feria.test", "Autora");
        var authorClient = await _api.LoginAsync("autor@feria.test");
        var draft = await _api.CreateDraftWorkAsync(eventId, author, _professorId);

        var response = await authorClient.PostAsync($"/api/works/{draft}/artifacts",
            new StringContent($$"""{"type":{{type}},"linkUrl":"https://files.test/p.pdf"}""", System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var work = await (await authorClient.GetAsync($"/api/works/{draft}")).JsonAsync();
        Assert.Equal("Poster", work.GetProperty("artifacts")[0].GetProperty("type").GetString());

        var unknown = await authorClient.PostAsync($"/api/works/{draft}/artifacts", new StringContent("""{"type":"Nope","linkUrl":"https://files.test/p.pdf"}""", System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
    }

    [Fact]
    public async Task The_queue_position_follows_the_order_of_submission_per_professor()
    {
        var eventId = await EventAsync();
        var authors = new List<Guid>();
        for (var i = 0; i < 3; i++) authors.Add(await _api.CreateUserAsync($"autor{i}@feria.test", $"Autor {i}"));
        var now = DateTime.UtcNow;
        var first = await SubmittedWorkAsync(eventId, authors[0], _professorId, now.AddMinutes(-3));
        var second = await SubmittedWorkAsync(eventId, authors[1], _professorId, now.AddMinutes(-2));
        var third = await SubmittedWorkAsync(eventId, authors[2], _professorId, now.AddMinutes(-1));

        async Task<int?[]> PositionsAsync() => (await ListAsync(_professor, "/api/reviews/assigned"))
            .OrderBy(w => new[] { first, second, third }.ToList().IndexOf(w.GetProperty("id").GetGuid()))
            .Select(w => w.GetProperty("queuePosition").ValueKind == JsonValueKind.Null ? (int?)null : w.GetProperty("queuePosition").GetInt32()).ToArray();

        Assert.Equal([1, 2, 3], await PositionsAsync());
        var mine = await ListAsync(await _api.LoginAsync("autor2@feria.test"), "/api/works/mine");
        Assert.Equal(3, Assert.Single(mine).GetProperty("queuePosition").GetInt32());
        Assert.Equal(3, (await (await (await _api.LoginAsync("autor2@feria.test")).GetAsync($"/api/works/{third}")).JsonAsync()).GetProperty("queuePosition").GetInt32());

        (await _professor.PostAsync($"/api/reviews/{first}/start", null)).EnsureSuccessStatusCode();
        Assert.Equal([null, 1, 2], await PositionsAsync());   // the one in review has none; the others move up
    }

    // ---- B4: sign-up ----

    [Fact]
    public async Task Anyone_can_sign_up_and_then_sign_in_with_no_roles()
    {
        var anonymous = _api.NewClient();

        var created = await anonymous.PostAsJsonAsync("/api/auth/register", new { fullName = "Nueva Persona", email = "nueva@feria.test", password = ApiFactory.Password });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/auth/me")).StatusCode);   // it does not sign them in

        var client = await _api.LoginAsync("nueva@feria.test");
        var me = await (await client.GetAsync("/api/auth/me")).JsonAsync();
        Assert.Equal("Nueva Persona", me.GetProperty("fullName").GetString());
        Assert.False(me.GetProperty("isSuperAdmin").GetBoolean());
        Assert.Empty(me.GetProperty("eventRoles").EnumerateArray());

        var duplicate = await anonymous.PostAsJsonAsync("/api/auth/register", new { fullName = "Otra", email = "nueva@feria.test", password = ApiFactory.Password });
        Assert.Equal("A user with this email already exists.", await duplicate.ProblemDetailAsync());
        var weak = await anonymous.PostAsJsonAsync("/api/auth/register", new { fullName = "Débil", email = "debil@feria.test", password = "123" });
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        var noName = await anonymous.PostAsJsonAsync("/api/auth/register", new { fullName = "", email = "sin@feria.test", password = ApiFactory.Password });
        Assert.Equal("Full name is required.", await noName.ProblemDetailAsync());
    }

    [Fact]
    public async Task Sign_up_is_limited_per_address()
    {
        var anonymous = _api.NewClient();
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 12; i++)
            statuses.Add((await anonymous.PostAsJsonAsync("/api/auth/register", new { fullName = "Persona", email = $"p{i}@feria.test", password = ApiFactory.Password })).StatusCode);

        Assert.Equal(10, statuses.Count(s => s == HttpStatusCode.Created));
        Assert.Equal(2, statuses.Count(s => s == HttpStatusCode.TooManyRequests));
    }

    // ---- B5: certificate template ----

    [Fact]
    public async Task The_certificate_uses_the_template_of_the_event_and_unknown_placeholders_are_rejected()
    {
        var eventId = await EventAsync(closed: true);
        var attendee = await _api.CreateUserAsync("asistente@feria.test", "Asistente");
        await _api.RegisterAsync(eventId, attendee, attended: true);
        var attendeeClient = await _api.LoginAsync("asistente@feria.test");
        var url = $"/api/events/{eventId}/certificate-template";

        var initial = await (await _admin.GetAsync(url)).JsonAsync();
        Assert.True(initial.GetProperty("isDefault").GetBoolean());
        Assert.True(await (await attendeeClient.GetAsync($"/api/certificates/events/{eventId}/Attendance/pdf")).IsPdfAsync());   // as before

        var bad = await _admin.PutAsJsonAsync(url, new { title = "CERTIFICADO", body = "Hola {apellido}", signerName = "Rectora", signerRole = "Universidad" });
        Assert.Equal("The placeholder {apellido} is not known.", await bad.ProblemDetailAsync());
        Assert.True((await (await _admin.GetAsync(url)).JsonAsync()).GetProperty("isDefault").GetBoolean());

        var saved = await _admin.PutAsJsonAsync(url, new { title = "DIPLOMA", body = "{nombre} participó en {feria} ({tipo}, {fecha}).", signerName = "Rectora", signerRole = "Universidad" });
        Assert.Equal(HttpStatusCode.NoContent, saved.StatusCode);
        var stored = await (await _admin.GetAsync(url)).JsonAsync();
        Assert.False(stored.GetProperty("isDefault").GetBoolean());
        Assert.Equal("DIPLOMA", stored.GetProperty("title").GetString());
        Assert.True(await (await attendeeClient.GetAsync($"/api/certificates/events/{eventId}/Attendance/pdf")).IsPdfAsync());
        Assert.Equal(HttpStatusCode.Forbidden, (await attendeeClient.GetAsync(url)).StatusCode);
    }
}
