namespace FeriaAcademica.Application.Features.Events.Queries.ListEvents;

/// <param name="Status">A published fair is reported as InProgress while its Event stage is open.</param>
/// <param name="StartDate">The start of the Event stage; without it, the earliest stage. <c>EndDate</c> likewise.</param>
/// <param name="SubmissionOpensAt">Start of the reception stage; null when there is none.</param>
/// <param name="SubmissionDeadline">End of the reception stage: works cannot be created, attached, submitted or withdrawn after it. Null when none is set.</param>
public sealed record EventDto(
    Guid Id, Guid InstitutionId, string Name, string Status, DateTime? StartDate, DateTime? EndDate, int? Capacity, int Registered, int? AvailableSeats,
    DateTime? SubmissionDeadline, DateTime? SubmissionOpensAt, string? CancellationReason);
