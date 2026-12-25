using System.Globalization;
using Avalonia;
using Avalonia.Platform;
using Avalonia.Skia.Helpers;
using SkiaSharp;
using SwitchHandover.Core.Services;

namespace SwitchHandover.Desktop;

/// <summary>
/// Writes the handover report as a PDF: heading with contents, topology diagram and the report tables.
/// Uses SkiaSharp and the Inter font, which the app already ships for its window.
/// </summary>
public static class HandoverPdfExporter
{
    const float PageWidth = 842, PageHeight = 595, Margin = 32, Bottom = PageHeight - 40; // A4 landscape, in points
    const float TextSize = 7.5f, LineHeight = 9.5f, CellPadding = 4;

    static readonly SKColor Ink = new(0x0F, 0x17, 0x2A), Soft = new(0x47, 0x55, 0x69), Rule = new(0xCB, 0xD5, 0xE1),
        HeadFill = new(0x1E, 0x29, 0x3B), Stripe = new(0xF1, 0xF5, 0xF9), LinkInk = new(0x07, 0x59, 0x85), Accent = new(0x02, 0x84, 0xC7);

    static readonly (string Name, string Color)[] Legend =
        [("Port-channel", "#8B5CF6"), ("Fiber", "#E5A93C"), ("Copper", "#5C768D"), ("Access point", "#10B981")];

    /// <summary>The topology as a vector picture in its light colours. Must run on the UI thread.</summary>
    public static async Task<SKPicture?> DrawTopologyAsync(HandoverAnalysis analysis)
    {
        if (analysis.Layout is not { Width: > 0, Height: > 0, Nodes.Count: > 0 } layout) return null;
        // A canvas outside a window finds no theme and falls back to dark text on white: right for paper.
        var canvas = new TopologyCanvas { Diagram = layout, Graph = analysis.Graph };
        var size = new Size(layout.Width * TopologyCanvas.UnitScale, layout.Height * TopologyCanvas.UnitScale);
        canvas.Measure(size);
        canvas.Arrange(new Rect(size));
        using var recorder = new SKPictureRecorder();
        var target = recorder.BeginRecording(new SKRect(0, 0, (float)size.Width, (float)size.Height));
        await DrawingContextHelper.RenderAsync(target, canvas, new Rect(size), new Vector(96, 96));
        return recorder.EndRecording();
    }

    public static void Export(HandoverAnalysis analysis, SKPicture? topology, string path, CancellationToken token = default) =>
        HandoverAnalysis.WriteAtomic(path, p =>
        {
            using var writer = new Writer(analysis, topology, token);
            writer.Write(p);
        });

    /// <summary>The words of the first page, for the tests.</summary>
    internal static List<string> FirstPage(HandoverAnalysis analysis)
    {
        using var writer = new Writer(analysis, null, default);
        writer.LayOut();
        return writer.Heading;
    }

    internal sealed record Table(string Title, string[] Columns, List<string[]> Rows);

    static Table Make<T>(string title, IEnumerable<T> items, params (string Name, Func<T, object?> Value)[] columns) =>
        new(title, columns.Select(c => c.Name).ToArray(), items.Select(item => columns
            .Select(c => Convert.ToString(c.Value(item), CultureInfo.InvariantCulture)?.Trim() ?? "").ToArray()).ToList());

