using FeriaAcademica.Domain.Common;
using FeriaAcademica.Domain.Events;

namespace FeriaAcademica.Domain.Tests;

public class StateRulesTests
{
    [Fact]
    public void Closing_the_fair_ends_an_evaluation_that_has_dates()
    {
        var start = new DateTime(2027, 1, 10, 0, 0, 0, DateTimeKind.Utc);
        Assert.False(AcademicEvent.IsEvaluationOpen(EventStatus.Closed, start, start.AddDays(2), start.AddDays(1)));
    }

    [Theory]
    [InlineData("99")]
    [InlineData("1")]
    [InlineData("Nobody")]
    [InlineData(null)]
    public void A_role_is_only_accepted_by_name(string? value) =>
        Assert.Throws<DomainException>(() => RoleAssignment.ParseRole(value));
}
