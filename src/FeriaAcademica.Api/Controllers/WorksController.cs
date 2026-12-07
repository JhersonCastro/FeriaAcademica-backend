using System.Security.Claims;
using FeriaAcademica.Application.Features.Works.Commands.AddArtifact;
using FeriaAcademica.Application.Features.Works.Commands.CreateWork;
using FeriaAcademica.Application.Features.Works.Commands.SubmitFinalVersion;
using FeriaAcademica.Application.Features.Works.Commands.SubmitWork;
using FeriaAcademica.Application.Features.Works.Commands.UploadArtifactFile;
using FeriaAcademica.Application.Features.Works.Commands.WithdrawWork;
using FeriaAcademica.Application.Features.Works.Queries.DownloadWorkFile;
using FeriaAcademica.Application.Features.Works.Queries.GetWork;
using FeriaAcademica.Application.Features.Works.Queries.ListMyWorks;
using FeriaAcademica.Domain.Works;
using System.Text.Json.Serialization;
using Mediator;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FeriaAcademica.Api.Controllers;

/// <summary>The author's side of a work: create it, attach artifacts, submit it before the deadline and follow its review.</summary>
[ApiController, Route("api/works"), Authorize]
public class WorksController(IMediator mediator) : ControllerBase
{
    /// <summary>The reviewer is not sent: it is the professor who invited the author (see <c>GET /api/events/{id}/participations/me</c>).</summary>
    public sealed record CreateWorkRequest(Guid ParticipationId, string Title, string? Summary);
    /// <summary>Send a <c>LinkUrl</c>, or a <c>FileUrl</c> with the original <c>FileName</c> and <c>FileSizeBytes</c>.</summary>
    public sealed record AddArtifactRequest([property: JsonConverter(typeof(JsonStringEnumConverter))] ArtifactType Type, string? LinkUrl, string? FileUrl, string? FileName, long? FileSizeBytes);

    private Guid UserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    /// <summary>The signed-in participant's works, with their status and the feedback of the latest review.</summary>
    [HttpGet("mine")]
    public async Task<IReadOnlyList<MyWorkDto>> ListMine(CancellationToken ct) => await mediator.Send(new ListMyWorksQuery(UserId), ct);

    /// <summary>A work with its artifacts and all the reviewer feedback; only its author can read it.</summary>
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct) =>
        await mediator.Send(new GetWorkQuery(id, UserId), ct) is { } work ? Ok(work) : NotFound();

    [HttpPost]
    public async Task<IActionResult> Create(CreateWorkRequest r, CancellationToken ct)
    {
        var id = await mediator.Send(new CreateWorkCommand(r.ParticipationId, r.Title, r.Summary, UserId), ct);
        return Created($"/api/works/{id}", new { id });
    }

    [HttpPost("{id:guid}/artifacts")]
    public async Task<IActionResult> AddArtifact(Guid id, AddArtifactRequest r, CancellationToken ct)
    {
        var artifact = await mediator.Send(new AddArtifactCommand(id, UserId, r.Type, r.LinkUrl, r.FileUrl, r.FileName, r.FileSizeBytes), ct);
        return Created($"/api/works/{id}", artifact);
    }

    /// <summary>Uploads a file (multipart form with <c>type</c> and <c>file</c>) as a new version of the artifact of that type; see <see cref="ArtifactFileRules"/> for the accepted formats and size.</summary>
    [HttpPost("{id:guid}/artifacts/file"), RequestSizeLimit(ArtifactFileRules.MaxSizeBytes + 1024 * 1024)]
    public async Task<IActionResult> UploadArtifactFile(Guid id, [FromForm] ArtifactType type, IFormFile file, CancellationToken ct)
    {
        await using var content = file.OpenReadStream();
        var artifact = await mediator.Send(new UploadArtifactFileCommand(id, UserId, type, file.FileName, file.Length, content), ct);
        return Created($"/api/works/{id}", artifact);
    }

    /// <summary>Downloads a file uploaded to the work (the <c>fileUrl</c> of its artifact); only its author, its reviewer, a coordinator and the jury of the fair can. Anyone else gets 404.</summary>
    [HttpGet("{id:guid}/files/{fileId:guid}")]
    public async Task<IActionResult> DownloadFile(Guid id, Guid fileId, CancellationToken ct) =>
        await mediator.Send(new DownloadWorkFileQuery(id, fileId, UserId, User.IsCoordinator()), ct) is { } file
            ? File(file.Content, file.ContentType, file.FileName)
            : NotFound();

    [HttpPost("{id:guid}/submit")]
    public async Task<IActionResult> Submit(Guid id, CancellationToken ct)
    {
        await mediator.Send(new SubmitWorkCommand(id, UserId), ct);
        return NoContent();
    }

    /// <summary>
    /// Takes a submitted work that nobody has opened yet back to draft, so a new version of its artifacts can be added and it can be
    /// submitted again; only until the submission deadline. Withdrawing a draft cancels the work.
    /// </summary>
    [HttpPost("{id:guid}/withdraw")]
    public async Task<IActionResult> Withdraw(Guid id, CancellationToken ct)
    {
        await mediator.Send(new WithdrawWorkCommand(id, UserId), ct);
        return NoContent();
    }

    /// <summary>
    /// Delivers the definitive document of an approved work: a multipart form with the <c>file</c> (see <see cref="ArtifactFileRules"/> for the format and size).
    /// It is marked as the final version and downloads like any other file of the work.
    /// </summary>
    [HttpPost("{id:guid}/final-version"), RequestSizeLimit(ArtifactFileRules.MaxSizeBytes + 1024 * 1024)]
    public async Task<IActionResult> SubmitFinalVersion(Guid id, IFormFile file, CancellationToken ct)
    {
        await using var content = file.OpenReadStream();
        var artifact = await mediator.Send(new SubmitFinalVersionCommand(id, UserId, file.FileName, file.Length, content), ct);
        return Created($"/api/works/{id}", artifact);
    }
}