    internal static List<Table> Tables(HandoverAnalysis a) => new List<Table>
    {
        Make("Health Audit", a.AuditFindings, ("Severity", x => x.Severity), ("Category", x => x.Category), ("Hostname", x => x.Hostname),
            ("Device IP", x => x.DeviceIp), ("Target", x => x.Target), ("Finding", x => x.Finding), ("Recommendation", x => x.Recommendation)),
        Make("Switch Details", a.Switches, ("Hostname", x => x.Hostname), ("Stack Member", x => x.StackMember), ("IP Address", x => x.IpAddress),
            ("Device Type", x => x.DeviceType), ("Make", x => x.Make), ("Model", x => x.Model), ("Sr No.", x => x.SrNo), ("Firmware Version", x => x.FirmwareVersion),
            ("Uptime", x => x.Uptime), ("Total Ports", x => x.TotalPorts), ("MAC Address", x => x.MacAddress), ("Default Gateway", x => x.DefaultGateway),
            ("NTP Server", x => x.NtpServer), ("Active Power Supplies", x => x.ActivePowerSupplies)),
        Make("Port Capacity", a.Capacities, ("Hostname", x => x.Hostname), ("Device IP", x => x.DeviceIp), ("Model", x => x.Model),
            ("Total Physical Ports", x => x.TotalPhysicalPorts), ("Connected (Up)", x => x.ConnectedUpPorts), ("Free (Down)", x => x.FreeDownPorts),
            ("Admin Down", x => x.AdminDownPorts), ("Err-Disabled", x => x.ErrDisabledPorts), ("Access Ports", x => x.AccessPorts),
            ("Trunk Ports", x => x.TrunkPorts), ("Routed Ports", x => x.RoutedPorts), ("Total SFPs", x => x.TotalSfps),
            ("Active SFPs", x => x.ActiveSfps), ("Utilization %", x => x.UtilizationPercent)),
        Make("Port Mapping", a.Ports, ("Hostname", x => x.Hostname), ("Device IP", x => x.DeviceIp), ("Port No.", x => x.PortNo),
            ("Description", x => x.Description), ("State", x => x.State), ("Mode", x => x.Mode), ("VLAN ID", x => x.VlanId),
            ("Neighbour Hostname", x => x.NeighbourHostname), ("Neighbour Device IP", x => x.NeighbourDeviceIp), ("Neighbour Port No.", x => x.NeighbourPortNo)),
        Make("Port-Channels", a.PortChannels, ("Hostname", x => x.Hostname), ("Device IP", x => x.DeviceIp), ("Bundle ID", x => x.BundleId),
            ("Protocol Mode", x => x.ProtocolMode), ("Mode", x => x.Mode), ("VLAN ID", x => x.VlanId), ("Member Ports", x => x.MemberPorts),
            ("Member Count", x => x.MemberCount), ("Peer Hostname", x => x.PeerHostname)),
        Make("VLAN & Subnets", a.Vlans, ("Hostname", x => x.Hostname), ("Device IP", x => x.DeviceIp), ("VLAN ID", x => x.VlanId), ("VLAN Name", x => x.VlanName),
            ("SVI IP Address", x => x.SviIpAddress), ("Subnet Mask", x => x.SubnetMask), ("SVI State", x => x.SviState), ("Gateway VIP", x => x.GatewayVip),
            ("DHCP Helpers", x => x.DhcpHelpers)),
        Make("SFP Inventory", a.Sfps, ("Hostname", x => x.Hostname), ("Device IP", x => x.DeviceIp), ("Interface", x => x.Interface),
            ("Description", x => x.Description), ("PID", x => x.Pid), ("Serial Number", x => x.SerialNumber), ("In Use", x => x.InUse))
    }.Where(t => t.Rows.Count > 0).ToList();

    sealed class Page(float width, float height)
    {
        public readonly float Width = width, Height = height;
        public readonly List<Action<SKCanvas>> Items = [];
    }

    sealed class Writer : IDisposable
    {
        readonly HandoverAnalysis _analysis;
        readonly SKPicture? _topology;
        readonly CancellationToken _token;
        readonly ReportBranding _branding;
        readonly SKTypeface _regular = Load("Regular"), _bold = Load("Bold");
        readonly Dictionary<int, SKTypeface> _others = [];
        readonly List<Page> _pages = [];
        readonly List<(string Title, int Rows, int Page)> _sections = [];
        float _y;

        public Writer(HandoverAnalysis analysis, SKPicture? topology, CancellationToken token) =>
            (_analysis, _topology, _token, _branding) = (analysis, topology, token, analysis.Branding ?? new());

        static SKTypeface Load(string weight)
        {
            using var stream = AssetLoader.Open(new Uri($"avares://Avalonia.Fonts.Inter/Assets/Inter-{weight}.ttf"));
            return SKTypeface.FromStream(stream) ?? throw new InvalidOperationException("The report font could not be loaded.");
        }

        /// <summary>The words of the first page in drawing order, for the tests.</summary>
        public List<string> Heading { get; } = [];

