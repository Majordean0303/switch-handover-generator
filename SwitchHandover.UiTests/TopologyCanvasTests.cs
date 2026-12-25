using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SwitchHandover.Core.Services;
using SwitchHandover.Desktop;
using VisioCreator.Core.Layout;
using VisioCreator.Core.Parsing;
using Xunit;

namespace SwitchHandover.UiTests;

public class TopologyCanvasTests
{
    /// <summary>An invented site: a core, access switches on two-cable port-channels, and access points.</summary>
    static HandoverAnalysis Site(int access, int accessPoints)
    {
        var core = new ParsedBackup { Hostname = "LAB-CORE-01", ManagementIp = "192.0.2.1", Model = "C9500-48Y4C" };
        var backups = new List<ParsedBackup> { core };
        for (int i = 1; i <= access; i++)
        {
            var sw = new ParsedBackup { Hostname = $"LAB-ACCESS-{i:D3}", ManagementIp = $"198.51.{100 + i / 200}.{i % 200 + 1}", Model = "C9300-48P" };
            for (int m = 1; m <= 2; m++)
                sw.Neighbors.Add(new ParsedNeighbor { LocalPort = $"Te1/1/{m}", RemoteHostname = "LAB-CORE-01", RemotePort = $"Te{m}/0/{i}", RemoteIp = "192.0.2.1" });
            sw.PortChannels.Add(new ParsedPortChannel { Id = "1", MemberPorts = ["Te1/1/1", "Te1/1/2"] });
            core.PortChannels.Add(new ParsedPortChannel { Id = $"{i}", MemberPorts = [$"Te1/0/{i}", $"Te2/0/{i}"] });
            for (int a = 1; a <= accessPoints; a++)
                sw.Neighbors.Add(new ParsedNeighbor { LocalPort = $"Gi1/0/{a}", RemoteHostname = $"LAB-AP-{i:D3}-{a}", RemotePort = "Gi0", Platform = "cisco C9130AXI" });
            backups.Add(sw);
        }
        return HandoverAnalysis.Build([new() { Hostname = "LAB-CORE-01", IpAddress = "192.0.2.1", Model = "C9500-48Y4C" }], [], backups: backups);
    }

    static (MainWindow Window, MainViewModel Model, TopologyCanvas Canvas, ScrollViewer Viewer) Open(HandoverAnalysis site)
    {
        var window = new MainWindow { Width = 1440, Height = 900 };
        window.Show();
        var model = Assert.IsType<MainViewModel>(window.DataContext);
        model.SetAnalysis(site);
        model.SelectedTabIndex = MainViewModel.TopologyTabIndex;
        Settle(window);
        var canvas = window.FindControl<TopologyCanvas>("TopologyPreview")!;
        return (window, model, canvas, Assert.IsType<ScrollViewer>(canvas.Parent));
    }

    static void Settle(Window window)
    {
        for (int i = 0; i < 3; i++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(2);
        }
    }

    static Point OnWindow(Window window, TopologyCanvas canvas, double x, double y) =>
        canvas.TranslatePoint(new Point(x * canvas.Scale, y * canvas.Scale), window)!.Value;

