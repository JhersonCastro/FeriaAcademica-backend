using FeriaAcademica.Domain.Common;

namespace FeriaAcademica.Domain.Events;

public enum StageType { Configuration, Call, Nomination, Reception, Admission, Registration, Event, Evaluation, Results, Publication }
/// <summary>A stage is Disabled when the event does not use it; otherwise it is Scheduled, Open or Closed (see <see cref="EventStage.StatusAt"/>).</summary>
public enum StageStatus { Disabled, Scheduled, Open, Closed }

/// <summary>One phase of an event (call, reception, evaluation...) with its dates; it is created and scheduled only through <see cref="AcademicEvent"/>.</summary>
public sealed class EventStage : Entity
{
    public Guid EventId { get; private set; }
    public StageType Type { get; private set; }
    public StageStatus Status { get; private set; }
    public DateTime? StartDate { get; private set; }
    public DateTime? EndDate { get; private set; }

    /// <summary>Position of the stage in a fair's natural sequence, from 1 (Configuration) to 10 (Publication), whatever its dates.</summary>
    public int Order => (int)Type + 1;

    /// <summary>Required stages are the minimum of a fair; Call, Nomination and Registration are optional. Fixed by the type, so nothing is stored.</summary>
    public bool IsRequired => IsRequiredType(Type);

    public static bool IsRequiredType(StageType type) => type is not (StageType.Call or StageType.Nomination or StageType.Registration);

    private EventStage() { } // EF Core

    internal static EventStage Create(Guid eventId, StageType type, bool active) =>
        new() { EventId = eventId, Type = type, Status = active ? StageStatus.Scheduled : StageStatus.Disabled };

    /// <summary>
    /// What the stage is at <paramref name="now"/>: Scheduled before it starts (or while it has no dates), Open from its start until its end,
    /// Closed from its end on. Only Disabled is stored; Open and Closed depend on the time, so they are worked out when read.
    /// </summary>
    public StageStatus StatusAt(DateTime now)
    {
        if (Status == StageStatus.Disabled) return StageStatus.Disabled;
        if (StartDate is not { } start || EndDate is not { } end) return StageStatus.Scheduled;
        if (now < start) return StageStatus.Scheduled;
        return now < end ? StageStatus.Open : StageStatus.Closed;
    }

    public static readonly TimeSpan LongestNotice = TimeSpan.FromDays(3);

    /// <summary>
    /// True during the last stretch of an open stage: three days, or half of the stage when it is shorter than six days,
    /// so a short stage is not announced as closing the moment it opens.
    /// </summary>
    public bool IsClosingSoon(DateTime now)
    {
        if (StatusAt(now) != StageStatus.Open) return false;
        var half = (EndDate!.Value - StartDate!.Value) / 2;
        return EndDate.Value - now <= (half < LongestNotice ? half : LongestNotice);
    }

    /// <summary>Scheduling a disabled stage puts it back in the timeline.</summary>
    internal void Schedule(DateTime startDate, DateTime endDate)
    {
        if (endDate <= startDate) throw new DomainException("A stage must end after it starts.");
        if (Status == StageStatus.Disabled) Status = StageStatus.Scheduled;
        StartDate = startDate;
        EndDate = endDate;
    }

    /// <summary>Takes the stage out of the timeline and forgets its dates; scheduling it again brings it back.</summary>
    internal void Disable()
    {
        Status = StageStatus.Disabled;
        StartDate = null;
        EndDate = null;
    }
}
