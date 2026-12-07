using Mediator;

namespace FeriaAcademica.Application.Features.Events.Queries.GetCertificateTemplate;

/// <param name="IsDefault">True when the event has no template of its own and the default text is returned.</param>
public sealed record CertificateTemplateDto(string Title, string Body, string? SignerName, string? SignerRole, bool IsDefault);

public sealed record GetCertificateTemplateQuery(Guid EventId) : IQuery<CertificateTemplateDto>;