        // Pages are laid out first, so the contents and the footers know every page number.
        public void LayOut()
        {
            AddPage();
            if (_topology is not null) AddTopology(_topology);
            foreach (var table in Tables(_analysis)) AddTable(table);
            AddHeading(_pages[0]);
        }

        public void Write(string path)
        {
            LayOut();
            // Built in memory and saved by .NET: when SkiaSharp itself cannot write a file, it takes the whole program down.
            using var stream = new MemoryStream();
            var info = new SKDocumentPdfMetadata
            {
                Title = "Switch Handover Report", Author = _branding.Organization, Creator = "Switch Handover Generator",
                Creation = DateTime.Now, Modified = DateTime.Now, RasterDpi = 150, EncodingQuality = 90
            };
            using (var document = SKDocument.CreatePdf(stream, info) ?? throw new IOException("The PDF file could not be created."))
            {
                for (int i = 0; i < _pages.Count; i++)
                {
                    _token.ThrowIfCancellationRequested();
                    var page = _pages[i];
                    var canvas = document.BeginPage(page.Width, page.Height);
                    foreach (var item in page.Items) item(canvas);
                    float foot = page.Height - 20;
                    Draw(canvas, _branding.Organization, Margin, foot, TextSize, Soft, false, page.Width / 2);
                    var number = $"Page {i + 1} of {_pages.Count}";
                    Draw(canvas, number, page.Width - Margin - Measure(number, TextSize, false), foot, TextSize, Soft, false);
                    document.EndPage();
                }
                document.Close();
            }
            using var file = File.Create(path);
            stream.WriteTo(file);
        }

        void AddPage(float width = PageWidth, float height = PageHeight)
        {
            _pages.Add(new(width, height));
            _y = Margin;
        }

        void Add(Action<SKCanvas> item) => _pages[^1].Items.Add(item);

        void AddSection(string title, int rows)
        {
            string target = "section" + _sections.Count;
            _sections.Add((title, rows, _pages.Count));
            float y = _y;
            Add(canvas =>
            {
                using var name = SKData.CreateCopy(System.Text.Encoding.ASCII.GetBytes(target + "\0"));
                canvas.DrawNamedDestinationAnnotation(new SKPoint(0, Math.Max(0, y - 6)), name);
                Draw(canvas, title, Margin, y + 13, 14, Ink, true);
            });
            _y += 22;
        }

        /// <summary>First page: what and where, by whom, the site in figures, then contents beside the switches.</summary>
        void AddHeading(Page page)
        {
            const float right = PageWidth - Margin, column = 330, second = 412;
            void Put(string text, float x, float y, float size, SKColor color, bool bold = false, float width = 0)
            {
                if (width > 0) text = Fit(text, width, size, bold, 1)[0];
                Heading.Add(text);
                page.Items.Add(canvas => Draw(canvas, text, x, y, size, color, bold));
            }
            void Line(float x, float y, float width, float height, SKColor color) => page.Items.Add(canvas =>
            {
                using var paint = new SKPaint { Color = color };
                canvas.DrawRect(x, y, width, height, paint);
            });
            static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

            float textRoom = right - Margin;
            if (_branding.LogoPng is { Length: > 0 } png && SKImage.FromEncodedData(png) is { } logo)
            {
                float scale = Math.Min(1, Math.Min(200f / logo.Width, 64f / logo.Height));
                var place = SKRect.Create(right - logo.Width * scale, Margin + 4, logo.Width * scale, logo.Height * scale);
                textRoom = place.Left - Margin - 24;
                page.Items.Add(canvas =>
                {
                    using (logo)
                    using (var paint = new SKPaint { FilterQuality = SKFilterQuality.High })
                        canvas.DrawImage(logo, place, paint);
                });
            }

            Put("Switch Handover Report", Margin, Margin + 30, 28, Ink, true);
            float y = Margin + 56;
            foreach (var line in Fit(ReportBranding.LocationText(_analysis.Switches), textRoom, 15, false, 2))
            {
                Put(line, Margin, y, 15, Soft);
                y += 19;
            }
            y = Math.Max(y, Margin + 78);
            Line(Margin, y, right - Margin, 2, Accent);

            // Only what is filled in takes a place.
            var facts = new[]
            {
                ("Date", DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)),
                ("Prepared by", _branding.Organization), ("Engineer", _branding.Engineer)
            }.Where(f => f.Item2.Length > 0).ToList();
            float x = Margin, low = y;
            foreach (var (name, value) in facts)
            {
                float width = name == "Date" ? 150 : 300, at = y + 34;
                Put(name, x, y + 20, 9, Soft);
                foreach (var line in Fit(value, width - 16, 11, true, 3))
                {
                    Put(line, x, at, 11, Ink, true);
                    low = Math.Max(low, at);
                    at += 14;
                }
                x += width;
            }
            y = low + 22;

