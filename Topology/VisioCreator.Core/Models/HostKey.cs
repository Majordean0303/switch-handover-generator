// VisioCreator.Core/Models/HostKey.cs
using System.Text.RegularExpressions;

namespace VisioCreator.Core.Models;

/// <summary>
/// One place that decides whether two hostnames are "the same device".
/// Use it for EVERY hostname lookup (tree, canvas, exporter, link building) so
/// 'SW1', 'sw1', 'SW1.corp.local' and 'SW1(FOC1234ABCD)' (CDP style) all match.
/// </summary>
public static partial class HostKey
{
    [GeneratedRegex(@"\.[0-9A-Fa-f]{4}\.[0-9A-Fa-f]{4}$")]
    private static partial Regex KeepsDotsRegex();

    [GeneratedRegex(@"\A(AP[0-9A-Fa-f]{4}\.[0-9A-Fa-f]{4}\.[0-9A-Fa-f]{4})\.")]
    private static partial Regex FactoryApWithDomainRegex();

    [GeneratedRegex(@"\A(?:[0-9a-fA-F]{12}|(?:[0-9a-fA-F]{4}\.){2}[0-9a-fA-F]{4}|[0-9a-fA-F]{2}([:-])(?:[0-9a-fA-F]{2}\1){4}[0-9a-fA-F]{2})\z")]
    private static partial Regex ChassisMacRegex();

    public static string Of(string? hostname)
    {
        if (string.IsNullOrWhiteSpace(hostname)) return string.Empty;

        var h = hostname.Trim();

        // CDP sometimes appends the serial or model: SW1(FOC1234ABCD) or WLC-01 (C9800-L-F-K9)
        int paren = h.IndexOf('(');
        if (paren > 0) h = h[..paren].Trim();

        // A factory AP name can carry a domain as well: APACC3.E551.8FA0.example.net
        if (FactoryApWithDomainRegex().Match(h) is { Success: true } ap) h = ap.Groups[1].Value;

        // Drop the domain suffix, but keep IP-looking names and MAC-style AP names whole.
        int dot = h.IndexOf('.');
        if (dot > 0 && !char.IsDigit(h[0]) && !KeepsDots(h)) h = h[..dot].Trim();

        return h.Trim().ToUpperInvariant();
    }

    /// <summary>
    /// True for names whose dots are part of the name, not a domain: factory AP names such as
    /// APACC3.E551.8FA0 (AP + MAC). Cutting at the first dot would merge every such AP into one device.
    /// </summary>
    public static bool KeepsDots(string name) =>
        KeepsDotsRegex().IsMatch(name.Trim());

    public static bool IsChassisMac(string? value) => value?.Trim() is { Length: 12 or 14 or 17 } id &&
        ChassisMacRegex().IsMatch(id);

    public static bool Same(string? a, string? b)
    {
        var ka = Of(a);
        return ka.Length > 0 && ka == Of(b);
    }
}
