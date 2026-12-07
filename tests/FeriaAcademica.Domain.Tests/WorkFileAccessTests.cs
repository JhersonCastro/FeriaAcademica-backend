using FeriaAcademica.Domain.Events;
using FeriaAcademica.Domain.Works;

namespace FeriaAcademica.Domain.Tests;

/// <summary>Executable specification of who may read the files uploaded to a work.</summary>
public class WorkFileAccessTests
{
    private static readonly Guid Author = Guid.NewGuid();
    private static readonly Guid Reviewer = Guid.NewGuid();
    private static readonly EventRole[] NoRoles = [];

    private static bool CanRead(Guid user, EventRole[]? roles = null, bool coordinator = false, bool evaluable = false) =>
        WorkFileAccess.CanRead(user, Author, Reviewer, coordinator, roles ?? NoRoles, evaluable);

    [Fact]
    public void The_author_can_read_their_files() => Assert.True(CanRead(Author));

    [Fact]
    public void The_reviewer_can_read_the_files() => Assert.True(CanRead(Reviewer));

    [Fact]
    public void A_coordinator_can_read_any_file() => Assert.True(CanRead(Guid.NewGuid(), coordinator: true));

    [Fact]
    public void A_jury_member_of_the_event_can_read_a_work_that_reached_the_fair() => Assert.True(CanRead(Guid.NewGuid(), [EventRole.Jury], evaluable: true));

    [Fact]
    public void A_jury_member_cannot_read_a_work_that_did_not_reach_the_fair() => Assert.False(CanRead(Guid.NewGuid(), [EventRole.Jury]));

    [Theory]
    [InlineData(EventRole.Teacher)]
    [InlineData(EventRole.Participant)]
    [InlineData(EventRole.Attendee)]
    public void Other_roles_of_the_event_do_not_give_access(EventRole role) => Assert.False(CanRead(Guid.NewGuid(), [role]));

    [Fact]
    public void Anyone_else_cannot_read_the_files() => Assert.False(CanRead(Guid.NewGuid()));
}
