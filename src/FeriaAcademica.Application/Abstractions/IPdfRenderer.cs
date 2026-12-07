using FeriaAcademica.Domain.Events;
using FeriaAcademica.Domain.Registrations;

namespace FeriaAcademica.Application.Abstractions;

public sealed record PdfFile(string FileName, byte[] Content);

/// <summary>The text the super admin wrote for the event's certificates, with its placeholders already replaced.</summary>
public sealed record CertificateLayout(string Title, string Body, string? SignerName, string? SignerRole);

/// <param name="Layout">When the event has its own template the PDF uses it instead of the default text.</param>
/// <param name="RecognizedRoles">The roles a recognition certificate mentions; the other types ignore them.</param>
public sealed record CertificateDocument(string HolderName, string EventName, CertificateType Type, string? WorkTitle, string Code, DateTime IssuedAt, IReadOnlyList<EventRole> RecognizedRoles,
    CertificateLayout? Layout = null);

/// <summary>Draws the PDFs the platform hands out.</summary>
public interface IPdfRenderer
{
    byte[] RenderCertificate(CertificateDocument certificate);

    /// <summary>Converts the HTML as written (text, styles, inline images) into a PDF.</summary>
    byte[] RenderHtml(string html);
}