            var site = ReportFigures.From(_analysis.Switches, _analysis.Capacities, _analysis.Vlans, _analysis.AuditFindings);
            var (switches, figures) = (site.Switches, site.Band);
            Line(Margin, y, right - Margin, 66, Stripe);
            float step = (right - Margin) / figures.Count;
            for (int i = 0; i < figures.Count; i++)
            {
                float at = Margin + i * step;
                if (i > 0) Line(at, y + 14, 1, 38, Rule);
                Put(Number(figures[i].Value), at + 16, y + 34, 24, figures[i].Color is { } color ? SKColor.Parse(color) : Ink, true);
                Put(figures[i].Name, at + 16, y + 51, 9.5f, Soft);
            }
            y += 66 + 30;

            Put("Contents", Margin, y, 13, Ink, true);
            Put("Rows", Margin + 240, y, 9, Soft);
            Put("Page", Margin + 298, y, 9, Soft);
            for (int i = 0; i < _sections.Count; i++)
            {
                var (title, rows, number) = _sections[i];
                string target = "section" + i;
                float line = y + 23 + i * 21;
                Put(title, Margin, line, 11, LinkInk);
                if (rows > 0) Put(Number(rows), Margin + 240, line, 11, Ink);
                Put(Number(number), Margin + 298, line, 11, Ink);
                Line(Margin, line + 7, column, 0.5f, Rule);
                page.Items.Add(canvas =>
                {
                    using var name = SKData.CreateCopy(System.Text.Encoding.ASCII.GetBytes(target + "\0"));
                    canvas.DrawLinkDestinationAnnotation(new SKRect(Margin, line - 13, Margin + column, line + 7), name);
                });
            }

            float list = right - second;
            if (switches.Count > 0) Put("Switches", second, y, 13, Ink, true);
            int room = Math.Max(1, (int)((Bottom - 34 - (y + 23)) / 21) + 1);
            int shown = switches.Count <= room ? switches.Count : room - 1;
            // A long address (IPv6) is shown whole: its end is what tells two switches apart.
            float address = switches.Take(shown).Select(s => Measure(s.IpAddress, 10, false)).Append(list - 308).Max() + 1;
            address = Math.Min(address, 230);
            float model = address > list - 300 ? 70 : 120, host = list - address - model - 18;
            for (int i = 0; i < shown; i++)
            {
                float line = y + 23 + i * 21;
                Put(switches[i].Hostname, second, line, 11, Ink, true, host);
                Put(switches[i].Model, second + host + 10, line, 10, Soft, false, model);
                Put(switches[i].IpAddress, right - address, line, 10, Soft, false, address);
                Line(second, line + 7, list, 0.5f, Rule);
            }
            if (shown < switches.Count) Put($"and {Number(switches.Count - shown)} more, see Switch Details", second, y + 23 + shown * 21, 10, Soft);

            if (_analysis.AllPorts.Count > 0)
                Put($"The complete port configuration ({Number(_analysis.AllPorts.Count)} rows) is in the Excel workbook and the CSV export.", Margin, Bottom - 6, 8.5f, Soft);
        }

