using System.Reflection;
using FeriaAcademica.Domain.Common;
using FeriaAcademica.Domain.Events;
using FeriaAcademica.Domain.Works;

namespace FeriaAcademica.Domain.Tests;

/// <summary>The rules added with the pending-work document: event state checks, per-stage timeline validation, Colombian days, new states.</summary>
public class PendingRulesTests
{
    private static readonly DateTime Start = new(2027, 1, 1, 13, 0, 0, DateTimeKind.Utc);

    private static AcademicEvent NewEvent() => AcademicEvent.Create(Guid.NewGuid(), "Feria", Guid.NewGuid());
    private static AcademicEvent Published()
    {
        var e = NewEvent().WithRequiredStages(Start);
        e.Publish();
        return e;
    }

    private static void SetStart(AcademicEvent e, StageType type, DateTime start) =>
        typeof(EventStage).GetProperty(nameof(EventStage.StartDate))!.SetValue(e.Stages.Single(s => s.Type == type), start);

    // ---- works, reviews and invitations depend on the state of the event ----

    [Fact]
    public void Works_are_accepted_only_by_a_published_event_whose_reception_has_started()
    {
        var published = Published();
        var receptionStart = published.SubmissionOpensAt!.Value;

        published.EnsureAcceptsWorks(receptionStart);
        Assert.Equal("The reception stage has not started yet.", Assert.Throws<DomainException>(() => published.EnsureAcceptsWorks(receptionStart.AddMinutes(-1))).Message);

        var configuration = NewEvent().WithRequiredStages(Start);
        Assert.Equal("An event in state Configuration does not accept works.", Assert.Throws<DomainException>(() => configuration.EnsureAcceptsWorks(Start.AddDays(10))).Message);

        var closed = Published();
        closed.Close();
        Assert.Equal("An event in state Closed does not accept works.", Assert.Throws<DomainException>(() => closed.EnsureAcceptsWorks(Start.AddDays(10))).Message);

        var cancelled = NewEvent();
        cancelled.Cancel("No budget.");
        Assert.Equal("An event in state Cancelled does not accept works.", Assert.Throws<DomainException>(() => cancelled.EnsureAcceptsWorks(Start.AddDays(10))).Message);
    }

    [Fact]
    public void Reviews_need_a_published_or_in_progress_event()
    {
        Published().EnsureAcceptsReviews(Start);
        var closed = Published();
        closed.Close();
        Assert.Equal("An event in state Closed does not accept reviews.", Assert.Throws<DomainException>(() => closed.EnsureAcceptsReviews(Start)).Message);
        Assert.Equal("An event in state Configuration does not accept reviews.", Assert.Throws<DomainException>(() => NewEvent().EnsureAcceptsReviews(Start)).Message);
    }

    [Fact]
    public void Invitations_are_accepted_in_configuration_and_while_live_but_not_after()
    {
        NewEvent().EnsureAcceptsInvitations();
        Published().EnsureAcceptsInvitations();
        var closed = Published();
        closed.Close();
        Assert.Equal("An event in state Closed does not accept invitations.", Assert.Throws<DomainException>(closed.EnsureAcceptsInvitations).Message);
        var cancelled = NewEvent();
        cancelled.Cancel("x");
        Assert.Throws<DomainException>(cancelled.EnsureAcceptsInvitations);
    }

    [Fact]
    public void CanSendBack_is_false_when_the_event_is_not_live()
    {
        var now = Start;
        Assert.True(Work.CanSendBack(now, null, eventIsLive: true));
        Assert.False(Work.CanSendBack(now, null, eventIsLive: false));
        Assert.False(Work.CanSendBack(now, now.AddMinutes(-1), eventIsLive: true));
    }

    // ---- a returned work needs new files ----

    [Fact]
    public void A_work_sent_back_cannot_be_resubmitted_without_files_of_the_new_attempt()
    {
        var author = Guid.NewGuid();
        var professor = Guid.NewGuid();
        var work = Work.Create(Guid.NewGuid(), professor, "Title", null, 3, author, Start);
        work.AddArtifact(ArtifactType.Document, "https://files.test/1.pdf", null, Start);
        work.Submit(author, Start);
        work.StartReview(professor, Start);
        work.SendBack(professor, "Fix it.", Start);

        var error = Assert.Throws<DomainException>(() => work.Submit(author, Start.AddMinutes(1)));
        Assert.Equal("A work needs at least one artifact to be submitted.", error.Message);

        work.AddArtifact(ArtifactType.Document, "https://files.test/2.pdf", null, Start);
        work.Submit(author, Start.AddMinutes(2));
        Assert.Equal(WorkStatus.Submitted, work.Status);
    }

