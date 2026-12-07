namespace FeriaAcademica.Application.Features.Works.Queries.ListAssignedWorks;

public sealed record AssignedWorkDto(
    Guid Id, Guid EventId, string EventName, string Title, string? Summary, string Status,
    int CurrentAttempt, int RejectionCount, int MaxRejections, DateTime? EnqueuedAt, bool CanSendBack, IReadOnlyList<ArtifactDto> Artifacts,
    string EventStatus, int? QueuePosition);

/// <summary>The files and links of the attempt under review (plus the final version, if delivered).</summary>
public sealed record ArtifactDto(Guid Id, string Type, int Version, int Attempt, string? FileUrl, string? LinkUrl, DateTime UploadedAt, string? FileName, long? SizeBytes, bool IsFinal);