    static void Save(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("SHG_CAPTURE_SCREENSHOT_DIR") is not { Length: > 0 } dir) return;
        Directory.CreateDirectory(dir);
        for (int i = 0; i < 8; i++) { Thread.Sleep(40); Settle(window); }
        using var frame = window.CaptureRenderedFrame();
        frame!.Save(Path.Combine(dir, name));
    }

    [AvaloniaFact]
    public void Fit_shows_the_whole_diagram_and_the_slider_follows()
    {
        var (window, model, canvas, viewer) = Open(Site(6, 3));
        try
        {
            window.FindControl<Button>("FitTopologyButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Settle(window);
            Assert.Equal(canvas.Scale, model.DiagramScale);
            Assert.InRange(viewer.Extent.Width, 1, viewer.Viewport.Width);
            Assert.InRange(viewer.Extent.Height, 1, viewer.Viewport.Height);
            Save(window, "canvas-fit-dark.png");
            model.SetTheme(2);
            Save(window, "canvas-fit-light.png");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Wheel_zooms_around_the_pointer_and_dragging_the_background_moves_the_view()
    {
        var (window, model, canvas, viewer) = Open(Site(6, 3));
        try
        {
            model.DiagramScale = 100;
            Settle(window);
            viewer.Offset = new Vector(200, 100);
            Settle(window);
            var start = viewer.Offset;
            var spot = viewer.TranslatePoint(new Point(300, 200), window)!.Value;
            var before = window.TranslatePoint(spot, canvas)!.Value / canvas.Scale;
            window.MouseWheel(spot, new Vector(0, 1));
            Settle(window);
            Assert.Equal(112, canvas.Scale);
            Assert.Equal(112, model.DiagramScale);
            var after = window.TranslatePoint(spot, canvas)!.Value / canvas.Scale;
            Assert.InRange(Math.Abs(after.X - before.X) + Math.Abs(after.Y - before.Y), 0, 0.05);

            // The strip above the devices is free of devices and cables.
            viewer.Offset = new Vector(300, 0);
            Settle(window);
            var free = viewer.TranslatePoint(new Point(400, 5), window)!.Value;
            window.MouseDown(free, MouseButton.Left);
            window.MouseMove(free - new Point(120, 0));
            window.MouseUp(free - new Point(120, 0), MouseButton.Left);
            Settle(window);
            Assert.Equal(420, viewer.Offset.X, 1);
            Assert.NotEqual(start, viewer.Offset);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_click_highlights_a_device_or_cable_and_a_drag_moves_only_the_device()
    {
        var (window, model, canvas, _) = Open(Site(4, 0));
        try
        {
            canvas.Fit();
            Settle(window);
            var node = model.Diagram!.Nodes["LAB-ACCESS-002"];
            var (x, y) = (node.X, node.Y);
            var middle = OnWindow(window, canvas, node.CenterX, node.CenterY);
            window.MouseDown(middle, MouseButton.Left);
            window.MouseMove(middle + new Point(1, 1));
            window.MouseUp(middle, MouseButton.Left);
            Assert.Equal("LAB-ACCESS-002", canvas.SelectedNodeId);
            Assert.Equal((x, y), (node.X, node.Y));

            window.MouseDown(middle, MouseButton.Left);
            window.MouseMove(middle + new Point(0, 40));
            window.MouseUp(middle + new Point(0, 40), MouseButton.Left);
            Settle(window);
            Assert.True(node.Y > y, "the device did not move");

            var link = model.Diagram.Links.First(l => l.A == "LAB-ACCESS-003" || l.B == "LAB-ACCESS-003");
            var (a, b) = link.Points.Zip(link.Points.Skip(1)).MaxBy(p => Math.Abs(p.First.X - p.Second.X) + Math.Abs(p.First.Y - p.Second.Y));
            window.MouseDown(OnWindow(window, canvas, (a.X + b.X) / 2, (a.Y + b.Y) / 2), MouseButton.Left);
            window.MouseUp(OnWindow(window, canvas, (a.X + b.X) / 2, (a.Y + b.Y) / 2), MouseButton.Left);
            Assert.Null(canvas.SelectedNodeId);
            Assert.NotNull(canvas.SelectedLink);
            Save(window, "canvas-cable-dark.png");

            // Moving the view keeps the highlight, a plain click on the background ends it.
            var free = OnWindow(window, canvas, 0.2, 0.2);
            window.MouseDown(free, MouseButton.Left);
            window.MouseMove(free + new Point(30, 0));
            window.MouseUp(free + new Point(30, 0), MouseButton.Left);
            Assert.NotNull(canvas.SelectedLink);
            window.MouseDown(free, MouseButton.Left);
            window.MouseUp(free, MouseButton.Left);
            Assert.Null(canvas.SelectedLink);

            model.ResetLayout();
            Assert.Null(canvas.SelectedLink);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Reset_layout_keeps_port_channels_together()
    {
        var (window, model, _, _) = Open(Site(3, 1));
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".drawio");
        try
        {
            static string Shape(DiagramLayout d) => string.Join("|", d.Links.Select(l => $"{l.Id},{l.BundleIndex},{l.AChannelLabel},{l.BChannelLabel},{l.SourceWire is null}"));
            var before = Shape(model.Diagram!);
            Assert.Equal(3, model.Diagram!.Links.Where(l => l.BundleIndex.HasValue).GroupBy(l => l.BundleIndex).Count(g => g.Count() == 2));
            model.ResetLayout();
            Assert.Equal(before, Shape(model.Diagram!));
            await model.ExportAsync(path, "drawio");
            var xml = System.Xml.Linq.XDocument.Load(path);
            // Three port-channels as one cable each, and three access points.
            Assert.Equal(6, xml.Descendants("mxCell").Count(c => (string?)c.Attribute("edge") == "1"));
        }
        finally
        {
            window.Close();
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [AvaloniaFact]
    public void A_large_site_stays_quick_to_draw_and_to_move()
    {
        var (window, model, canvas, _) = Open(Site(60, 6));
        try
        {
            Assert.Equal(421, model.Diagram!.Nodes.Count);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 10; i++)
            {
                model.DiagramScale = 40 + i;
                Settle(window);
                using var frame = window.CaptureRenderedFrame();
            }
            var draw = clock.ElapsedMilliseconds / 10;
            canvas.Fit();
            Settle(window);
            clock.Restart();
            using (var frame = window.CaptureRenderedFrame()) { }
            var whole = clock.ElapsedMilliseconds;
            clock.Restart();
            for (int i = 0; i < 5; i++) DiagramLayoutEngine.Reroute(model.Diagram);
            var move = clock.ElapsedMilliseconds / 5;
            var viewer = Assert.IsType<ScrollViewer>(canvas.Parent);
            Assert.InRange(viewer.Extent.Height, 1, viewer.Viewport.Height);

            // A site several times wider still fits, at a zoom below the usual steps.
            double width = model.Diagram.Width;
            model.Diagram.Width = width * 5;
            canvas.Fit();
            Settle(window);
            Assert.InRange(canvas.Scale, TopologyCanvas.MinScale, 4);
            Assert.InRange(viewer.Extent.Width, 1, viewer.Viewport.Width);
            model.Diagram.Width = width;
            canvas.Fit();
            Settle(window);

            // Cables reach the moved device once it is let go, however large the site is.
            var node = model.Diagram.Nodes["LAB-ACCESS-030"];
            var from = OnWindow(window, canvas, node.CenterX, node.CenterY);
            window.MouseDown(from, MouseButton.Left);
            for (int i = 1; i <= 6; i++) window.MouseMove(from + new Point(3 * i, 0));
            window.MouseUp(from + new Point(18, 0), MouseButton.Left);
            foreach (var link in model.Diagram.Links.Where(l => l.A == node.Id || l.B == node.Id))
            {
                var end = link.A == node.Id ? link.Points[0] : link.Points[^1];
                Assert.InRange(end.X, node.X - 0.01, node.Right + 0.01);
                Assert.InRange(end.Y, node.Y - 0.01, node.Bottom + 0.01);
            }
            Save(window, "canvas-large-dark.png");
            if (Environment.GetEnvironmentVariable("SHG_CAPTURE_SCREENSHOT_DIR") is { Length: > 0 } dir)
                File.WriteAllText(Path.Combine(dir, "timing.txt"), $"421 devices: drawing {draw} ms, whole diagram {whole} ms, moving one device {move} ms");
            // Wide limits: this guards against a hang, not against a slow test machine.
            Assert.InRange(draw, 0, 1500);
            Assert.InRange(move, 0, 3000);
        }
        finally { window.Close(); }
    }
}
