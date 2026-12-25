using System.Text;
using Avalonia.Headless.XUnit;
using SkiaSharp;
using SwitchHandover.Core.Models;
using SwitchHandover.Core.Services;
using SwitchHandover.Desktop;
using Xunit;

namespace SwitchHandover.UiTests;

/// <summary>The PDF report: complete, with and without branding, and safe with long or unusual text.</summary>
public sealed class PdfReportTests : IDisposable
{
    static readonly string Fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures");
    readonly string _dir = Directory.CreateTempSubdirectory("shg-pdf-").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    static HandoverAnalysis Analysis() => HandoverAnalysis.FromFiles([Path.Combine(Fixtures, "access.txt")], new("Lab & Test", "DC"));

    async Task<string> Write(HandoverAnalysis analysis, string name = "report.pdf")
    {
        var path = Path.Combine(_dir, name);
        using var topology = await HandoverPdfExporter.DrawTopologyAsync(analysis);
        Assert.NotNull(topology);
        HandoverPdfExporter.Export(analysis, topology, path);
        // For a look at the result, like the screenshots.
        if (Environment.GetEnvironmentVariable("SHG_CAPTURE_SCREENSHOT_DIR") is { Length: > 0 } dir) File.Copy(path, Path.Combine(Directory.CreateDirectory(dir).FullName, name), true);
        return Encoding.Latin1.GetString(File.ReadAllBytes(path));
    }

    static int Pages(string pdf) => System.Text.RegularExpressions.Regex.Matches(pdf, @"/Type /Page\b").Count;
    static bool HasPicture(string pdf) => pdf.Contains("/Subtype /Image");

    static byte[] Logo()
    {
        using var bitmap = new SKBitmap(300, 90);
        bitmap.Erase(SKColors.SteelBlue);
        return bitmap.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }

    [AvaloniaFact]
    public async Task Report_has_heading_diagram_and_tables_with_or_without_branding()
    {
        var analysis = Analysis();
        var plain = await Write(analysis, "plain.pdf");
        Assert.StartsWith("%PDF-", plain);
        Assert.Contains("%%EOF", plain);
        Assert.True(Pages(plain) >= 3);
        Assert.False(HasPicture(plain));
        Assert.Contains("Inter", plain);

        var branded = await Write(analysis with { Branding = new("Example & Partners", "Test Engineer", Logo()) }, "branded.pdf");
        Assert.Equal(Pages(plain), Pages(branded));
        Assert.True(HasPicture(branded));
        Assert.Contains("Example & Partners", branded); // the author field is not compressed
        Assert.DoesNotContain(Directory.GetFiles(_dir), f => !f.EndsWith("plain.pdf") && !f.EndsWith("branded.pdf"));
    }

    [AvaloniaFact]
    public async Task First_page_takes_very_long_names_and_many_switches()
    {
        var analysis = Analysis();
        string place = string.Join(' ', Enumerable.Repeat("Very long location", 30));
        analysis.Switches.AddRange(Enumerable.Range(1, 60).Select(i => new SwitchDetails
        {
            Location = place, Hostname = "LAB-ACCESS-SWITCH-WITH-A-VERY-LONG-NAME-" + i, Model = "C9300-48P", IpAddress = "2001:db8:0:1:ffff:ffff:ffff:" + i
        }));
        var names = new string('W', 120);
        await Write(analysis with { Branding = new(names, names, Logo()) }, "first-long.pdf");
        analysis.Switches.Clear();
        await Write(analysis, "first-empty.pdf");
    }

    [AvaloniaFact]
    public async Task Long_tables_and_unusual_text_go_over_more_pages_without_failing()
    {
        var analysis = Analysis();
        var odd = new[] { "", "नेटवर्क 网络 😀", new string('X', 700), string.Join(' ', Enumerable.Repeat("long description", 400)), "line\nbreak" };
        analysis.Ports.AddRange(Enumerable.Range(0, 3000).Select(i => new PortMapping
        {
            Hostname = "LAB-SW-" + i, DeviceIp = "192.0.2.1", PortNo = "Gi1/0/" + i, Description = i < odd.Length ? odd[i] : "User port"
        }));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var pdf = await Write(analysis, "long.pdf");
        Assert.InRange(Pages(pdf), 60, 200);
        Assert.True(clock.Elapsed.TotalSeconds < 20, $"took {clock.Elapsed}");
    }

    [AvaloniaFact]
    public async Task A_pdf_that_cannot_be_written_is_an_error_message_and_not_a_crash()
    {
        var window = new MainWindow();
        try
        {
            window.Show();
            var model = window.Model;
            var analysis = Analysis();
            model.SetAnalysis(analysis);
            // The parent "folder" is a file, so nothing can be written there on any system.
            File.WriteAllText(Path.Combine(_dir, "blocked"), "");
            await model.ExportAsync(Path.Combine(_dir, "blocked", "x.pdf"), "pdf");
            Assert.Same(analysis, model.Analysis);
            Assert.DoesNotContain("Export saved", model.Status);
            if (OperatingSystem.IsWindows()) return;
            var closed = Directory.CreateDirectory(Path.Combine(_dir, "closed")).FullName;
            File.SetUnixFileMode(closed, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            await model.ExportAsync(Path.Combine(closed, "x.pdf"), "pdf");
            Assert.DoesNotContain("Export saved", model.Status);
            File.SetUnixFileMode(closed, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            Assert.Empty(Directory.GetFiles(closed));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Pdf_has_every_table_of_the_workbook_with_all_its_rows()
    {
        var analysis = Analysis();
        analysis.Sfps.Add(new SfpInventory { Hostname = "ACCESS-01", Interface = "Te1/1/1", Pid = "SFP-10G-SR" });
        var path = Path.Combine(_dir, "all.xlsx");
        analysis.ExportExcel(path, "full");
        using var book = new ClosedXML.Excel.XLWorkbook(path);
        var tables = HandoverPdfExporter.Tables(analysis);
        Assert.Equal(book.Worksheets.Select(s => s.Name).Where(n => n != "Complete Port Config").Order(), tables.Select(t => t.Title).Order());
        foreach (var table in tables)
        {
            var sheet = book.Worksheet(table.Title);
            var titles = sheet.Row(1).CellsUsed().ToDictionary(c => c.GetString(), c => c.Address.ColumnNumber);
            Assert.Equal(sheet.LastRowUsed()!.RowNumber() - 1, table.Rows.Count);
            for (int c = 0; c < table.Columns.Length; c++)
                for (int r = 0; r < table.Rows.Count; r++)
                    Assert.Equal(sheet.Cell(r + 2, titles[table.Columns[c]]).GetString().Trim(), table.Rows[r][c]);
        }
    }

    [AvaloniaFact]
    public async Task Pdf_button_exports_through_the_app()
    {
        var window = new MainWindow();
        try
        {
            window.Show();
            var model = window.Model;
            model.SetAnalysis(Analysis());
            var path = Path.Combine(_dir, "app.pdf");
            await model.ExportAsync(path, "pdf");
            Assert.True(File.Exists(path), model.Status);
            Assert.Equal("Export saved: app.pdf", model.Status);
        }
        finally { window.Close(); }
    }
}
