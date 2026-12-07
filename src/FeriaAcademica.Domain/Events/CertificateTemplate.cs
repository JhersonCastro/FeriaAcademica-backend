using System.Text.RegularExpressions;
using FeriaAcademica.Domain.Common;

namespace FeriaAcademica.Domain.Events;

/// <summary>
/// The text of the certificates of one event, written by the super admin. The title, the body and the signer lines may use the
/// placeholders {nombre}, {feria}, {tipo} and {fecha}, which are replaced when each certificate is drawn.
/// </summary>
public sealed partial class CertificateTemplate : Entity
{
    public static readonly IReadOnlyList<string> Placeholders = ["nombre", "feria", "tipo", "fecha"];
    public const string DefaultTitle = "CERTIFICADO";
    public const string DefaultBody = "Se certifica que {nombre} cuenta con el certificado de {tipo} en el evento {feria}, emitido el {fecha}.";

    public Guid EventId { get; private set; }
    public string Title { get; private set; } = default!;
    public string Body { get; private set; } = default!;
    public string? SignerName { get; private set; }
    public string? SignerRole { get; private set; }

    private CertificateTemplate() { } // EF Core

    public static CertificateTemplate Create(Guid eventId, string? title, string? body, string? signerName, string? signerRole)
    {
        var template = new CertificateTemplate { EventId = eventId };
        template.Write(title, body, signerName, signerRole);
        return template;
    }

    public void Update(string? title, string? body, string? signerName, string? signerRole) => Write(title, body, signerName, signerRole);

    private void Write(string? title, string? body, string? signerName, string? signerRole)
    {
        Title = Check(title, "title", 100, required: true)!;
        Body = Check(body, "body", 1000, required: true)!;
        SignerName = Check(signerName, "signer name", 100, required: false);
        SignerRole = Check(signerRole, "signer role", 100, required: false);
    }

    /// <summary>Replaces the placeholders with the given values (keyed by placeholder name, without braces).</summary>
    public static string Fill(string text, IReadOnlyDictionary<string, string> values) =>
        PlaceholderPattern().Replace(text, m => values.GetValueOrDefault(m.Groups[1].Value, m.Value));

    private static string? Check(string? value, string field, int max, bool required)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return required ? throw new DomainException($"The certificate {field} is required.") : null;
        if (trimmed.Length > max) throw new DomainException($"The certificate {field} can have at most {max} characters.");
        foreach (Match m in PlaceholderPattern().Matches(trimmed))
            if (!Placeholders.Contains(m.Groups[1].Value)) throw new DomainException($"The placeholder {m.Value} is not known.");
        return trimmed;
    }

    [GeneratedRegex(@"\{([^{}]*)\}")]
    private static partial Regex PlaceholderPattern();
}

/// <summary>Persistence of certificate templates; implemented in Infrastructure.</summary>
public interface ICertificateTemplateRepository
{
    Task<CertificateTemplate?> GetByEventAsync(Guid eventId, CancellationToken ct);
    Task AddAsync(CertificateTemplate template, CancellationToken ct);
}
