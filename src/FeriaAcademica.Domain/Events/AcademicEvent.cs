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

    /// <summary>The days of the fair are those of its Event stage; without it, the earliest scheduled stage. Null while no stage has dates. Removed stages do not count.</summary>
    public DateTime? StartDate => ActiveStage(StageType.Event)?.StartDate ?? _stages.Where(s => s.Status != StageStatus.Disabled).Min(s => s.StartDate);

    /// <summary>The end of the Event stage; without it, the latest scheduled stage. Null while no stage has dates. Removed stages do not count.</summary>
    public DateTime? EndDate => ActiveStage(StageType.Event)?.EndDate ?? _stages.Where(s => s.Status != StageStatus.Disabled).Max(s => s.EndDate);

    private EventStage? ActiveStage(StageType type) => _stages.FirstOrDefault(s => s.Type == type && s.Status != StageStatus.Disabled);

    /// <summary>Works can be created, attached and submitted from the start of the reception stage; null when the event has none.</summary>
    public DateTime? SubmissionOpensAt => ActiveStage(StageType.Reception)?.StartDate;

    /// <summary>Published or in progress: the fair is running, so people can register, submit works, review and so on.</summary>
    public bool IsLive => Status is EventStatus.Published or EventStatus.InProgress;

    /// <summary>
    /// The state to show: a published fair is in progress while its Event stage is open. Only Published is stored; the rest is worked out when read.
    /// </summary>
    public EventStatus StatusAt(DateTime now) => EffectiveStatus(Status, ActiveStage(StageType.Event)?.StartDate, ActiveStage(StageType.Event)?.EndDate, now);

    public static EventStatus EffectiveStatus(EventStatus stored, DateTime? eventStart, DateTime? eventEnd, DateTime now) =>
        stored == EventStatus.Published && eventStart is { } start && eventEnd is { } end && now >= start && now < end ? EventStatus.InProgress : stored;

    /// <summary>
    /// The attendees evaluate while the Evaluation stage is open and the fair is not closed; a fair without dates for it is evaluated once it is closed.
    /// A fair that is not published yet or was cancelled is never evaluated.
    /// </summary>
    public static bool IsEvaluationOpen(EventStatus status, DateTime? evaluationStart, DateTime? evaluationEnd, DateTime now) =>
        evaluationStart is { } start && evaluationEnd is { } end
            ? status is EventStatus.Published or EventStatus.InProgress && now >= start && now < end
            : status is EventStatus.Closed or EventStatus.Archived;

    public bool IsEvaluationOpenAt(DateTime now) =>
        IsEvaluationOpen(Status, ActiveStage(StageType.Evaluation)?.StartDate, ActiveStage(StageType.Evaluation)?.EndDate, now);

    /// <summary>True when the Evaluation stage has dates, so it (and not the closing of the fair) decides when people evaluate.</summary>
    public bool HasEvaluationWindow => ActiveStage(StageType.Evaluation) is { StartDate: not null, EndDate: not null };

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
        EnsureValidTimeline(type);
    }

    /// <summary>
    /// Schedules several stages at once and checks the rules only after all of them are applied, so stages that must move together
    /// (Reception, Nomination and Admission start the same day) can change in one go. A repeated type is rejected.
    /// </summary>
    public void ScheduleStages(IReadOnlyList<(StageType Type, DateTime StartDate, DateTime EndDate)> changes)
    {
        if (Status is EventStatus.Closed or EventStatus.Archived or EventStatus.Cancelled)
            throw new DomainException($"The stages of an event in state {Status} cannot be rescheduled.");
        if (changes.GroupBy(c => c.Type).FirstOrDefault(g => g.Count() > 1) is { } repeated)
            throw new DomainException($"The {repeated.Key} stage appears more than once.");
        foreach (var (type, start, end) in changes)
            (_stages.FirstOrDefault(s => s.Type == type) ?? AddStage(type, active: true)).Schedule(start, end);
        EnsureValidTimeline(changes.Select(c => c.Type).ToArray());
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
        EnsureValidTimeline(type);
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
        EnsureValidTimeline(type);
    }

    /// <summary>Stages overlap, so several can be open at once; these are all the ones open at <paramref name="now"/>.</summary>
    public IReadOnlyList<EventStage> ActiveStagesAt(DateTime now) => _stages.Where(s => s.StatusAt(now) == StageStatus.Open).ToList();

    /// <summary>Attendees can register only if the event uses the (optional) Registration stage and, when it has dates, it has not ended.</summary>
    public void EnsureRegistrationOpen(DateTime now)
    {
        var stage = _stages.FirstOrDefault(s => s.Type == StageType.Registration && s.Status != StageStatus.Disabled)
            ?? throw new DomainException("This event does not have a Registration stage, so attendees cannot register.");
        if (stage.StartDate is { } start && now < start) throw new DomainException("The Registration stage has not started yet.");
        if (stage.EndDate is { } end && now >= end) throw new DomainException("The Registration stage is over.");
    }

    // Colombia is UTC-5 all year, so a fixed offset is enough to tell which day an instant falls on for the people running the fair.
    private static DateTime LocalDay(DateTime utc) => utc.AddHours(-5).Date;

    // A rule is checked only when both stages are in the timeline with dates, so optional stages that are off never block anything.
    // Only the rules that involve one of the stages that changed are checked, so a timeline that was already broken elsewhere can still be fixed one stage at a time.
    private void EnsureValidTimeline(params StageType[] changed)
    {
        (DateTime Start, DateTime End)? Of(StageType t) =>
            _stages.FirstOrDefault(s => s.Type == t && s.Status != StageStatus.Disabled) is { StartDate: { } a, EndDate: { } b } ? (a, b) : null;
        void Rule(StageType x, StageType y, Func<(DateTime Start, DateTime End), (DateTime Start, DateTime End), bool> ok, string message)
        {
            if ((changed.Contains(x) || changed.Contains(y)) && Of(x) is { } a && Of(y) is { } b && !ok(a, b)) throw new DomainException(message);
        }

        Rule(StageType.Call, StageType.Configuration, (c, f) => c.Start >= f.Start, "Call.start must not be before Configuration.start.");
        Rule(StageType.Call, StageType.Admission, (c, a) => c.End <= a.End, "Call.end must be on or before Admission.end.");
        Rule(StageType.Nomination, StageType.Reception, (n, r) => LocalDay(n.Start) == LocalDay(r.Start), "Nomination.start must be the same day as Reception.start.");
        Rule(StageType.Nomination, StageType.Reception, (n, r) => n.End <= r.End, "Nomination.end must be on or before Reception.end.");
        Rule(StageType.Admission, StageType.Reception, (a, r) => LocalDay(a.Start) == LocalDay(r.Start), "Admission.start must be the same day as Reception.start.");
        Rule(StageType.Admission, StageType.Reception, (a, r) => a.End > r.End, "Admission.end must be after Reception.end, so reviewers can read last-minute works.");
        Rule(StageType.Admission, StageType.Event, (a, e) => a.End <= e.Start, "Admission.end must be on or before Event.start.");
        Rule(StageType.Registration, StageType.Event, (r, e) => r.Start < e.Start, "Registration.start must be before Event.start.");
        Rule(StageType.Registration, StageType.Event, (r, e) => r.End <= e.End, "Registration.end must be on or before Event.end.");
        Rule(StageType.Evaluation, StageType.Event, (v, e) => LocalDay(v.Start) == LocalDay(e.Start), "Evaluation.start must be the same day as Event.start.");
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

    /// <summary>Works are created, attached and submitted only while the fair is running and, if it has a Reception stage, once that stage has started.</summary>
    public void EnsureAcceptsWorks(DateTime now)
    {
        if (!IsLive) throw new DomainException($"An event in state {Status} does not accept works.");
        if (SubmissionOpensAt is { } opens && now < opens) throw new DomainException("The reception stage has not started yet.");
    }

    public void EnsureAcceptsReviews(DateTime now)
    {
        if (!IsLive) throw new DomainException($"An event in state {Status} does not accept reviews.");
        if (ActiveStage(StageType.Admission)?.EndDate is { } end && now >= end) throw new DomainException("The admission stage is over.");
    }

    /// <summary>A closed fair still takes it: the participation certificate needs it and is only handed out after closing.</summary>
    public void EnsureAcceptsFinalVersion()
    {
        if (Status is EventStatus.Cancelled or EventStatus.Archived)
            throw new DomainException($"An event in state {Status} does not accept the final version.");
    }

    public void EnsureAcceptsInvitations()
    {
        if (Status is not (EventStatus.Configuration or EventStatus.Published or EventStatus.InProgress))
            throw new DomainException($"An event in state {Status} does not accept invitations.");
    }

    public void Cancel(string? reason)
    {
        if (Status is not (EventStatus.Configuration or EventStatus.Published or EventStatus.InProgress))
            throw new DomainException($"An event in state {Status} cannot be cancelled.");
        if (string.IsNullOrWhiteSpace(reason)) throw new DomainException("A cancellation reason is required.");
        if (reason.Trim().Length > 500) throw new DomainException("The cancellation reason can have at most 500 characters.");
        Status = EventStatus.Cancelled;
        CancellationReason = reason.Trim();
    }

    public void Archive()
    {
        if (Status != EventStatus.Closed) throw new DomainException("Only a closed event can be archived.");
        Status = EventStatus.Archived;
    }

    /// <summary>People can register and attendance can be taken only while the event is published or in progress.</summary>
    public void EnsureIsLive()
    {
        if (Status is not (EventStatus.Published or EventStatus.InProgress))
            throw new DomainException($"An event in state {Status} does not accept registrations or attendance.");
    }
}
