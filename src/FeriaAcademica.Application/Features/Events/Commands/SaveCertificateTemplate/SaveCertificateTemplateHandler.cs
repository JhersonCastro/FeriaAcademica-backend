using FeriaAcademica.Application.Abstractions;
using FeriaAcademica.Domain.Common;
using FeriaAcademica.Domain.Events;
using Mediator;

namespace FeriaAcademica.Application.Features.Events.Commands.SaveCertificateTemplate;

internal sealed class SaveCertificateTemplateHandler(IAcademicEventRepository events, ICertificateTemplateRepository templates, IUnitOfWork uow)
    : ICommandHandler<SaveCertificateTemplateCommand, Unit>
{
    public async ValueTask<Unit> Handle(SaveCertificateTemplateCommand c, CancellationToken ct)
    {
        var academicEvent = await events.GetAsync(c.EventId, ct) ?? throw new DomainException("Event not found.");
        var template = await templates.GetByEventAsync(academicEvent.Id, ct);
        if (template is null) await templates.AddAsync(CertificateTemplate.Create(academicEvent.Id, c.Title, c.Body, c.SignerName, c.SignerRole), ct);
        else template.Update(c.Title, c.Body, c.SignerName, c.SignerRole);
        await uow.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
