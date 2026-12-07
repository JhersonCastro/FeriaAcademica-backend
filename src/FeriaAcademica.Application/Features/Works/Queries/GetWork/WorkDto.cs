namespace FeriaAcademica.Application.Features.Works.Queries.GetWork;

public sealed record WorkDto(
    Guid Id, Guid ParticipationId, Guid EventId, string EventName, Guid ProfessorId, string Title, string? Summary, string Status,
    int CurrentAttempt, int RejectionCount, int MaxRejections, DateTime? SubmittedAt, DateTime? SubmissionDeadline,
    string? Closure, string? ClosureReason, DateTime? ClosedAt,
    IReadOnlyList<WorkArtifactDto> Artifacts, IReadOnlyList<WorkReviewDto> Reviews, string EventStatus, int? QueuePosition);

/// <summary>Every artifact of every attempt is listed; the ones of <c>CurrentAttempt</c> are the ones being edited, the rest are history.</summary>
public sealed record WorkArtifactDto(Guid Id, string Type, int Version, int Attempt, string? FileUrl, string? LinkUrl, DateTime UploadedAt, bool IsFinal, string? FileName, long? SizeBytes);

/// <summary>The reviewer's decision and feedback on one attempt.</summary>
public sealed record WorkReviewDto(int Attempt, string Result, string? Observations, DateTime? ResolvedAt);
