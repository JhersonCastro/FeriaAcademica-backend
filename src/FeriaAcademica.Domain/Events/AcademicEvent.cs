using FeriaAcademica.Domain.Common;

namespace FeriaAcademica.Domain.Events;

/// <summary>Lifecycle of an event, from Configuration to Closed, Archived or Cancelled.</summary>
public enum EventStatus { Configuration, Published, InProgress, Closed, Archived, Cancelled }

/// <summary>A fair: its stages, capacity, rejection limit and scoring weights. The end of its Reception stage is the submission deadline for works.</summary>
public sealed class AcademicEvent : Entity
{
    public const string DefaultTieBreakRulesJson = """["jury","attendees","submission_date"]""";

    private readonly List<EventStage> _stages = [];

    public Guid InstitutionId { get; private set; }
    public Guid? TemplateId { get; private set; }   // origin only: the event copies the template, it does not depend on it
    public string Name { get; private set; } = default!;
    public EventStatus Status { get; private set; }
    public string? CancellationReason { get; private set; }
    public int MaxRejections { get; private set; }
    public double JuryWeight { get; private set; }
    public double AttendeeWeight { get; private set; }
    public string TieBreakRulesJson { get; private set; } = DefaultTieBreakRulesJson;
    public Guid CreatedBy { get; private set; }
    public int? Capacity { get; private set; }   // seats for registrations; null means unlimited
    public IReadOnlyCollection<EventStage> Stages => _stages;

    /// <summary>The event starts with its earliest scheduled stage; null while no stage has dates. Removed stages do not count.</summary>
    public DateTime? StartDate => _stages.Where(s => s.Status != StageStatus.Disabled).Min(s => s.StartDate);

    /// <summary>The event ends with its latest scheduled stage; null while no stage has dates. Removed stages do not count.</summary>
    public DateTime? EndDate => _stages.Where(s => s.Status != StageStatus.Disabled).Max(s => s.EndDate);

    /// <summary>Works can be submitted or resubmitted until the reception stage ends; null means no deadline has been set.</summary>
    public DateTime? SubmissionDeadline =>
        _stages.FirstOrDefault(s => s.Type == StageType.Reception && s.Status != StageStatus.Disabled)?.EndDate;

    /// <summary>Certificates are handed out once the event is over.</summary>
    public bool IsFinished => Status is EventStatus.Closed or EventStatus.Archived;

    private AcademicEvent() { } // EF Core

    public static AcademicEvent Create(Guid institutionId, string name, Guid createdBy, Guid? templateId = null,
        int maxRejections = 3, double juryWeight = 0.7, double attendeeWeight = 0.3, int? capacity = null)
    {
        EnsureValidCapacity(capacity);
        if (string.IsNullOrWhiteSpace(name)) throw new DomainException("Name is required.");
        if (maxRejections < 1) throw new DomainException("Max rejections must be at least one.");
        if (Math.Abs(juryWeight + attendeeWeight - 1.0) > 1e-9) throw new DomainException("Jury and attendee weights must add up to 100%.");

        return new AcademicEvent
        {
            InstitutionId = institutionId, TemplateId = templateId, Name = name.Trim(), Status = EventStatus.Configuration,
            MaxRejections = maxRejections, JuryWeight = juryWeight, AttendeeWeight = attendeeWeight, CreatedBy = createdBy,
            Capacity = capacity,
        };
    }

    public EventStage AddStage(StageType type, bool active)
    {
        if (_stages.Any(s => s.Type == type)) throw new DomainException($"The event already has a {type} stage.");
        var stage = EventStage.Create(Id, type, active);
        _stages.Add(stage);
        return stage;
    }

    public void ScheduleStage(StageType type, DateTime startDate, DateTime endDate)
    {
        if (Status is EventStatus.Closed or EventStatus.Archived or EventStatus.Cancelled)
            throw new DomainException($"The stages of an event in state {Status} cannot be rescheduled.");
        var stage = _stages.FirstOrDefault(s => s.Type == type) ?? AddStage(type, active: true);   // scheduling a missing or removed stage adds it back
        stage.Schedule(startDate, endDate);
        EnsureValidTimeline();
    }

    /// <summary>
    /// Changes the start, the end or both of a stage that is in the timeline, keeping the date that is not given.
    /// A stage that has no dates yet needs both.
    /// </summary>
    public void RescheduleStage(StageType type, DateTime? startDate, DateTime? endDate)
    {
        if (Status is EventStatus.Closed or EventStatus.Archived or EventStatus.Cancelled)
            throw new DomainException($"The stages of an event in state {Status} cannot be rescheduled.");
        var stage = _stages.FirstOrDefault(s => s.Type == type && s.Status != StageStatus.Disabled)
            ?? throw new DomainException($"The event has no {type} stage in its timeline.");
        if ((startDate ?? stage.StartDate) is not { } start || (endDate ?? stage.EndDate) is not { } end)
            throw new DomainException($"The {type} stage has no dates yet: give both the start and the end.");
        stage.Schedule(start, end);
        EnsureValidTimeline();
    }

    /// <summary>
    /// Takes a stage out of the timeline (it is disabled, not deleted). Without the Reception stage there is no submission deadline.
    /// Once the event is published its required stages cannot be removed.
    /// </summary>
    public void RemoveStage(StageType type)
    {
        if (Status is EventStatus.Closed or EventStatus.Archived or EventStatus.Cancelled)
            throw new DomainException($"The stages of an event in state {Status} cannot be changed.");
        var stage = _stages.FirstOrDefault(s => s.Type == type && s.Status != StageStatus.Disabled)
            ?? throw new DomainException($"The event has no {type} stage in its timeline.");
        if (Status != EventStatus.Configuration && stage.IsRequired)
            throw new DomainException("A required stage cannot be removed from a published event.");
        stage.Disable();
        EnsureValidTimeline();
    }

