using FeriaAcademica.Domain.Common;
using FeriaAcademica.Domain.Events;
using FeriaAcademica.Domain.Works;

namespace FeriaAcademica.Domain.Evaluation;

/// <summary>The score from 1 to 10 a jury member of the fair gives to a work; one per jury member and work.</summary>
public sealed class JuryScore : Entity
{
    public const int Min = 1;
    public const int Max = 10;

    public Guid WorkId { get; private set; }
    public Guid JuryId { get; private set; }
    public int Score { get; private set; }
    public DateTime At { get; private set; }

    private JuryScore() { } // EF Core

    public static JuryScore Create(Guid workId, Guid juryId, int score, DateTime now)
    {
        var result = new JuryScore { WorkId = workId, JuryId = juryId };
        result.Change(score, now);
        return result;
    }

    public void Change(int score, DateTime now)
    {
        if (score is < Min or > Max) throw new DomainException($"The score must be between {Min} and {Max}.");
        Score = score;
        At = now;
    }

    public static void EnsureCanScore(AcademicEvent academicEvent, IReadOnlyCollection<EventRole> eventRoles, Work work, bool isOwnWork, bool isReviewer, DateTime now)
    {
        if (!eventRoles.Contains(EventRole.Jury)) throw new DomainException("Only a jury member of the event can score its works.");
        if (!academicEvent.IsEvaluationOpenAt(now)) throw new DomainException("The evaluation stage is not open.");
        if (isOwnWork) throw new DomainException("You cannot evaluate your own work.");
        if (isReviewer) throw new DomainException("You cannot score a work you reviewed.");
        if (!work.IsEvaluable) throw new DomainException("This work cannot be evaluated.");
    }
}

public interface IJuryScoreRepository
{
    Task<JuryScore?> GetAsync(Guid workId, Guid juryId, CancellationToken ct);
    Task AddAsync(JuryScore score, CancellationToken ct);
}
