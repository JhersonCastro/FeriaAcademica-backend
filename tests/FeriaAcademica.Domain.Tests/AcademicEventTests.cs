using FeriaAcademica.Domain.Common;
using FeriaAcademica.Domain.Events;

namespace FeriaAcademica.Domain.Tests;

/// <summary>Executable specification of the event stage scheduling rules.</summary>
public class AcademicEventTests
{
    private static readonly DateTime T0 = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static AcademicEvent NewEvent() => AcademicEvent.Create(Guid.NewGuid(), "Feria 2026", Guid.NewGuid());

    [Fact]
    public void SubmissionDeadline_is_the_end_of_the_Reception_stage()
    {
        var academicEvent = NewEvent();
        academicEvent.ScheduleStage(StageType.Call, T0, T0.AddDays(3));
        academicEvent.ScheduleStage(StageType.Reception, T0, T0.AddDays(10));

        Assert.Equal(T0.AddDays(10), academicEvent.SubmissionDeadline);
    }

    [Fact]
    public void SubmissionDeadline_is_null_when_Reception_has_no_dates()
    {
        var academicEvent = NewEvent();
        academicEvent.AddStage(StageType.Reception, active: true);

        Assert.Null(academicEvent.SubmissionDeadline);
    }

    [Fact]
    public void ScheduleStage_adds_the_stage_when_it_is_missing()
    {
        var academicEvent = NewEvent();

        academicEvent.ScheduleStage(StageType.Reception, T0, T0.AddDays(10));

        var stage = Assert.Single(academicEvent.Stages);
        Assert.Equal(StageType.Reception, stage.Type);
        Assert.Equal(StageStatus.Scheduled, stage.Status);
    }

    [Fact]
    public void ScheduleStage_requires_the_end_to_be_after_the_start()
    {
        var academicEvent = NewEvent();
        Assert.Throws<DomainException>(() => academicEvent.ScheduleStage(StageType.Reception, T0, T0));
    }

    [Fact]
    public void ScheduleStage_puts_a_disabled_stage_back_in_the_timeline()
    {
        var academicEvent = NewEvent();
        academicEvent.AddStage(StageType.Reception, active: false);

        academicEvent.ScheduleStage(StageType.Reception, T0, T0.AddDays(10));

        var stage = Assert.Single(academicEvent.Stages);
        Assert.Equal((StageStatus.Scheduled, T0, T0.AddDays(10)), (stage.Status, stage.StartDate, stage.EndDate));
    }

    [Fact]
    public void RemoveStage_disables_the_stage_and_forgets_its_dates()
    {
        var academicEvent = NewEvent();
        academicEvent.ScheduleStage(StageType.Call, T0, T0.AddDays(3));
        academicEvent.ScheduleStage(StageType.Reception, T0, T0.AddDays(10));

        academicEvent.RemoveStage(StageType.Reception);

        var stage = academicEvent.Stages.Single(s => s.Type == StageType.Reception);
        Assert.Equal((StageStatus.Disabled, (DateTime?)null, (DateTime?)null), (stage.Status, stage.StartDate, stage.EndDate));
        Assert.Null(academicEvent.SubmissionDeadline);
    }

    [Fact]
    public void A_removed_stage_can_be_scheduled_again()
    {
        var academicEvent = NewEvent();
        academicEvent.ScheduleStage(StageType.Reception, T0, T0.AddDays(10));
        academicEvent.RemoveStage(StageType.Reception);

        academicEvent.ScheduleStage(StageType.Reception, T0.AddDays(1), T0.AddDays(20));

        Assert.Equal(T0.AddDays(20), academicEvent.SubmissionDeadline);
    }

    [Fact]
    public void RemoveStage_rejects_a_stage_that_is_not_in_the_timeline()
    {
        var academicEvent = NewEvent();
        academicEvent.AddStage(StageType.Reception, active: false);

        Assert.Throws<DomainException>(() => academicEvent.RemoveStage(StageType.Call));        // never added
        Assert.Throws<DomainException>(() => academicEvent.RemoveStage(StageType.Reception));   // already disabled
    }

    [Fact]
    public void A_published_event_cannot_lose_a_required_stage_but_can_lose_an_optional_one()
    {
        var academicEvent = NewEvent();
        academicEvent.ScheduleStage(StageType.Call, T0, T0.AddDays(3));
        academicEvent.WithRequiredStages(T0).Publish();

        academicEvent.RemoveStage(StageType.Call);
        var ex = Assert.Throws<DomainException>(() => academicEvent.RemoveStage(StageType.Reception));

        Assert.Equal("A required stage cannot be removed from a published event.", ex.Message);
    }

    [Fact]
    public void An_event_in_configuration_can_remove_a_required_stage()
    {
        var academicEvent = NewEvent().WithRequiredStages(T0);

        academicEvent.RemoveStage(StageType.Reception);

        Assert.DoesNotContain(academicEvent.Stages, s => s.Type == StageType.Reception && s.Status != StageStatus.Disabled);
    }

    [Fact]
    public void An_event_cannot_be_published_without_its_required_stages()
    {
        var academicEvent = NewEvent();
        academicEvent.ScheduleStage(StageType.Configuration, T0, T0.AddDays(10));

        var ex = Assert.Throws<DomainException>(() => academicEvent.Publish());

        Assert.Equal("The event cannot be published without its required stages: Reception, Admission, Event, Evaluation, Results, Publication.", ex.Message);
        Assert.Equal(EventStatus.Configuration, academicEvent.Status);
    }

    [Fact]
    public void An_event_with_every_required_stage_can_be_published_without_the_optional_ones()
    {
        var academicEvent = NewEvent().WithRequiredStages(T0);

        academicEvent.Publish();

        Assert.Equal(EventStatus.Published, academicEvent.Status);
    }