        /// <summary>The diagram on its own page. A large site gets a larger page, so its text can still be read.</summary>
        void AddTopology(SKPicture picture)
        {
            const float top = Margin + 26, smallest = 0.5f;
            var size = picture.CullRect;
            float width = Math.Clamp(size.Width * smallest + 2 * Margin, PageWidth, 14000), height = Math.Clamp(size.Height * smallest + top + 40, PageHeight, 14000);
            AddPage(width, height);
            AddSection("Topology", 0);
            float scale = Math.Min(1, Math.Min((width - 2 * Margin) / size.Width, (height - top - 40) / size.Height));
            float x = (width - size.Width * scale) / 2;
            Add(canvas =>
            {
                // Same names and colours as the legend beside the diagram in the app.
                float at = width - Margin;
                foreach (var (name, color) in Legend.Reverse())
                {
                    at -= Measure(name, 8, false);
                    Draw(canvas, name, at, Margin + 11, 8, Soft, false);
                    using var line = new SKPaint { Color = SKColor.Parse(color), StrokeWidth = 2 };
                    canvas.DrawLine(at - 20, Margin + 8, at - 5, Margin + 8, line);
                    at -= 34;
                }
            });
            Add(canvas =>
            {
                canvas.Save();
                canvas.Translate(x, top);
                canvas.Scale(scale);
                canvas.DrawPicture(picture);
                canvas.Restore();
            });
            _y = float.MaxValue;
        }

        void AddTable(Table table)
        {
            var widths = Widths(table);
            var head = Lines(table.Columns, widths, true);
            float headHeight = Height(head);
            // A title never stands alone at the end of a page.
            if (_pages.Count == 1 || _y + 40 + headHeight + 3 * (LineHeight + 2 * CellPadding) > Bottom) AddPage();
            else _y += 18;
            AddSection(table.Title, table.Rows.Count);
            AddRow(head, widths, headHeight, HeadFill, SKColors.White, true);
            for (int i = 0; i < table.Rows.Count; i++)
            {
                _token.ThrowIfCancellationRequested();
                var lines = Lines(table.Rows[i], widths, false);
                float height = Height(lines);
                if (_y + height > Bottom)
                {
                    AddPage();
                    AddRow(head, widths, headHeight, HeadFill, SKColors.White, true);
                }
                AddRow(lines, widths, height, i % 2 == 1 ? Stripe : SKColors.White, Ink, false);
            }
        }

        static float Height(List<string>[] cells) => cells.Max(c => c.Count) * LineHeight + 2 * CellPadding - 1;

        List<string>[] Lines(string[] cells, float[] widths, bool bold)
        {
            // One cell must fit on a page; nothing a switch prints comes near this length.
            const int most = 45;
            return cells.Select((cell, i) =>
            {
                var lines = Wrap(cell, widths[i] - 2 * CellPadding, TextSize, bold);
                if (lines.Count <= most) return lines;
                return [.. lines.Take(most - 1), "… (full text in the Excel workbook)"];
            }).ToArray();
        }

        void AddRow(List<string>[] cells, float[] widths, float height, SKColor fill, SKColor ink, bool bold)
        {
            float top = _y;
            Add(canvas =>
            {
                using var paint = new SKPaint { Color = fill };
                canvas.DrawRect(Margin, top, widths.Sum(), height, paint);
                paint.Color = Rule;
                canvas.DrawRect(Margin, top + height - 0.5f, widths.Sum(), 0.5f, paint);
                float x = Margin;
                for (int i = 0; i < cells.Length; x += widths[i++])
                    for (int n = 0; n < cells[i].Count; n++)
                        Draw(canvas, cells[i][n], x + CellPadding, top + CellPadding + 6.5f + n * LineHeight, TextSize, ink, bold);
            });
            _y += height;
        }

        /// <summary>Each column as wide as its text, made narrower down to its longest word when the page is full.</summary>
        float[] Widths(Table table)
        {
            const float room = PageWidth - 2 * Margin;
            int count = table.Columns.Length;
            var wanted = new float[count];
            var least = new float[count];
            for (int c = 0; c < count; c++)
            {
                void Use(string text, bool bold)
                {
                    wanted[c] = Math.Max(wanted[c], Math.Min(260, Measure(text, TextSize, bold) + 2 * CellPadding + 1));
                    foreach (var word in text.Split(' '))
                        least[c] = Math.Max(least[c], Math.Min(110, Measure(word, TextSize, bold) + 2 * CellPadding + 1));
                }
                Use(table.Columns[c], true);
                foreach (var row in table.Rows) Use(row[c], false);
            }
            float total = wanted.Sum(), floor = least.Sum();
            if (total <= room) return wanted.Select(w => w * Math.Min(room / total, 1.6f)).ToArray();
            if (floor >= room) return least.Select(w => w * room / floor).ToArray();
            float share = (room - floor) / (total - floor);
            return wanted.Select((w, i) => least[i] + (w - least[i]) * share).ToArray();
        }