    // ---- stages: only the rules of the changed stage are checked ----

    [Fact]
    public void A_timeline_with_two_broken_rules_can_be_fixed_one_stage_at_a_time()
    {
        var e = NewEvent().WithRequiredStages(Start);
        e.ScheduleStage(StageType.Nomination, Start.AddDays(5), Start.AddDays(10));
        var receptionStart = e.Stages.Single(s => s.Type == StageType.Reception).StartDate!.Value;
        SetStart(e, StageType.Nomination, receptionStart.AddDays(-2));   // as old data left it
        SetStart(e, StageType.Admission, receptionStart.AddDays(2));

        // An unrelated stage can be changed although two rules are broken.
        e.RescheduleStage(StageType.Results, Start.AddDays(33), Start.AddDays(34));
        // Each broken rule is fixed on its own; the other one stays broken and only blocks changes to its own stages.
        e.RescheduleStage(StageType.Nomination, receptionStart, null);
        Assert.Equal("Admission.start must be the same day as Reception.start.",
            Assert.Throws<DomainException>(() => e.RescheduleStage(StageType.Reception, receptionStart.AddHours(1), null)).Message);
        e.RescheduleStage(StageType.Admission, receptionStart, null);
    }

    [Fact]
    public void Several_stages_can_move_together_and_the_rules_are_checked_at_the_end()
    {
        var e = NewEvent().WithRequiredStages(Start);
        e.ScheduleStage(StageType.Nomination, Start.AddDays(5), Start.AddDays(10));
        var day = Start.AddDays(7);

        e.ScheduleStages([
            (StageType.Reception, day, Start.AddDays(20)),
            (StageType.Nomination, day, Start.AddDays(10)),
            (StageType.Admission, day, Start.AddDays(23)),
        ]);

        Assert.Equal(day, e.Stages.Single(s => s.Type == StageType.Admission).StartDate);
        Assert.Throws<DomainException>(() => e.ScheduleStages([(StageType.Reception, day.AddDays(1), Start.AddDays(20))]));   // Admission and Nomination would no longer start the same day
    }

    [Fact]
    public void A_repeated_stage_in_a_batch_is_rejected()
    {
        var e = NewEvent();
        var error = Assert.Throws<DomainException>(() => e.ScheduleStages([(StageType.Reception, Start, Start.AddDays(1)), (StageType.Reception, Start, Start.AddDays(2))]));
        Assert.Equal("The Reception stage appears more than once.", error.Message);
    }

    [Fact]
    public void The_same_day_rules_use_the_colombian_day()
    {
        var e = NewEvent();
        e.ScheduleStage(StageType.Reception, new DateTime(2027, 11, 1, 13, 0, 0, DateTimeKind.Utc), new DateTime(2027, 12, 1, 13, 0, 0, DateTimeKind.Utc));
        // 1 Nov 8:00 p.m. in Colombia is 2 Nov 01:00 UTC: still the same day for the people running the fair.
        e.ScheduleStage(StageType.Nomination, new DateTime(2027, 11, 2, 1, 0, 0, DateTimeKind.Utc), new DateTime(2027, 11, 20, 13, 0, 0, DateTimeKind.Utc));
        Assert.Throws<DomainException>(() => e.ScheduleStage(StageType.Admission, new DateTime(2027, 11, 2, 13, 0, 0, DateTimeKind.Utc), new DateTime(2027, 12, 5, 13, 0, 0, DateTimeKind.Utc)));

        var early = NewEvent();
        early.ScheduleStage(StageType.Reception, new DateTime(2027, 11, 1, 4, 0, 0, DateTimeKind.Utc), new DateTime(2027, 12, 1, 13, 0, 0, DateTimeKind.Utc));   // 31 Oct 11 p.m. in Colombia
        Assert.Throws<DomainException>(() => early.ScheduleStage(StageType.Nomination, new DateTime(2027, 11, 1, 13, 0, 0, DateTimeKind.Utc), new DateTime(2027, 11, 20, 13, 0, 0, DateTimeKind.Utc)));
    }

    // ---- states ----

