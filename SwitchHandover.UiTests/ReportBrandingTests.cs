using System.IO.Compression;
using System.Xml.Linq;
using Avalonia.Headless.XUnit;
using ClosedXML.Excel;
using SkiaSharp;
using SwitchHandover.Core.Services;
using SwitchHandover.Desktop;
using SwitchHandover.Desktop.Services;
using Xunit;

namespace SwitchHandover.UiTests;

/// <summary>Organization, engineer and logo: chosen on the Settings page, shown in the Excel workbook and the saved log.</summary>
public sealed class ReportBrandingTests : IDisposable
{
    static string Fixture => Path.Combine(AppContext.BaseDirectory, "Fixtures", "access.txt");
    readonly string _dir = Directory.CreateTempSubdirectory("shg-branding-").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    string At(string name) => Path.Combine(_dir, name);

    /// <summary>A 900x400 picture with a visible 800x200 block and a transparent margin.</summary>
    static byte[] Picture()
    {
        using var bitmap = new SKBitmap(900, 400);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Transparent);
            using var paint = new SKPaint { Color = SKColors.SteelBlue };
            canvas.DrawRect(50, 100, 800, 200, paint);
        }
        return bitmap.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }

    static HandoverAnalysis Analysis(ReportBranding? branding) =>
        HandoverAnalysis.FromFiles([Fixture], new("Lab & Test", "DC")) with { Branding = branding };

    static string Text(IXLWorksheet sheet) => string.Join("\n", sheet.CellsUsed().Select(c => c.GetString()));

    /// <summary>The page headers as they stand in the file.</summary>
    static List<string> Headers(string workbook)
    {
        using var zip = ZipFile.OpenRead(workbook);
        return zip.Entries.Where(e => e.FullName.StartsWith("xl/worksheets/sheet")).SelectMany(e =>
        {
            using var stream = e.Open();
            return XDocument.Load(stream).Descendants().Where(x => x.Name.LocalName == "oddHeader").Select(x => x.Value).ToList();
        }).Where(h => h.Length > 0).ToList();
    }

    [Fact]
    public void Workbook_gets_a_cover_with_everything_that_was_filled_in()
    {
        Analysis(new("Example & Partners", "Test Engineer", ReportLogo.Normalize(Picture()))).ExportExcel(At("a.xlsx"), "full");
        using var book = new XLWorkbook(At("a.xlsx"));
        var cover = book.Worksheet(1);
        Assert.Equal("Cover", cover.Name);
        var text = Text(cover);
        Assert.Contains("Example & Partners", text);
        Assert.Contains("Test Engineer", text);
        Assert.Contains("Lab & Test (DC)", text);
        Assert.All(book.Worksheets.Skip(1), s => Assert.Contains(s.Name, text));
        var logo = Assert.Single(cover.Pictures);
        Assert.InRange(logo.Width, 1, 220);
        Assert.InRange(logo.Height, 1, 70);
        Assert.Equal(4.0, (double)logo.Width / logo.Height, 1);
        // The name is on every printed page of the data sheets, with "&" written twice as Excel wants it.
        Assert.Equal(book.Worksheets.Count - 1, Headers(At("a.xlsx")).Count(h => h.StartsWith("&L") && h.EndsWith("Example && Partners")));
        if (Environment.GetEnvironmentVariable("SHG_CAPTURE_SCREENSHOT_DIR") is { Length: > 0 } dir) File.Copy(At("a.xlsx"), Path.Combine(Directory.CreateDirectory(dir).FullName, "branded.xlsx"), true);
        var details = book.Worksheet("Switch Details");
        Assert.Equal(details.LastRowUsed()!.RowNumber() - 1, cover.CellsUsed(c => c.GetString() == "Switch Details").Single().CellRight().GetValue<int>());
    }

    [Fact]
    public void Cover_has_the_figures_and_switches_and_shortens_a_long_list()
    {
        var analysis = Analysis(new("Example Network Services", "Test Engineer"));
        var site = ReportFigures.From(analysis.Switches, analysis.Capacities, analysis.Vlans, analysis.AuditFindings);
        Assert.Equal(analysis.Capacities.Sum(c => c.ConnectedUpPorts), site.Connected);
        Assert.Equal(analysis.AuditFindings.Count(f => f.Severity == "Warning"), site.Warnings);
        analysis.ExportExcel(At("a.xlsx"), "full");
        using (var book = new XLWorkbook(At("a.xlsx")))
        {
            var cover = book.Worksheet("Cover");
            Assert.Equal(site.Band.Select(b => b.Value), Enumerable.Range(2, 5).Select(c => cover.Cell(8, c).GetValue<int>()));
            Assert.Equal(site.Band.Select(b => b.Name), Enumerable.Range(2, 5).Select(c => cover.Cell(9, c).GetString()));
            Assert.Equal(site.Switches.Select(s => s.Hostname), Enumerable.Range(12, site.Switches.Count).Select(r => cover.Cell(r, 4).GetString()));
        }

        var one = analysis.Switches[0];
        for (int i = 1; i <= 40; i++) analysis.Switches.Add(new() { Location = one.Location, Hostname = "LAB-SW-" + i, StackMember = "1", Model = "C9300-48P", IpAddress = "192.0.2." + i });
        // A second stack member is not one more switch.
        analysis.Switches.Add(new() { Location = one.Location, Hostname = "LAB-SW-40", StackMember = "2" });
        analysis.ExportExcel(At("many.xlsx"), "full");
        using var large = new XLWorkbook(At("many.xlsx"));
        var sheet = large.Worksheet("Cover");
        Assert.Equal(41, sheet.Cell(8, 2).GetValue<int>());
        Assert.Equal("and 17 more, see Switch Details", sheet.Cell(36, 4).GetString());
        Assert.True(sheet.Cell(37, 4).IsEmpty());
    }

    [Fact]
    public void Figures_use_the_singular_and_mark_only_what_needs_attention()
    {
        var site = new ReportFigures([new() { Hostname = "LAB-SW-1" }], 0, 24, 1, 1, 1, 0);
        Assert.Equal(["switch", "of 24 ports connected", "VLAN", "critical finding", "warnings"], site.Band.Select(b => b.Name));
        Assert.Equal([null, null, null, "#B91C1C", null], site.Band.Select(b => b.Color));
        Assert.Equal([0, 0, 0, 0, 0], ReportFigures.From([], null, null, null).Band.Select(b => b.Value));
    }

    [Fact]
    public void Without_branding_the_workbook_stays_as_it_was()
    {
        Analysis(null).ExportExcel(At("none.xlsx"), "full");
        Analysis(new("  ", "", [])).ExportExcel(At("blank.xlsx"), "full");
        foreach (var file in new[] { "none.xlsx", "blank.xlsx" })
        {
            using var book = new XLWorkbook(At(file));
            Assert.Equal("Switch Details", book.Worksheet(1).Name);
            Assert.False(book.Worksheets.Contains("Cover"));
            Assert.Empty(Headers(At(file)));
        }
    }

    [Fact]
    public void Empty_fields_leave_no_trace_and_a_name_is_never_a_formula()
    {
        Analysis(new(Engineer: "=1+1")).ExportExcel(At("a.xlsx"), "full");
        using var book = new XLWorkbook(At("a.xlsx"));
        var cover = book.Worksheet(1);
        Assert.DoesNotContain("Prepared by", Text(cover));
        Assert.Empty(cover.Pictures);
        Assert.DoesNotContain(cover.CellsUsed(), c => c.HasFormula);
        Assert.Contains("=1+1", Text(cover));
    }

    [Fact]
    public void Report_zip_holds_the_workbook_with_the_cover()
    {
        Analysis(new("Example Network Services")).ExportBundle(At("a.zip"));
        using var zip = ZipFile.OpenRead(At("a.zip"));
        zip.Entries.Single(e => e.Name.EndsWith(".xlsx")).ExtractToFile(At("inner.xlsx"));
        using var book = new XLWorkbook(At("inner.xlsx"));
        Assert.Contains("Example Network Services", Text(book.Worksheet("Cover")));
    }

    [Fact]
    public void Saved_log_starts_with_the_names_or_with_nothing()
    {
        var n = Environment.NewLine;
        Assert.Equal($"Prepared by: Example Ltd{n}Engineer: Test Engineer{n}{n}", new ReportBranding(" Example\r\nLtd ", "Test Engineer").TextHeading());
        Assert.Equal("", new ReportBranding().TextHeading());
        Assert.Equal("", new ReportBranding(LogoPng: [1]).TextHeading());
    }

    [Fact]
    public void Logo_is_trimmed_and_made_small_and_other_files_are_refused()
    {
        using var logo = SKBitmap.Decode(ReportLogo.Normalize(Picture()));
        Assert.Equal((440, 110), (logo.Width, logo.Height));
        Assert.Null(ReportLogo.Normalize([]));
        Assert.Null(ReportLogo.Normalize("not a picture"u8.ToArray()));
        using var empty = new SKBitmap(20, 20);
        empty.Erase(SKColors.Transparent);
        Assert.Null(ReportLogo.Normalize(empty.Encode(SKEncodedImageFormat.Png, 100).ToArray()));
        Assert.Null(ReportLogo.FromFile(At("missing.png")));
        // Photo-like noise, so that half the file is really half the picture.
        using var noise = new SKBitmap(200, 200);
        var random = new Random(1);
        noise.Pixels = Enumerable.Range(0, 200 * 200).Select(_ => new SKColor((uint)random.Next() | 0xFF000000)).ToArray();
        var whole = noise.Encode(SKEncodedImageFormat.Png, 100).ToArray();
        Assert.NotNull(ReportLogo.Normalize(whole));
        Assert.Null(ReportLogo.Normalize(whole[..(whole.Length / 2)]));
    }

    [AvaloniaFact]
    public void A_damaged_logo_entry_leaves_the_other_settings_alone()
    {
        File.WriteAllText(At("settings.json"), """{ "ReportLogo": "no logo!", "ReportEngineer": "Test Engineer", "Workers": 12 }""");
        var model = new MainViewModel();
        try
        {
            model.AttachSettings(new SettingsStore(At("settings.json")));
            Assert.Null(model.ReportLogo);
            Assert.Equal("Test Engineer", model.ReportEngineer);
            Assert.Equal(12, model.Workers);
        }
        finally { model.DisposeVault(); }
    }

    [Fact]
    public void A_very_long_name_does_not_stop_the_excel_export()
    {
        Analysis(new(new string('&', 500))).ExportExcel(At("a.xlsx"), "full");
        Assert.All(Headers(At("a.xlsx")), h => Assert.True(h.Length <= 255));
    }

    [AvaloniaFact]
    public void Settings_page_keeps_the_branding_for_the_next_start()
    {
        File.WriteAllBytes(At("logo.png"), Picture());
        File.WriteAllText(At("bad.png"), "not a picture");
        var first = new MainViewModel();
        var second = new MainViewModel();
        try
        {
            first.AttachSettings(new SettingsStore(At("settings.json")));
            first.Settings.Organization = "Example Network Services";
            first.Settings.Engineer = "Test Engineer";
            Assert.True(first.Settings.UseLogo(At("logo.png")));
            Assert.False(first.Settings.UseLogo(At("bad.png")));
            Assert.Contains("not a usable picture", first.Settings.LogoText);
            Assert.NotNull(first.Settings.LogoPreview);
            File.Delete(At("logo.png"));

            second.AttachSettings(new SettingsStore(At("settings.json")));
            Assert.Equal("Example Network Services", second.Settings.Organization);
            Assert.Equal("Test Engineer", second.Branding.Engineer);
            Assert.NotNull(second.Settings.LogoPreview);
            Assert.NotEmpty(second.Branding.LogoPng!);

            Assert.StartsWith("Prepared by: Example Network Services", second.LogFileText);
            Assert.EndsWith(second.Logs, second.LogFileText);

            second.Settings.ClearLogoCommand.Execute(null);
            Assert.Null(second.Settings.LogoPreview);
            Assert.Null(new SettingsStore(At("settings.json")).Load().ReportLogo);
        }
        finally
        {
            first.DisposeVault();
            second.DisposeVault();
        }
    }
}
