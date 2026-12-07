namespace FeriaAcademica.Domain.Evaluation;

/// <summary>A numeric answer of an attendee together with the scale of its question.</summary>
public sealed record RatedAnswer(Guid EvaluatorId, CriterionType Type, double Value, double ScaleMin, double ScaleMax);

public sealed record WorkScores(Guid WorkId, DateTime? SubmittedAt, IReadOnlyList<int> Jury, IReadOnlyList<RatedAnswer> Attendees);

/// <summary>Orders the works of a fair. Everything is on the jury's 1 to 10 scale.</summary>
public static class Ranking
{
    /// <summary>Scale answers are stretched to 1..10, yes is 10 and no is 1; each person weighs the same however many questions they answered.</summary>
    public static double? AttendeeScore(IReadOnlyList<RatedAnswer> answers) =>
        answers.Count == 0 ? null : answers.GroupBy(a => a.EvaluatorId).Average(g => g.Average(Normalize));

    private static double Normalize(RatedAnswer a)
    {
        var (min, max) = a.Type == CriterionType.YesNo ? (0d, 1d) : (a.ScaleMin, a.ScaleMax);
        return JuryScore.Min + (JuryScore.Max - JuryScore.Min) * (a.Value - min) / (max - min);
    }

    /// <summary>
    /// The final score mixes jury and attendees with the weights of the fair; with only one of the two, that one counts.
    /// Ties go to the jury score, then the attendee score, then the earlier submission. Works nobody scored come last, without position.
    /// </summary>
    // shortcut: the tie-break order is the default one; read the event's TieBreakRulesJson once it can be edited.
    public static IReadOnlyList<WorkResult> Compute(IEnumerable<WorkScores> works, double juryWeight, double attendeeWeight, DateTime now)
    {
        var ordered = works.Select(w =>
            {
                double? jury = w.Jury.Count == 0 ? null : w.Jury.Average();
                var attendees = AttendeeScore(w.Attendees);
                var final = jury is { } j && attendees is { } a ? j * juryWeight + a * attendeeWeight : jury ?? attendees;
                return (w.WorkId, w.SubmittedAt, Jury: jury, Attendees: attendees, Final: final);
            })
            .OrderByDescending(x => x.Final is { } f ? Math.Round(f, 2) : (double?)null)
            .ThenByDescending(x => x.Jury).ThenByDescending(x => x.Attendees).ThenBy(x => x.SubmittedAt)
            .ToList();

        return ordered.Select((x, i) => WorkResult.Create(x.WorkId, Round(x.Jury), Round(x.Attendees), Round(x.Final) ?? 0, x.Final is null ? null : i + 1, now)).ToList();
    }

    private static double? Round(double? value) => value is { } v ? Math.Round(v, 2) : null;
}