    [Fact]
    public void Cancelling_needs_a_reason_and_an_allowed_state()
    {
        Assert.Equal("A cancellation reason is required.", Assert.Throws<DomainException>(() => NewEvent().Cancel("  ")).Message);
        Assert.Equal("The cancellation reason can have at most 500 characters.", Assert.Throws<DomainException>(() => NewEvent().Cancel(new string('x', 501))).Message);

        var e = Published();
        e.Cancel("  Not enough people. ");
        Assert.Equal(EventStatus.Cancelled, e.Status);
        Assert.Equal("Not enough people.", e.CancellationReason);
        Assert.Equal("An event in state Cancelled cannot be cancelled.", Assert.Throws<DomainException>(() => e.Cancel("again")).Message);

        var closed = Published();
        closed.Close();
        Assert.Equal("An event in state Closed cannot be cancelled.", Assert.Throws<DomainException>(() => closed.Cancel("late")).Message);
    }

    [Fact]
    public void Only_a_closed_event_can_be_archived()
    {
        var e = Published();
        Assert.Equal("Only a closed event can be archived.", Assert.Throws<DomainException>(e.Archive).Message);
        e.Close();
        e.Archive();
        Assert.Equal(EventStatus.Archived, e.Status);
    }

    [Fact]
    public void A_published_event_is_in_progress_while_its_event_stage_is_open()
    {
        var e = Published();
        var stage = e.Stages.Single(s => s.Type == StageType.Event);
        Assert.Equal(EventStatus.Published, e.StatusAt(stage.StartDate!.Value.AddMinutes(-1)));
        Assert.Equal(EventStatus.InProgress, e.StatusAt(stage.StartDate!.Value));
        Assert.Equal(EventStatus.Published, e.StatusAt(stage.EndDate!.Value));
        e.EnsureIsLive();   // in progress counts as live
    }

    [Fact]
    public void The_dates_of_the_fair_are_those_of_its_event_stage()
    {
        var e = Published();
        var stage = e.Stages.Single(s => s.Type == StageType.Event);
        Assert.Equal(stage.StartDate, e.StartDate);
        Assert.Equal(stage.EndDate, e.EndDate);
        Assert.NotEqual(e.Stages.Min(s => s.StartDate), e.StartDate);
    }

    // ---- evaluation window ----

    [Fact]
    public void The_evaluation_is_open_while_its_stage_is_open_whatever_the_state_of_the_fair()
    {
        var s = Start;
        var e = s.AddDays(1);
        Assert.True(AcademicEvent.IsEvaluationOpen(EventStatus.Published, s, e, s.AddHours(1)));
        Assert.False(AcademicEvent.IsEvaluationOpen(EventStatus.Published, s, e, s.AddMinutes(-1)));
        Assert.False(AcademicEvent.IsEvaluationOpen(EventStatus.Closed, s, e, e));   // the stage is over even if the fair is closed
        Assert.False(AcademicEvent.IsEvaluationOpen(EventStatus.Configuration, s, e, s.AddHours(1)));
        Assert.False(AcademicEvent.IsEvaluationOpen(EventStatus.Cancelled, s, e, s.AddHours(1)));
    }

    [Fact]
    public void Without_dates_for_the_evaluation_only_a_closed_fair_is_evaluated()
    {
        Assert.False(AcademicEvent.IsEvaluationOpen(EventStatus.Published, null, null, Start));
        Assert.True(AcademicEvent.IsEvaluationOpen(EventStatus.Closed, null, null, Start));
        Assert.True(AcademicEvent.IsEvaluationOpen(EventStatus.Archived, null, null, Start));
    }

    // ---- certificate template ----

    [Fact]
    public void A_certificate_template_fills_known_placeholders_and_rejects_unknown_ones()
    {
        var template = CertificateTemplate.Create(Guid.NewGuid(), "CERTIFICADO", "{nombre} en {feria}", " Ana ", null);
        Assert.Equal("Ana", template.SignerName);
        Assert.Equal("Luis en Feria", CertificateTemplate.Fill(template.Body, new Dictionary<string, string> { ["nombre"] = "Luis", ["feria"] = "Feria" }));

        var error = Assert.Throws<DomainException>(() => CertificateTemplate.Create(Guid.NewGuid(), "T", "Hola {apellido}", null, null));
        Assert.Equal("The placeholder {apellido} is not known.", error.Message);
        Assert.Throws<DomainException>(() => CertificateTemplate.Create(Guid.NewGuid(), " ", "body", null, null));
    }
}
