using SwitchHandover.Core.Models;
using VisioCreator.Core.Parsing;

namespace SwitchHandover.Core.Services;

/// <summary>Who made the report. Every field is optional; an empty one leaves no trace in an export.</summary>
public sealed record ReportBranding(string? Organization = null, string? Engineer = null, byte[]? LogoPng = null)
{
    public string Organization { get; init; } = Clean(Organization);
    public string Engineer { get; init; } = Clean(Engineer);

    public bool IsEmpty => Organization.Length == 0 && Engineer.Length == 0 && LogoPng is not { Length: > 0 };

    /// <summary>The heading of a plain-text export, or an empty string.</summary>
    public string TextHeading()
    {
        var lines = new List<string>();
        if (Organization.Length > 0) lines.Add("Prepared by: " + Organization);
        if (Engineer.Length > 0) lines.Add("Engineer: " + Engineer);
        return lines.Count == 0 ? "" : string.Join(Environment.NewLine, lines) + Environment.NewLine + Environment.NewLine;
    }

    /// <summary>The site name with its type, as shown on a report cover.</summary>
    public static string LocationText(IEnumerable<SwitchDetails> switches) => string.Join(", ", switches
        .Where(s => !string.IsNullOrWhiteSpace(s.Location))
        .Select(s => string.IsNullOrWhiteSpace(s.LocationType) ? s.Location : $"{s.Location} ({s.LocationType})")
        .Distinct(StringComparer.OrdinalIgnoreCase));

    /// <summary>One line of at most 120 characters, as in Settings: Excel refuses a page header above 255.</summary>
    static string Clean(string? value)
    {
        var text = string.Join(' ', TerminalTextSanitizer.SanitizeXml(value).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (text.Length <= 120) return text;
        return text[..(char.IsHighSurrogate(text[119]) ? 119 : 120)];
    }
}
