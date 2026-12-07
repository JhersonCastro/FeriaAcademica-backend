using FeriaAcademica.Domain.Events;

namespace FeriaAcademica.Domain.Tests;

internal static class TestEvents
{
    /// <summary>Schedules the seven required stages (and none of the optional ones) in a timeline that follows every rule between stages, so the event can be published.</summary>
    public static AcademicEvent WithRequiredStages(this AcademicEvent academicEvent, DateTime start)
    {
        academicEvent.ScheduleStage(StageType.Configuration, start, start.AddDays(60));
        academicEvent.ScheduleStage(StageType.Reception, start.AddDays(5), start.AddDays(20));
        academicEvent.ScheduleStage(StageType.Admission, start.AddDays(5), start.AddDays(23));
        academicEvent.ScheduleStage(StageType.Event, start.AddDays(30), start.AddDays(32));
        academicEvent.ScheduleStage(StageType.Evaluation, start.AddDays(30), start.AddDays(32));
        academicEvent.ScheduleStage(StageType.Results, start.AddDays(32), start.AddDays(34));
        academicEvent.ScheduleStage(StageType.Publication, start.AddDays(34), start.AddDays(35));
        return academicEvent;
    }
}
