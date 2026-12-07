using FeriaAcademica.Domain.Common;
using FeriaAcademica.Domain.Evaluation;
using FeriaAcademica.Domain.Events;

namespace FeriaAcademica.Domain.Tests;

public class RankingAndNoticeTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
    private static RatedAnswer Scale(double value, double max) => new(Guid.NewGuid(), CriterionType.Scale, value, 1, max);

    [Fact]
    public void Attendee_answers_are_put_on_the_jury_scale()
    {
        Assert.Equal(10, Ranking.AttendeeScore([Scale(5, 5)]));
        Assert.Equal(1, Ranking.AttendeeScore([new RatedAnswer(Guid.NewGuid(), CriterionType.YesNo, 0, 0, 1)]));
        Assert.Null(Ranking.AttendeeScore([]));
    }

    [Fact]
    public void The_final_score_weighs_jury_and_attendees_and_unscored_works_come_last()
    {
        var (mixed, juryOnly, none) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var results = Ranking.Compute(
            [new WorkScores(none, Now, [], []), new WorkScores(mixed, Now, [8], [Scale(5, 5)]), new WorkScores(juryOnly, Now, [9, 10], [])], 0.7, 0.3, Now);

        Assert.Equal([juryOnly, mixed, none], results.Select(r => r.WorkId));
        Assert.Equal(8.6, results[1].FinalScore);
        Assert.Null(results[2].Position);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    public void The_jury_scores_from_1_to_10(int score) => Assert.Throws<DomainException>(() => JuryScore.Create(Guid.NewGuid(), Guid.NewGuid(), score, Now));

    [Theory]
    [InlineData(240, 73, false)]  // ten days: not yet
    [InlineData(240, 72, true)]   // ten days: three days before
    [InlineData(48, 25, false)]   // two days: not yet
    [InlineData(48, 24, true)]    // two days: one day before
    [InlineData(6, 3, true)]      // six hours: three hours before
    [InlineData(48, 0, false)]    // already closed
    public void A_stage_is_closing_soon_in_its_last_three_days_or_last_half(int durationHours, int hoursLeft, bool expected)
    {
        var end = Now.AddHours(hoursLeft);
        var academicEvent = AcademicEvent.Create(Guid.NewGuid(), "Feria", Guid.NewGuid());
        academicEvent.ScheduleStage(StageType.Reception, end.AddHours(-durationHours), end);

        Assert.Equal(expected, academicEvent.Stages.Single().IsClosingSoon(Now));
    }
}
