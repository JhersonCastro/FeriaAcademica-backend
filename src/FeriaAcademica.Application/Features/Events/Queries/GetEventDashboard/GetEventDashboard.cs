using FeriaAcademica.Application.Features.Attendance.Queries.GetAttendanceSummary;
using FeriaAcademica.Domain.Evaluation;
using FeriaAcademica.Domain.Events;
using Mediator;

namespace FeriaAcademica.Application.Features.Events.Queries.GetEventDashboard;

public sealed record GetEventDashboardQuery(Guid EventId) : IQuery<EventDashboardDto?>;

public sealed record EventDashboardDto(Guid EventId, string EventName, CertificateCountsDto Certificates, int Registered, int Attended,
    IReadOnlyList<RankedWorkDto> Ranking, IReadOnlyList<QuestionResultDto> Questions, DateTime GeneratedAt);

/// <summary>Certificates that exist: one is generated the first time its holder downloads it.</summary>
public sealed record CertificateCountsDto(int Attendance, int Participation, int Recognition, int Total);

public sealed record RankedWorkDto(Guid WorkId, string Title, string AuthorName, int? Position, double? JuryScore, double? AttendeeScore,
    double? FinalScore, int JuryCount, int AttendeeCount);

/// <summary>Which result fields are filled depends on <paramref name="Type"/>: Yes/No, Distribution (Scale) or Texts.</summary>
public sealed record QuestionResultDto(Guid Id, string Type, string Text, double? ScaleMin, double? ScaleMax, int Answers,
    int? Yes, int? No, IReadOnlyList<ScaleCountDto>? Distribution, IReadOnlyList<string>? Texts);

public sealed record ScaleCountDto(double Value, int Count);

public sealed record DashboardWork(Guid WorkId, string Title, string AuthorName, DateTime? SubmittedAt, IReadOnlyList<int> JuryScores);
public sealed record DashboardQuestion(Guid Id, CriterionType Type, string Text, double ScaleMin, double ScaleMax);
public sealed record DashboardAnswer(Guid QuestionId, Guid WorkId, Guid EvaluatorId, double? Value, string? Text);
public sealed record DashboardData(IReadOnlyList<DashboardWork> Works, IReadOnlyList<DashboardQuestion> Questions,
    IReadOnlyList<DashboardAnswer> Answers, CertificateCountsDto Certificates);

public interface IDashboardReadModel { Task<DashboardData> GetAsync(Guid eventId, CancellationToken ct); }

internal sealed class GetEventDashboardHandler(IAcademicEventRepository events, IDashboardReadModel dashboard, IAttendanceReadModel attendance)
    : IQueryHandler<GetEventDashboardQuery, EventDashboardDto?>
{
    public async ValueTask<EventDashboardDto?> Handle(GetEventDashboardQuery q, CancellationToken ct)
    {
        var academicEvent = await events.GetAsync(q.EventId, ct);
        if (academicEvent is null) return null;

        var data = await dashboard.GetAsync(q.EventId, ct);
        var people = await attendance.GetSummaryAsync(q.EventId, ct);
        var now = DateTime.UtcNow;

        var questions = data.Questions.ToDictionary(x => x.Id);
        var rated = data.Answers.Where(a => a.Value is not null).ToLookup(a => a.WorkId, a =>
        {
            var question = questions[a.QuestionId];
            return new RatedAnswer(a.EvaluatorId, question.Type, a.Value!.Value, question.ScaleMin, question.ScaleMax);
        });
        var works = data.Works.ToDictionary(w => w.WorkId);
        var ranking = Ranking.Compute(data.Works.Select(w => new WorkScores(w.WorkId, w.SubmittedAt, w.JuryScores, rated[w.WorkId].ToList())),
                academicEvent.JuryWeight, academicEvent.AttendeeWeight, now)
            .Select(r =>
            {
                var work = works[r.WorkId];
                return new RankedWorkDto(r.WorkId, work.Title, work.AuthorName, r.Position, r.JuryScore, r.AttendeeScore,
                    r.Position is null ? null : r.FinalScore, work.JuryScores.Count, rated[r.WorkId].Select(a => a.EvaluatorId).Distinct().Count());
            }).ToList();

        var byQuestion = data.Answers.ToLookup(a => a.QuestionId);
        var results = data.Questions.Select(x =>
        {
            var answers = byQuestion[x.Id].ToList();
            var scale = x.Type == CriterionType.Scale;
            var yesNo = x.Type == CriterionType.YesNo;
            return new QuestionResultDto(x.Id, x.Type.ToString(), x.Text, scale ? x.ScaleMin : null, scale ? x.ScaleMax : null, answers.Count,
                yesNo ? answers.Count(a => a.Value == 1) : null,
                yesNo ? answers.Count(a => a.Value == 0) : null,
                scale ? answers.GroupBy(a => a.Value!.Value).OrderBy(g => g.Key).Select(g => new ScaleCountDto(g.Key, g.Count())).ToList() : null,
                x.Type == CriterionType.Text ? answers.Select(a => a.Text!).ToList() : null);
        }).ToList();

        return new EventDashboardDto(academicEvent.Id, academicEvent.Name, data.Certificates, people.Registered, people.Entered, ranking, results, now);
    }
}
