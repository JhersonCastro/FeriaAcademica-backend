using FeriaAcademica.Domain.Common;
using FeriaAcademica.Domain.Events;
using FeriaAcademica.Domain.Works;

namespace FeriaAcademica.Domain.Tests;

/// <summary>Executable specification of the overlapping-stage rules, the required flags and the multi-attempt submissions.</summary>
public class EventTimelineTests
{
    private static readonly DateTime T0 = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static AcademicEvent NewEvent() => AcademicEvent.Create(Guid.NewGuid(), "Feria", Guid.NewGuid());

    private static AcademicEvent FullTimeline()
    {
        var e = NewEvent();
        e.ScheduleStage(StageType.Configuration, T0, T0.AddDays(60));
        e.ScheduleStage(StageType.Call, T0, T0.AddDays(10));
        e.ScheduleStage(StageType.Nomination, T0.AddDays(5), T0.AddDays(15));
        e.ScheduleStage(StageType.Reception, T0.AddDays(5), T0.AddDays(20));
        e.ScheduleStage(StageType.Admission, T0.AddDays(5), T0.AddDays(23));
        e.ScheduleStage(StageType.Registration, T0.AddDays(24), T0.AddDays(31));
        e.ScheduleStage(StageType.Event, T0.AddDays(30), T0.AddDays(32));
        e.ScheduleStage(StageType.Evaluation, T0.AddDays(30), T0.AddDays(32));
        e.ScheduleStage(StageType.Results, T0.AddDays(32), T0.AddDays(34));
        e.ScheduleStage(StageType.Publication, T0.AddDays(34), T0.AddDays(35));
        return e;
    }

    [Fact]
    public void A_coherent_overlapping_timeline_is_accepted_and_several_stages_are_open_at_once()
    {
        var e = FullTimeline();

        var open = e.ActiveStagesAt(T0.AddDays(8)).Select(s => s.Type).ToList();

        Assert.Equivalent(new[] { StageType.Configuration, StageType.Call, StageType.Nomination, StageType.Reception, StageType.Admission }, open);
    }

    [Fact]
    public void Call_Nomination_and_Registration_are_optional_and_the_rest_required()
    {
        var e = FullTimeline();

        Assert.Equivalent(new[] { StageType.Call, StageType.Nomination, StageType.Registration },
            e.Stages.Where(s => !s.IsRequired).Select(s => s.Type));
    }

    [Theory]
    [InlineData(StageType.Admission, 5, 20)]       // must end after Reception
    [InlineData(StageType.Admission, 6, 23)]       // must start with Reception
    [InlineData(StageType.Admission, 5, 40)]       // must end before the Event starts
    [InlineData(StageType.Nomination, 5, 21)]      // must end by Reception.end
    [InlineData(StageType.Nomination, 6, 15)]      // must start with Reception
    [InlineData(StageType.Call, 5, 24)]            // must end by Admission.end
    [InlineData(StageType.Registration, 30, 31)]   // must start before the Event
    [InlineData(StageType.Registration, 24, 33)]   // must end by Event.end
    [InlineData(StageType.Evaluation, 31, 32)]     // must start the day the Event starts
    [InlineData(StageType.Evaluation, 30, 33)]     // must end by Event.end
    [InlineData(StageType.Results, 31, 34)]        // must start after Evaluation ends
    [InlineData(StageType.Publication, 33, 36)]    // must start after Results ends
    public void A_stage_that_breaks_a_date_rule_is_refused(StageType type, int startDay, int endDay)
    {
        var e = FullTimeline();

        Assert.Throws<DomainException>(() => e.ScheduleStage(type, T0.AddDays(startDay), T0.AddDays(endDay)));
    }

    [Fact]
    public void Rules_that_involve_a_removed_optional_stage_are_skipped()
    {
        var e = FullTimeline();
        e.RemoveStage(StageType.Nomination);
        e.RemoveStage(StageType.Registration);

        e.ScheduleStage(StageType.Reception, T0.AddDays(5), T0.AddDays(12));   // would break Nomination.end <= Reception.end
        e.ScheduleStage(StageType.Admission, T0.AddDays(5), T0.AddDays(14));
    }

    [Fact]
    public void Registration_needs_the_optional_stage_enabled_and_not_over()
    {
        var e = NewEvent();
        Assert.Throws<DomainException>(() => e.EnsureRegistrationOpen(T0));

        e.ScheduleStage(StageType.Registration, T0, T0.AddDays(5));
        e.EnsureRegistrationOpen(T0.AddDays(1));
        Assert.Throws<DomainException>(() => e.EnsureRegistrationOpen(T0.AddDays(6)));
    }

    private static Work NewInReview()
    {
        var professor = Guid.NewGuid();
        var work = Work.Create(Guid.NewGuid(), professor, "Solar tracker", null, 3, Guid.NewGuid(), T0);
        work.AddArtifact(ArtifactType.Document, "a.pdf", null, T0);
        work.AddArtifact(ArtifactType.Other, null, "https://example.org/x", T0);
        work.Submit(Guid.NewGuid(), T0.AddMinutes(1));
        work.StartReview(professor, T0.AddMinutes(2));
        return work;
    }

    [Fact]
    public void Artifacts_stack_inside_an_attempt_and_keep_their_attempt_as_history()
    {
        var work = NewInReview();
        Assert.All(work.Artifacts, a => Assert.Equal(1, a.Attempt));

        work.SendBack(work.ProfessorId, "Fix it.", T0.AddMinutes(3));
        work.AddArtifact(ArtifactType.Document, "b.pdf", null, T0.AddMinutes(4));

        Assert.Equal(2, work.Artifacts.Count(a => a.Attempt == 1));
        Assert.Single(work.Artifacts, a => a.Attempt == 2);
    }

    [Fact]
    public void An_attempt_holds_at_most_five_items()
    {
        var work = Work.Create(Guid.NewGuid(), Guid.NewGuid(), "T", null, 3, Guid.NewGuid(), T0);
        for (var i = 0; i < Work.MaxArtifactsPerAttempt; i++) work.AddArtifact(ArtifactType.Other, null, $"https://example.org/{i}", T0);

        Assert.Throws<DomainException>(() => work.AddArtifact(ArtifactType.Other, null, "https://example.org/6", T0));
    }

    [Fact]
    public void A_work_cannot_be_sent_back_after_the_reception_deadline_but_can_still_be_approved_or_rejected()
    {
        var deadline = T0.AddDays(1);
        var late = deadline.AddHours(1);

        Assert.False(Work.CanSendBack(late, deadline));
        var work = NewInReview();
        Assert.Throws<DomainException>(() => work.Decide(work.ProfessorId, ReviewDecision.SendBack, "Fix it.", late, deadline));
        work.Decide(work.ProfessorId, ReviewDecision.Approved, null, late, deadline);
        Assert.Equal(WorkStatus.Admitted, work.Status);
    }
}
