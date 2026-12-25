using System.Text.RegularExpressions;

namespace VisioCreator.Core.Models;

/// <summary>
/// Guesses a site from a hostname code such as BLR-CORE-01. Codes must stand alone between
/// separators, so MNGR-SW1 or BLRX do not match. Explicit Site/Location data always wins.
/// </summary>
public static class SiteHints
{
    /// <summary>Hostname codes and the site each one means. Callers may add their own codes.</summary>
    public static Dictionary<string, string> Codes { get; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["BLR"] = "Bangalore",
        ["BANGALORE"] = "Bangalore",
        ["NGR"] = "Nagaur",
        ["NAGAUR"] = "Nagaur"
    };

    public static string GuessSite(string? hostname)
    {
        if (string.IsNullOrWhiteSpace(hostname)) return string.Empty;
        foreach (var token in Regex.Split(hostname, @"[-_.\s]+"))
        {
            var code = Regex.Replace(token, @"\d+$", "");
            if (code.Length > 0 && Codes.TryGetValue(code, out var site)) return site;
        }
        return string.Empty;
    }

    /// <summary>True when the hostname's code points at the named site.</summary>
    public static bool HostIsAt(string? hostname, string? siteName) =>
        !string.IsNullOrWhiteSpace(siteName) && GuessSite(hostname) is { Length: > 0 } site &&
        siteName.Contains(site, StringComparison.OrdinalIgnoreCase);
}
