using FeriaAcademica.Application.Features.Jury.Commands.ScoreWork;
using FeriaAcademica.Application.Features.Jury.Queries.ListJuryWorks;
using Mediator;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FeriaAcademica.Api.Controllers;

/// <summary>The jury's side of a fair: its approved works and their score from 1 to 10.</summary>
[ApiController, Route("api/events/{eventId:guid}/jury/works"), Authorize]
public class JuryController(IMediator mediator) : ControllerBase
{
    public sealed record ScoreRequest(int? Score);

    [HttpGet]
    public async Task<JuryWorksDto> List(Guid eventId, CancellationToken ct) => await mediator.Send(new ListJuryWorksQuery(eventId, User.UserId()), ct);

    /// <summary>Creates or changes the signed-in jury member's score while the evaluation is open.</summary>
    [HttpPut("{workId:guid}/score")]
    public async Task<IActionResult> Score(Guid eventId, Guid workId, ScoreRequest r, CancellationToken ct)
    {
        await mediator.Send(new ScoreWorkCommand(eventId, workId, User.UserId(), r.Score), ct);
        return NoContent();
    }
}
