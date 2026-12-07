using FeriaAcademica.Domain.Common;
using FeriaAcademica.Domain.Events;
using Mediator;

namespace FeriaAcademica.Application.Features.Events.Queries.GetCertificateTemplate;

internal sealed class GetCertificateTemplateHandler(IAcademicEventRepository events, ICertificateTemplateRepository templates)
    : IQueryHandler<GetCertificateTemplateQuery, CertificateTemplateDto>
{
    public async ValueTask<CertificateTemplateDto> Handle(GetCertificateTemplateQuery q, CancellationToken ct)
    {
        _ = await events.GetAsync(q.EventId, ct) ?? throw new DomainException("Event not found.");
        return await templates.GetByEventAsync(q.EventId, ct) is { } t
            ? new CertificateTemplateDto(t.Title, t.Body, t.SignerName, t.SignerRole, false)
            : new CertificateTemplateDto(CertificateTemplate.DefaultTitle, CertificateTemplate.DefaultBody, null, null, true);
    }
}