    /// <summary>Stages overlap, so several can be open at once; these are all the ones open at <paramref name="now"/>.</summary>
    public IReadOnlyList<EventStage> ActiveStagesAt(DateTime now) => _stages.Where(s => s.StatusAt(now) == StageStatus.Open).ToList();

    /// <summary>Attendees can register only if the event uses the (optional) Registration stage and, when it has dates, it has not ended.</summary>
    public void EnsureRegistrationOpen(DateTime now)
    {
        var stage = _stages.FirstOrDefault(s => s.Type == StageType.Registration && s.Status != StageStatus.Disabled)
            ?? throw new DomainException("This event does not have a Registration stage, so attendees cannot register.");
        if (stage.EndDate is { } end && now >= end) throw new DomainException("The Registration stage is over.");
    }

    // A rule is checked only when both stages are in the timeline with dates, so optional stages that are off never block anything.
    private void EnsureValidTimeline()
    {
        (DateTime Start, DateTime End)? Of(StageType t) =>
            _stages.FirstOrDefault(s => s.Type == t && s.Status != StageStatus.Disabled) is { StartDate: { } a, EndDate: { } b } ? (a, b) : null;
        void Rule(StageType x, StageType y, Func<(DateTime Start, DateTime End), (DateTime Start, DateTime End), bool> ok, string message)
        {
            if (Of(x) is { } a && Of(y) is { } b && !ok(a, b)) throw new DomainException(message);
        }

        Rule(StageType.Call, StageType.Configuration, (c, f) => c.Start >= f.Start, "Call.start must not be before Configuration.start.");
        Rule(StageType.Call, StageType.Admission, (c, a) => c.End <= a.End, "Call.end must be on or before Admission.end.");
        Rule(StageType.Nomination, StageType.Reception, (n, r) => n.Start.Date == r.Start.Date, "Nomination.start must be the same day as Reception.start.");
        Rule(StageType.Nomination, StageType.Reception, (n, r) => n.End <= r.End, "Nomination.end must be on or before Reception.end.");
        Rule(StageType.Admission, StageType.Reception, (a, r) => a.Start.Date == r.Start.Date, "Admission.start must be the same day as Reception.start.");
        Rule(StageType.Admission, StageType.Reception, (a, r) => a.End > r.End, "Admission.end must be after Reception.end, so reviewers can read last-minute works.");
        Rule(StageType.Admission, StageType.Event, (a, e) => a.End <= e.Start, "Admission.end must be on or before Event.start.");
        Rule(StageType.Registration, StageType.Event, (r, e) => r.Start < e.Start, "Registration.start must be before Event.start.");
        Rule(StageType.Registration, StageType.Event, (r, e) => r.End <= e.End, "Registration.end must be on or before Event.end.");
        Rule(StageType.Evaluation, StageType.Event, (v, e) => v.Start.Date == e.Start.Date, "Evaluation.start must be the same day as Event.start.");
        Rule(StageType.Evaluation, StageType.Event, (v, e) => v.End <= e.End, "Evaluation.end must be on or before Event.end.");
        Rule(StageType.Results, StageType.Evaluation, (r, v) => r.Start >= v.End, "Results.start must be on or after Evaluation.end.");
        Rule(StageType.Publication, StageType.Results, (p, r) => p.Start >= r.End, "Publication.start must be on or after Results.end.");
    }

    /// <summary>Changes the seats; it cannot go below the people already registered. Null removes the limit.</summary>
    public void SetCapacity(int? capacity, int registered)
    {
        EnsureValidCapacity(capacity);
        if (capacity < registered) throw new DomainException($"The capacity cannot be lower than the {registered} people already registered.");
        Capacity = capacity;
    }

    /// <summary>A new registration needs a free seat; <paramref name="registered"/> counts only registrations that are not cancelled.</summary>
    public void EnsureHasRoom(int registered)
    {
        if (Capacity is { } capacity && registered >= capacity) throw new DomainException("The event is full: there are no seats left.");
    }

    private static void EnsureValidCapacity(int? capacity)
    {
        if (capacity < 1) throw new DomainException("Capacity must be at least one.");
    }

    public void Publish()
    {
        if (Status != EventStatus.Configuration) throw new DomainException($"An event in state {Status} cannot be published.");
        var missing = Enum.GetValues<StageType>()
            .Where(t => EventStage.IsRequiredType(t)
                && !_stages.Any(s => s.Type == t && s.Status != StageStatus.Disabled && s.StartDate is not null && s.EndDate is not null))
            .ToList();
        if (missing.Count > 0)
            throw new DomainException($"The event cannot be published without its required stages: {string.Join(", ", missing)}.");
        Status = EventStatus.Published;
    }

    /// <summary>Ends the event; from then on certificates can be downloaded and registrations are no longer accepted.</summary>
    public void Close()
    {
        if (Status is not (EventStatus.Published or EventStatus.InProgress)) throw new DomainException($"An event in state {Status} cannot be closed.");
        Status = EventStatus.Closed;
    }

    /// <summary>People can register and attendance can be taken only while the event is published or in progress.</summary>
    public void EnsureIsLive()
    {
        if (Status is not (EventStatus.Published or EventStatus.InProgress))
            throw new DomainException($"An event in state {Status} does not accept registrations or attendance.");
    }
}
