using Mediator;

namespace FeriaAcademica.Application.Features.Events.Commands.SaveCertificateTemplate;

public sealed record SaveCertificateTemplateCommand(Guid EventId, string? Title, string? Body, string? SignerName, string? SignerRole) : ICommand<Unit>;
