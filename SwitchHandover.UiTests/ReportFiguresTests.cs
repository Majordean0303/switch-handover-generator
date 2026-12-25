using System.Text.RegularExpressions;
using Avalonia.Headless.XUnit;
using ClosedXML.Excel;
using SwitchHandover.Core.Services;
using SwitchHandover.Desktop;
using Xunit;

namespace SwitchHandover.UiTests;

/// <summary>The figures on the first page of the PDF and on the Excel cover, against five invented captures with known contents.</summary>
public sealed class ReportFiguresTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("shg-figures-").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    HandoverAnalysis Demo(Func<string, string>? change = null, bool allPorts = true, int accessPoints = 0)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_dir, Guid.NewGuid().ToString("N"))).FullName;
        foreach (var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Fixtures", "demo")))
            File.WriteAllText(Path.Combine(folder, Path.GetFileName(file)), change is null ? File.ReadAllText(file) : change(File.ReadAllText(file)));
        for (int i = 1; i <= accessPoints; i++)
            File.WriteAllText(Path.Combine(folder, $"ap{i}.txt"), $"Device Type: AP\nAP Name                    : LAB-AP-{i}\nPID: C9120AXI-D , VID: V01, SN: TEST000000{i}\n");
        return HandoverAnalysis.FromFiles([folder], new("HQ-Campus", "Branch", "99", IncludeAllPorts: allPorts)) with { Branding = new("Example Network Services") };
    }

    /// <summary>The figures as they stand in both reports, which must agree.</summary>
    (string[] Band, string[] Switches) Read(HandoverAnalysis analysis)
    {
        var path = Path.Combine(_dir, Guid.NewGuid().ToString("N") + ".xlsx");
        analysis.ExportExcel(path, "full");
        using var book = new XLWorkbook(path);
        var cover = book.Worksheet("Cover");
        var band = Enumerable.Range(2, 5).Select(c => cover.Cell(8, c).GetString() + " " + cover.Cell(9, c).GetString()).ToArray();
        var switches = Enumerable.Range(12, 30).TakeWhile(r => !cover.Cell(r, 4).IsEmpty())
            .Select(r => string.Join(" ", Enumerable.Range(4, 3).Select(c => cover.Cell(r, c).GetString()))).ToArray();

        var words = HandoverPdfExporter.FirstPage(analysis);
        int start = words.IndexOf(band[0].Split(' ')[0]), list = words.IndexOf("Switches");
        Assert.Equal(band, Enumerable.Range(0, 5).Select(i => words[start + 2 * i] + " " + words[start + 2 * i + 1]));
        Assert.Equal(switches, Enumerable.Range(0, switches.Length).Select(i => string.Join(" ", words.Skip(list + 1 + 3 * i).Take(3))));
        return (band, switches);
    }

    static readonly string[] Expected = ["5 switches", "44 of 60 ports connected", "5 VLANs", "0 critical findings", "5 warnings"];

    [AvaloniaFact]
    public void Both_reports_show_the_right_figures_and_switches()
    {
        var (band, switches) = Read(Demo());
        Assert.Equal(Expected, band);
        Assert.Equal(["ACCESS-01 C9300-48P 192.0.2.11", "ACCESS-02 C9300-48P 192.0.2.12", "ACCESS-03 C9200L-48P-4X 192.0.2.13",
            "ACCESS-04 C9200L-24P-4X 192.0.2.14", "CORE-01 C9500-24Y4C 192.0.2.1"], switches.Order(StringComparer.Ordinal));
    }

    [AvaloniaFact]
    public void Access_points_are_named_as_such_and_not_counted_as_switches()
    {
        var (band, switches) = Read(Demo(accessPoints: 3));
        Assert.Equal(["5 switches, 3 access points", .. Expected[1..]], band);
        Assert.Equal(5, switches.Length);
        Assert.DoesNotContain(switches, s => s.Contains("LAB-AP"));
        Assert.Equal("5 switches, 1 access point", Read(Demo(accessPoints: 1)).Band[0]);
    }

    [AvaloniaFact]
    public void Leaving_out_the_all_ports_table_does_not_hide_ports_or_findings()
    {
        static string Broken(string text) => text.Replace("notconnect", "err-disabled");
        var with = Demo(Broken);
        var without = Demo(Broken, allPorts: false);
        Assert.Equal(["5 switches", "44 of 60 ports connected", "5 VLANs", "16 critical findings", "5 warnings"], Read(with).Band);
        Assert.Equal(Read(with).Band, Read(without).Band);
        Assert.Empty(without.AllPorts);
        Assert.Equal(with.AuditFindings.Select(f => (f.Severity, f.Hostname, f.Target, f.Finding)), without.AuditFindings.Select(f => (f.Severity, f.Hostname, f.Target, f.Finding)));
        Assert.Equal(with.Capacities.Select(c => (c.Hostname, c.TotalPhysicalPorts, c.ErrDisabledPorts)), without.Capacities.Select(c => (c.Hostname, c.TotalPhysicalPorts, c.ErrDisabledPorts)));
    }

    [AvaloniaFact]
    public void Captures_without_a_hostname_stay_separate_switches()
    {
        var analysis = Demo(text => Regex.Replace(Regex.Replace(text, @"(?m)^hostname .*\n", ""), @"(?m)^\S+ uptime is", "uptime is"));
        Assert.All(analysis.Switches, s => Assert.Equal("N/A", s.Hostname));
        var (band, switches) = Read(analysis);
        Assert.Equal(Expected, band);
        Assert.Equal(5, switches.Length);
        Assert.Equal([4, 14, 14, 14, 14], analysis.Capacities.Select(c => c.TotalPhysicalPorts).Order());
    }

    [AvaloniaFact]
    public void Long_addresses_are_shown_whole()
    {
        var analysis = Demo();
        for (int i = 0; i < 5; i++) analysis.Switches[i].IpAddress = "2001:db8:aaaa:bbbb:cccc:dddd:eeee:fff" + i;
        var words = HandoverPdfExporter.FirstPage(analysis);
        Assert.All(analysis.Switches, s => Assert.Contains(s.IpAddress, words));
        Assert.Contains("ACCESS-01", words);
    }
}
