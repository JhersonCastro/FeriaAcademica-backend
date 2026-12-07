using FeriaAcademica.Application.Abstractions;
using FeriaAcademica.Domain.Events;
using FeriaAcademica.Domain.Registrations;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using TheArtOfDev.HtmlRenderer.PdfSharp;

namespace FeriaAcademica.Infrastructure.Pdf;

internal sealed class PdfRenderer : IPdfRenderer
{
    private const string Font = "Sans";

    static PdfRenderer() => SystemFontResolver.Register();

    public byte[] RenderHtml(string html)
    {
        var config = new PdfGenerateConfig { PageSize = PdfSharp.PageSize.A4, MarginTop = 40, MarginBottom = 40, MarginLeft = 40, MarginRight = 40 };

        // The report is composed by a person but rendered by the server: nothing outside the HTML itself (remote images,
        // linked stylesheets) is fetched, so a report cannot make the server call other addresses. Inline images (data URIs) work.
        using var document = PdfGenerator.GeneratePdf(html, config, cssData: null,
            stylesheetLoad: (_, e) => e.SetStyleSheet = "/* external stylesheets are not loaded */",
            imageLoad: (_, e) =>
            {
                if (e.Src.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) return;
                e.Handled = true;
                e.Callback();
            });
        return Save(document);
    }

    public byte[] RenderCertificate(CertificateDocument c)
    {
        using var document = new PdfDocument();
        document.Info.Title = $"Certificate {c.Code}";
        var page = document.AddPage();
        page.Size = PdfSharp.PageSize.A4;
        page.Orientation = PdfSharp.PageOrientation.Landscape;

        using var g = XGraphics.FromPdfPage(page);
        var area = new XRect(0, 0, page.Width.Point, page.Height.Point);
        g.DrawRectangle(new XPen(XColors.DarkSlateBlue, 3), new XRect(24, 24, area.Width - 48, area.Height - 48));

        if (c.Layout is { } layout)
        {
            DrawLayout(g, layout, c, area);
            return Save(document);
        }

        var (title, text, link) = c.Type switch
        {
            CertificateType.Attendance => ("CERTIFICADO DE ASISTENCIA", "Se certifica la asistencia de", "al evento"),
            CertificateType.Participation => ("CERTIFICADO DE PARTICIPACIÓN", "Se certifica la participación de", "en el evento"),
            _ => ("CERTIFICADO DE RECONOCIMIENTO", "Se otorga reconocimiento a", $"por su labor como {RoleNames(c.RecognizedRoles)} en el evento"),
        };

        Line(g, title, 30, XFontStyleEx.Bold, area.Width, 120);
        Line(g, text, 16, XFontStyleEx.Regular, area.Width, 180);
        Line(g, c.HolderName, 28, XFontStyleEx.Bold, area.Width, 235);
        Line(g, link, 16, XFontStyleEx.Regular, area.Width, 275);
        Line(g, c.EventName, 22, XFontStyleEx.Bold, area.Width, 315);
        if (!string.IsNullOrWhiteSpace(c.WorkTitle)) Line(g, $"con el trabajo \"{c.WorkTitle}\"", 16, XFontStyleEx.Italic, area.Width, 355);
        Line(g, $"Emitido el {c.IssuedAt:yyyy-MM-dd} · Código {c.Code}", 11, XFontStyleEx.Regular, area.Width, area.Height - 60);
        return Save(document);
    }

    private static void DrawLayout(XGraphics g, CertificateLayout layout, CertificateDocument c, XRect area)
    {
        Line(g, layout.Title, 30, XFontStyleEx.Bold, area.Width, 100);
        var formatter = new PdfSharp.Drawing.Layout.XTextFormatter(g) { Alignment = PdfSharp.Drawing.Layout.XParagraphAlignment.Center };
        formatter.DrawString(layout.Body, new XFont(Font, 18, XFontStyleEx.Regular), XBrushes.Black, new XRect(80, 170, area.Width - 160, 200), XStringFormats.TopLeft);
        if (!string.IsNullOrWhiteSpace(c.WorkTitle)) Line(g, $"con el trabajo \"{c.WorkTitle}\"", 16, XFontStyleEx.Italic, area.Width, 330);
        if (layout.SignerName is not null || layout.SignerRole is not null)
        {
            g.DrawLine(new XPen(XColors.Black, 1), area.Width / 2 - 100, area.Height - 130, area.Width / 2 + 100, area.Height - 130);
            if (layout.SignerName is not null) Line(g, layout.SignerName, 14, XFontStyleEx.Bold, area.Width, area.Height - 122);
            if (layout.SignerRole is not null) Line(g, layout.SignerRole, 12, XFontStyleEx.Regular, area.Width, area.Height - 104);
        }
        Line(g, $"Emitido el {c.IssuedAt:yyyy-MM-dd} · Código {c.Code}", 11, XFontStyleEx.Regular, area.Width, area.Height - 60);
    }

    private static string RoleNames(IReadOnlyList<EventRole> roles)
    {
        var names = roles.Select(r => r switch
        {
            EventRole.Coordinator => "coordinador",
            EventRole.Teacher => "profesor",
            EventRole.Jury => "jurado",
            _ => r.ToString(),
        }).ToList();
        return names.Count > 1 ? $"{string.Join(", ", names[..^1])} y {names[^1]}" : names[0];
    }

    private static void Line(XGraphics g, string text, double size, XFontStyleEx style, double width, double y) =>
        g.DrawString(text, new XFont(Font, size, style), XBrushes.Black, new XRect(0, y, width, size + 6), XStringFormats.TopCenter);

    private static byte[] Save(PdfDocument document)
    {
        using var stream = new MemoryStream();
        document.Save(stream, closeStream: false);
        return stream.ToArray();
    }
}
