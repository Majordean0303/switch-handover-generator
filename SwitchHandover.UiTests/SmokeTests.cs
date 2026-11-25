using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.Threading;
using Xunit;
using SwitchHandover.Desktop;

[assembly: AvaloniaTestApplication(typeof(SwitchHandover.UiTests.TestAppBuilder))]
namespace SwitchHandover.UiTests;

public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .UseSkia()
            .WithInterFont();
}

public class SmokeTests
{
    [AvaloniaFact]
    public void Window_loads_in_system_light_and_dark_themes_with_system_default()
    {
        var window = new MainWindow();
        try
        {
            window.Show();
            var model = Assert.IsType<MainViewModel>(window.DataContext);
            Assert.Equal(0, model.CurrentThemeIndex);
            Assert.Equal(ThemeVariant.Default, Application.Current!.RequestedThemeVariant);

            foreach (var theme in new[] { ThemeVariant.Default, ThemeVariant.Light, ThemeVariant.Dark })
            {
                Application.Current!.RequestedThemeVariant = theme;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                Assert.True(window.IsVisible);
                Assert.True(window.Bounds.Width > 0);
                Assert.True(window.TryFindResource("TextFillColorPrimaryBrush", theme, out var brush));
                Assert.NotNull(brush);
            }

            Assert.Equal("Neighbor Ports", model.CsvKinds[0].Label);
            Assert.Contains("show cdp neighbors detail", model.SwitchCommandsText);
            Assert.Equal("https://github.com/LazyAutomatar/switch-handover-generator", model.RepositoryUrl);

            model.OpenCommandsOverlayCommand.Execute(null);
            Assert.True(model.IsCommandsOverlayOpen);
            model.OpenAboutOverlayCommand.Execute(null);
            Assert.False(model.IsCommandsOverlayOpen);
            Assert.True(model.IsAboutOverlayOpen);
            model.CloseAboutOverlayCommand.Execute(null);
            Assert.False(model.IsAboutOverlayOpen);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Offline_analysis_populates_reports_and_drawio_export()
    {
        var window = new MainWindow();
        var drawIoPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".drawio");
        try
        {
            window.Show();
            var model = Assert.IsType<MainViewModel>(window.DataContext);
            model.Site = "Lab";
            model.InputPaths = Path.Combine(AppContext.BaseDirectory, "Fixtures", "access.txt");
            Assert.True(model.HasInputPaths);
            Assert.Contains("access.txt", model.InputSummary);
            await model.AnalyzeAsync();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            Assert.Single(model.Switches);
            Assert.Equal(2, model.Ports.Count);
            Assert.Equal(2, model.Diagram!.Links.Count);
            Assert.Same(model.Analysis!.Layout, model.Diagram);

            await model.ExportAsync(drawIoPath, "drawio");
            Assert.True(File.Exists(drawIoPath));
            Assert.Empty(model.Diagram!.Containers);
            var xml = await File.ReadAllTextAsync(drawIoPath);
            Assert.Contains("<mxfile", xml);
            Assert.Contains("ACCESS-01", xml);
            Assert.DoesNotContain("container_", xml);

            var bundlePath = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".zip");
            try
            {
                await model.ExportAsync(bundlePath, "zip");
                Assert.True(File.Exists(bundlePath));
                using var archive = System.IO.Compression.ZipFile.OpenRead(bundlePath);
                Assert.Contains(archive.Entries, e => e.Name.Equals("Handover_Topology.drawio", StringComparison.OrdinalIgnoreCase));
                Assert.Contains(archive.Entries, e => e.Name.Equals("Complete_Handover.xlsx", StringComparison.OrdinalIgnoreCase));
            }
            finally
            {
                if (File.Exists(bundlePath)) File.Delete(bundlePath);
            }

            model.Search = "CORE-01";
            Assert.Equal(2, model.Ports.Count);

            model.ManagementVlan = "999";
            await model.AnalyzeAsync();
            Assert.True(model.IsAlertOverlayOpen);
            Assert.Equal("Management VLAN Not Found", model.AlertTitle);
            model.CloseAlertOverlayCommand.Execute(null);
            Assert.False(model.IsAlertOverlayOpen);
        }
        finally
        {
            window.Close();
            if (File.Exists(drawIoPath)) File.Delete(drawIoPath);
        }
    }
}
