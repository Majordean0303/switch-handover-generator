using System.Reflection;
using System.Text.RegularExpressions;

namespace SwitchHandover.Desktop;

public sealed record ChangelogEntryItem(string VersionTag, string ReleaseDate, string Summary, IReadOnlyList<string> Highlights);

public static class ChangelogService
{
    private const string EmbeddedResourceName = "SwitchHandover.Changelog.md";
    private static readonly Regex HeaderRegex = new(@"^##\s+\[(?<ver>[^\]]+)\](?:\s*-\s*(?<date>\S+))?", RegexOptions.Compiled);

    public static IReadOnlyList<ChangelogEntryItem> LoadInstalledHistory()
    {
        try
        {
            var asm = typeof(ChangelogService).Assembly;
            using var stream = asm.GetManifestResourceStream(EmbeddedResourceName);
            if (stream != null)
            {
                using var reader = new StreamReader(stream);
                var parsed = ParseMarkdown(reader.ReadToEnd());
                if (parsed.Count > 0) return parsed;
            }
        }
        catch
        {
        }

        return FallbackHistory();
    }

    public static List<ChangelogEntryItem> ParseMarkdown(string markdown)
    {
        var entries = new List<ChangelogEntryItem>();
        if (string.IsNullOrWhiteSpace(markdown)) return entries;

        string? currentVer = null;
        string currentDate = "";
        string currentSummary = "";
        var highlights = new List<string>();

        void Flush()
        {
            if (currentVer == null) return;
            if (string.IsNullOrWhiteSpace(currentSummary))
                currentSummary = highlights.FirstOrDefault() ?? $"Release {currentVer}";
            entries.Add(new ChangelogEntryItem(currentVer, currentDate, currentSummary, highlights.ToList()));
        }

        foreach (var rawLine in markdown.Replace("\r", "").Split('\n'))
        {
            var line = rawLine.Trim();
            var hm = HeaderRegex.Match(line);
            if (hm.Success)
            {
                Flush();
                var rawVer = hm.Groups["ver"].Value.Trim();
                currentVer = rawVer.StartsWith("v", StringComparison.OrdinalIgnoreCase) || rawVer.Equals("Unreleased", StringComparison.OrdinalIgnoreCase)
                    ? rawVer
                    : "v" + rawVer;
                currentDate = hm.Groups["date"].Success ? hm.Groups["date"].Value.Trim() : "";
                currentSummary = "";
                highlights.Clear();
                continue;
            }

            if (currentVer == null) continue;
            if (line.StartsWith("### "))
            {
                if (string.IsNullOrWhiteSpace(currentSummary))
                    currentSummary = line[4..].Trim();
                continue;
            }
            if (line.StartsWith("- ") || line.StartsWith("* "))
            {
                var bullet = line[2..].Trim().Replace("**", "");
                if (!string.IsNullOrWhiteSpace(bullet))
                    highlights.Add(bullet);
            }
        }

        Flush();
        return entries;
    }

    public static IReadOnlyList<string> ParseHighlights(string? notes)
    {
        if (string.IsNullOrWhiteSpace(notes)) return [];
        var list = new List<string>();
        foreach (var raw in notes.Replace("\r", "").Split('\n'))
        {
            var t = raw.Trim();
            if (t.StartsWith("- ") || t.StartsWith("* "))
                t = t[2..].Trim();
            t = t.Replace("**", "");
            if (!string.IsNullOrWhiteSpace(t) && !t.StartsWith('#'))
                list.Add(t);
        }
        return list.Count > 0 ? list : [notes.Trim()];
    }

    private static IReadOnlyList<ChangelogEntryItem> FallbackHistory() =>
    [
        new("v2.0.0", "2026-11-24", "Handover Intelligence, Credential Vault, Draw.io & Halvonia UI",
        [
            "Single-window Avalonia + FluentAvalonia workspace with 3-way theme sync and auto-DPI scaling.",
            "Bounded Live SSH Discovery + AES-256-GCM Credential Vault failover.",
            "8-sheet Excel workbook, CSVs, Report ZIP, and Draw.io (.drawio) topology exports."
        ])
    ];
}