        List<string> Wrap(string text, float width, float size, bool bold)
        {
            var lines = new List<string>();
            foreach (var paragraph in text.Split('\n', StringSplitOptions.TrimEntries))
            {
                string line = "";
                foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    string next = line.Length == 0 ? word : line + " " + word;
                    if (Measure(next, size, bold) <= width) { line = next; continue; }
                    if (line.Length > 0) lines.Add(line);
                    line = word;
                    while (line.Length > 1 && Measure(line, size, bold) > width)
                    {
                        // The longest beginning that fits, found by halving: a very long word must not take seconds.
                        int take = 1, over = line.Length;
                        while (over - take > 1)
                        {
                            int middle = (take + over) / 2;
                            if (Measure(line[..middle], size, bold) <= width) take = middle; else over = middle;
                        }
                        if (char.IsHighSurrogate(line[take - 1]) && take < line.Length) take = take > 1 ? take - 1 : 2;
                        lines.Add(line[..take]);
                        line = line[take..];
                    }
                }
                lines.Add(line);
            }
            return lines;
        }

        /// <summary>At most so many lines; "…" shows that something is missing.</summary>
        List<string> Fit(string text, float width, float size, bool bold, int most)
        {
            var lines = Wrap(text, width, size, bold);
            if (lines.Count <= most) return lines;
            var last = Wrap(lines[most - 1], width - Measure("…", size, bold), size, bold)[0];
            return [.. lines.Take(most - 1), last + "…"];
        }

        // Exact letter widths: rounding them to whole pixels spreads small text and puts gaps into copied words.
        static SKFont Font(SKTypeface face, float size) => new(face, size) { Subpixel = true, LinearMetrics = true, Hinting = SKFontHinting.None };

        float Measure(string text, float size, bool bold)
        {
            float width = 0;
            foreach (var (part, face) in Parts(text, bold))
            {
                using var font = Font(face, size);
                width += font.MeasureText(face.GetGlyphs(part));
            }
            return width;
        }

        void Draw(SKCanvas canvas, string text, float x, float y, float size, SKColor color, bool bold, float width = 0)
        {
            if (text.Length == 0) return;
            if (width > 0) text = Fit(text, width, size, bold, 1)[0];
            using var paint = new SKPaint { Color = color, IsAntialias = true };
            foreach (var (part, face) in Parts(text, bold))
            {
                using var font = Font(face, size);
                canvas.DrawText(part, x, y, font, paint);
                x += font.MeasureText(face.GetGlyphs(part));
            }
        }

        /// <summary>Splits text where Inter has no character, for example in Hindi or Chinese names, and picks an installed font there.</summary>
        IEnumerable<(string Text, SKTypeface Face)> Parts(string text, bool bold)
        {
            var main = bold ? _bold : _regular;
            if (main.ContainsGlyphs(text)) return text.Length == 0 ? [] : [(text, main)];
            var parts = new List<(string, SKTypeface)>();
            foreach (var rune in text.EnumerateRunes())
            {
                var face = main.ContainsGlyph(rune.Value) ? main : Other(rune.Value) ?? main;
                if (parts.Count > 0 && ReferenceEquals(parts[^1].Item2, face)) parts[^1] = (parts[^1].Item1 + rune, face);
                else parts.Add((rune.ToString(), face));
            }
            return parts;
        }

        SKTypeface? Other(int character)
        {
            foreach (var known in _others.Values)
                if (known.ContainsGlyph(character)) return known;
            return SKFontManager.Default.MatchCharacter(character) is { } found ? _others[character] = found : null;
        }

        public void Dispose()
        {
            _regular.Dispose();
            _bold.Dispose();
            foreach (var face in _others.Values) face.Dispose();
        }
    }
}