    [Fact]
    public void A_required_stage_that_is_removed_or_has_no_dates_counts_as_missing()
    {
        var removed = NewEvent().WithRequiredStages(T0);
        removed.RemoveStage(StageType.Reception);
        Assert.EndsWith("required stages: Reception.", Assert.Throws<DomainException>(() => removed.Publish()).Message);

        var undated = NewEvent();
        undated.AddStage(StageType.Reception, active: true);
        undated.ScheduleStage(StageType.Configuration, T0, T0.AddDays(60));
        undated.ScheduleStage(StageType.Admission, T0.AddDays(5), T0.AddDays(23));
        undated.ScheduleStage(StageType.Event, T0.AddDays(30), T0.AddDays(32));
        undated.ScheduleStage(StageType.Evaluation, T0.AddDays(30), T0.AddDays(32));
        undated.ScheduleStage(StageType.Results, T0.AddDays(32), T0.AddDays(34));
        undated.ScheduleStage(StageType.Publication, T0.AddDays(34), T0.AddDays(35));
        Assert.EndsWith("required stages: Reception.", Assert.Throws<DomainException>(() => undated.Publish()).Message);
    }

    [Fact]
    public void An_event_in_configuration_can_remove_all_its_stages()
    {
        var academicEvent = NewEvent();
        academicEvent.ScheduleStage(StageType.Call, T0, T0.AddDays(3));

        academicEvent.RemoveStage(StageType.Call);

        Assert.All(academicEvent.Stages, s => Assert.Equal(StageStatus.Disabled, s.Status));
    }

    [Fact]
    public void The_stages_of_a_closed_event_cannot_be_removed()
    {
        var academicEvent = NewEvent();
        academicEvent.ScheduleStage(StageType.Call, T0, T0.AddDays(3));
        academicEvent.WithRequiredStages(T0).Publish();
        academicEvent.Close();

        Assert.Throws<DomainException>(() => academicEvent.RemoveStage(StageType.Call));
    }

    [Fact]
    public void An_event_without_dated_stages_has_no_dates()
    {
        var academicEvent = NewEvent();
        academicEvent.AddStage(StageType.Reception, active: true);

        Assert.Null(academicEvent.StartDate);
        Assert.Null(academicEvent.EndDate);
    }

    [Fact]
    public void The_dates_of_an_event_are_the_earliest_start_and_the_latest_end_of_its_stages()
    {
        var academicEvent = NewEvent();
        academicEvent.ScheduleStage(StageType.Reception, T0.AddDays(5), T0.AddDays(10));
        academicEvent.ScheduleStage(StageType.Call, T0, T0.AddDays(3));
        academicEvent.ScheduleStage(StageType.Evaluation, T0.AddDays(11), T0.AddDays(30));

        Assert.Equal(T0, academicEvent.StartDate);
        Assert.Equal(T0.AddDays(30), academicEvent.EndDate);
    }

    [Fact]
    public void Removing_the_stage_that_marked_an_end_recalculates_the_dates()
    {
        var academicEvent = NewEvent();
        academicEvent.ScheduleStage(StageType.Call, T0, T0.AddDays(3));
        academicEvent.ScheduleStage(StageType.Reception, T0.AddDays(5), T0.AddDays(10));

        academicEvent.RemoveStage(StageType.Call);
        Assert.Equal((T0.AddDays(5), T0.AddDays(10)), (academicEvent.StartDate, academicEvent.EndDate));

        academicEvent.RemoveStage(StageType.Reception);
        Assert.Null(academicEvent.StartDate);
        Assert.Null(academicEvent.EndDate);
    }

    [Fact]
    public void Rescheduling_a_stage_moves_the_dates_of_the_event()
    {
        var academicEvent = NewEvent();
        academicEvent.ScheduleStage(StageType.Reception, T0, T0.AddDays(10));

        academicEvent.ScheduleStage(StageType.Reception, T0.AddDays(2), T0.AddDays(12));

        Assert.Equal((T0.AddDays(2), T0.AddDays(12)), (academicEvent.StartDate, academicEvent.EndDate));
    }

    private static EventStage ScheduledStage()
    {
        var academicEvent = NewEvent();
        academicEvent.ScheduleStage(StageType.Reception, T0, T0.AddDays(10));
        return academicEvent.Stages.Single();
    }

    [Theory]
    [InlineData(-1, StageStatus.Scheduled)]   // a day before it starts
    [InlineData(0, StageStatus.Open)]         // exactly when it starts
    [InlineData(5, StageStatus.Open)]
    [InlineData(10, StageStatus.Closed)]      // exactly when it ends
    [InlineData(30, StageStatus.Closed)]
    public void A_stage_is_Scheduled_Open_or_Closed_depending_on_the_time(int daysFromStart, StageStatus expected) =>
        Assert.Equal(expected, ScheduledStage().StatusAt(T0.AddDays(daysFromStart)));

    [Fact]
    public void A_stage_without_dates_stays_Scheduled()
    {
        var academicEvent = NewEvent();
        var stage = academicEvent.AddStage(StageType.Reception, active: true);

        Assert.Equal(StageStatus.Scheduled, stage.StatusAt(T0.AddYears(5)));
    }

    [Fact]
    public void A_removed_stage_stays_Disabled_whatever_the_time()
    {
        var academicEvent = NewEvent();
        academicEvent.ScheduleStage(StageType.Reception, T0, T0.AddDays(10));
        academicEvent.RemoveStage(StageType.Reception);

        Assert.Equal(StageStatus.Disabled, academicEvent.Stages.Single().StatusAt(T0.AddDays(5)));
    }
}
