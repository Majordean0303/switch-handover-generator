using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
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
    public void Buttons_in_the_source_list_and_the_vault_list_reach_their_commands()
    {
        var window = new MainWindow { Width = 1500, Height = 1000 };
        try
        {
            window.Show();
            var model = (MainViewModel)window.DataContext!;
            model.AddInputPaths([typeof(MainWindow).Assembly.Location]);
            var pill = window.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("sourcePill"));
            var flyout = (Flyout)pill.Flyout!;
            flyout.ShowAt(pill);
            Dispatcher.UIThread.RunJobs();
            var remove = ((Control)flyout.Content!).GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "Remove"));
            Assert.Same(model.RemoveInputCommand, remove.Command);
            var scroll = remove.GetVisualAncestors().OfType<ScrollViewer>().Last();
            Assert.True(scroll.Extent.Width <= scroll.Viewport.Width, "the list is wider than its window");
            flyout.Hide();

            model.NavigateCommand.Execute("Live");
            model.IsVaultUnlocked = true;
            model.StoredCredentials.Add(new("Lab", "demo", "invented"));
            model.HasStoredCredentials = true;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var buttons = window.GetVisualDescendants().OfType<Button>().ToArray();
            Assert.Contains(buttons, b => Equals(b.Content, "Apply") && b.Command == model.ApplyCredentialToActiveCommand);
            Assert.Contains(buttons, b => Equals(b.Content, "Delete") && b.Command == model.DeleteStoredCredentialCommand);
        }
        finally { window.Close(); }
    }

    // A cast to one of our own types inside a binding works here but closes the packed program, which cannot look the type up.
    [Fact]
    public void Bindings_never_cast_to_an_own_type()
    {
        foreach (var file in Directory.GetFiles(Desktop(), "*.axaml", SearchOption.AllDirectories))
            Assert.False(System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(file), @"\{Binding[^}]*\(\w+:"), file);
    }

    private static string Desktop([System.Runtime.CompilerServices.CallerFilePath] string file = "") =>
        Path.Combine(Path.GetDirectoryName(file)!, "..", "SwitchHandover.Desktop");

    [AvaloniaFact]
    public void Window_loads_in_system_light_and_dark_themes_with_dark_default()
    {
        var window = new MainWindow();
        try
        {
            window.Show();
            var model = Assert.IsType<MainViewModel>(window.DataContext);
            Assert.Equal(1, model.CurrentThemeIndex);
            Assert.Equal(ThemeVariant.Dark, Application.Current!.RequestedThemeVariant);
            Assert.Equal("Dark Mode", model.ThemeButtonText);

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
            Assert.Equal("https://github.com/LazyAutomatar/Switch-Handover-Generator", model.RepositoryUrl);

            Assert.True(model.IsWorkspacePage);
            model.NavigateCommand.Execute("Commands");
            Assert.True(model.IsCommandsPage);
            model.NavigateCommand.Execute("About");
            Assert.False(model.IsCommandsPage);
            Assert.True(model.IsAboutPage);
            var nav = window.FindControl<FluentAvalonia.UI.Controls.NavigationView>("RootNavigation");
            Assert.NotNull(nav);
            Assert.Equal("About", (nav!.SelectedItem as FluentAvalonia.UI.Controls.NavigationViewItem)?.Tag);
            model.NavigateCommand.Execute("Workspace");
            Assert.True(model.IsWorkspacePage);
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

    [Fact]
    public void UpdateService_validates_official_repo_semver_and_sha256()
    {
        Assert.Equal("LazyAutomatar/Switch-Handover-Generator", UpdateService.GitHubRepo);
        Assert.True(UpdateService.CompareVersions("2.1.0", "2.1.0-beta.1") > 0);
        Assert.True(UpdateService.CompareVersions("2.1.0-beta.2", "2.1.0-beta.1") > 0);
        Assert.Equal(0, UpdateService.CompareVersions("2.0.0+abc123", "2.0.0"));

        var validSha = new string('a', 64);

        var httpBlocked = UpdateService.EvaluateManifest(new UpdateManifestDto
        {
            Version = "2.1.0",
            DownloadUrl = "http://github.com/LazyAutomatar/Switch-Handover-Generator/releases/download/v2.1.0/Setup.exe",
            Sha256 = validSha
        }, "2.0.0", enforceOfficialSource: true);
        Assert.False(httpBlocked.IsUpdateAvailable);
        Assert.NotNull(httpBlocked.ErrorMessage);

        var thirdPartyBlocked = UpdateService.EvaluateManifest(new UpdateManifestDto
        {
            Version = "2.1.0",
            DownloadUrl = "https://github.com/OtherUser/Switch-Handover-Generator/releases/download/v2.1.0/Setup.exe",
            Sha256 = validSha
        }, "2.0.0", enforceOfficialSource: true);
        Assert.False(thirdPartyBlocked.IsUpdateAvailable);
        Assert.NotNull(thirdPartyBlocked.ErrorMessage);

        var missingSha = UpdateService.EvaluateManifest(new UpdateManifestDto
        {
            Version = "2.1.0",
            DownloadUrl = "https://github.com/LazyAutomatar/Switch-Handover-Generator/releases/download/v2.1.0/Setup.exe",
            Sha256 = "short"
        }, "2.0.0", enforceOfficialSource: true);
        Assert.False(missingSha.IsUpdateAvailable);
        Assert.NotNull(missingSha.ErrorMessage);

        var valid = UpdateService.EvaluateManifest(new UpdateManifestDto
        {
            Version = "2.1.0",
            Title = "v2.1.0",
            ReleaseNotes = "- Parity verified",
            DownloadUrl = "https://github.com/LazyAutomatar/Switch-Handover-Generator/releases/download/v2.1.0/SwitchHandoverGenerator_Setup_v2.1.0.exe",
            Sha256 = validSha,
            FileSizeBytes = 1024
        }, "2.0.0", enforceOfficialSource: true);
        Assert.True(valid.IsUpdateAvailable);
        Assert.True(valid.FromOfficialSource);
        Assert.Null(valid.ErrorMessage);
    }

    [AvaloniaFact]
    public async Task Halvonia_settings_about_and_auto_update_pill_work_together()
    {
        var validSha = new string('b', 64);
        var fakeUpdater = new FakeUpdateService(new UpdateInfo
        {
            CurrentVersion = "2.1.0",
            LatestVersion = "9.9.0",
            IsUpdateAvailable = true,
            Title = "v9.9.0",
            ReleaseNotes = "Updated topology & UI parity",
            DownloadUrl = "https://github.com/LazyAutomatar/Switch-Handover-Generator/releases/download/v9.9.0/SwitchHandoverGenerator_Setup_v9.9.0.exe",
            Sha256 = validSha,
            FromOfficialSource = true
        });

        var model = new MainViewModel(fakeUpdater);
        try
        {
            Assert.Equal("https://buymeacoffee.com/yashn0303", AboutViewModel.BuyMeACoffeeUrl);
            Assert.NotEmpty(model.About.ChangelogHistory);

            model.NavigateCommand.Execute("Settings");
            Assert.True(model.IsSettingsPage);
            model.Settings.SelectedThemeIndex = 2; // Light
            Assert.Equal(2, model.CurrentThemeIndex);
            Assert.Equal(ThemeVariant.Light, Application.Current!.RequestedThemeVariant);
            model.Settings.SelectedUiScaleIndex = 5; // 100%
            Assert.Equal(1.0, model.Zoom, 3);
            model.NavigateCommand.Execute("Workspace");
            Assert.False(model.IsSettingsPage);

            await model.RunStartupUpdateCheckAsync(0);
            Dispatcher.UIThread.RunJobs();
            Assert.True(model.IsUpdateAvailable);
            Assert.Contains("9.9.0", model.AvailableUpdateText);
            Assert.True(model.About.IsUpdateAvailable);

            model.PromptUpdateCommand.Execute(null);
            Assert.True(model.IsAboutPage);
            Assert.True(model.About.IsReviewingUpdate);
            Assert.Contains(model.About.ChangelogHistory, c => c.VersionTag == "v9.9.0" && c.ReleaseDate == "Incoming release");
        }
        finally
        {
            model.DisposeVault();
        }
    }

    [AvaloniaFact]
    public async Task Capture_halvonia_screenshots_when_requested()
    {
        var outDir = Environment.GetEnvironmentVariable("SHG_CAPTURE_SCREENSHOT_DIR");
        if (string.IsNullOrWhiteSpace(outDir))
            return;

        Directory.CreateDirectory(outDir);
        var window = new MainWindow { Width = 1440, Height = 900 };
        try
        {
            window.Show();
            var model = Assert.IsType<MainViewModel>(window.DataContext);
            model.Site = "HQ-Campus";
            model.ManagementVlan = "99";
            model.CaptureDirectory = @"C:\Captures\HQ-Campus";
            model.InputPaths = string.Join(Environment.NewLine,
                Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Fixtures", "demo"), "*.txt"));
            await model.AnalyzeAsync();
            model.Seed = "10.20.0.1" + Environment.NewLine + "10.20.0.0/29";

            async Task SaveFrame(string fileName)
            {
                // Colours fade after a theme or state change; wait so no picture is taken halfway.
                for (int i = 0; i < 8; i++)
                {
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick(5);
                    await Task.Delay(50);
                }
                // README screenshots never show an update pill.
                model.IsUpdateAvailable = false;
                Dispatcher.UIThread.RunJobs();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(60);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                using var frame = window.CaptureRenderedFrame();
                Assert.NotNull(frame);
                frame!.Save(Path.Combine(outDir, fileName));
            }

            foreach (var (page, name) in new[] { ("Workspace", "workspace"), ("Live", "live-ssh"), ("Commands", "commands"), ("Settings", "settings"), ("About", "about") })
            {
                model.NavigateCommand.Execute(page);
                model.SetTheme(1);
                await SaveFrame($"{name}-dark.png");
                model.SetTheme(2);
                await SaveFrame($"{name}-light.png");
            }
            model.SetTheme(1);
            model.NavigateCommand.Execute("Workspace");
            foreach (var (tab, name) in new[] { (MainViewModel.ReadinessTabIndex, "readiness"), (MainViewModel.TopologyTabIndex, "topology"), (MainViewModel.SourcesTabIndex, "sources") })
            {
                model.SelectedTabIndex = tab;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                if (tab == MainViewModel.TopologyTabIndex) window.FindControl<TopologyCanvas>("TopologyPreview")!.Fit();
                await SaveFrame($"workspace-{name}-dark.png");
            }
            model.SelectedTabIndex = 0;

            // Not used in the README: shows whether the smallest window still fits.
            window.Width = 760;
            window.Height = 560;
            await SaveFrame("workspace-small-dark.png");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(760, false)]
    [InlineData(1100, false)]
    [InlineData(1280, true)]
    [InlineData(1440, true)]
    public async Task Workspace_buttons_stay_reachable_at_every_window_width(double width, bool paneOpen)
    {
        var window = new MainWindow { Width = width, Height = 700 };
        try
        {
            window.Show();
            // The menu slides open or shut; measure after it has settled.
            for (int i = 0; i < 10; i++)
            {
                Dispatcher.UIThread.RunJobs();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(5);
                await Task.Delay(50);
            }
            window.UpdateLayout();
            Assert.Equal(paneOpen, window.FindControl<FluentAvalonia.UI.Controls.NavigationView>("RootNavigation")!.IsPaneOpen);
            var scroll = window.FindControl<ScrollViewer>("WorkspaceScroll")!;
            var content = window.FindControl<Grid>("WorkspaceContent")!;
            var analyze = window.FindControl<Button>("AnalyzeButton")!;
            var end = analyze.TranslatePoint(new Point(analyze.Bounds.Width, 0), content)!.Value.X;
            Assert.InRange(end, 1, content.Bounds.Width);
            // Everything in the content can be brought into view by scrolling.
            Assert.True(scroll.Extent.Width >= content.Bounds.Width);
            if (width >= 1280)
                Assert.True(scroll.Extent.Width <= scroll.Viewport.Width + 1, $"needless scroll bar: {scroll.Extent.Width} in {scroll.Viewport.Width}, window {window.ClientSize.Width}, page {window.FindControl<Grid>("PageHost")!.Bounds}");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Command_boxes_are_as_tall_as_their_text()
    {
        var window = new MainWindow { Width = 1280, Height = 800 };
        try
        {
            window.Show();
            var model = Assert.IsType<MainViewModel>(window.DataContext);
            model.NavigateCommand.Execute("Commands");
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var boxes = window.GetVisualDescendants().OfType<TextBox>()
                .Where(b => b.IsEffectivelyVisible && (b.Text == model.SwitchCommandsText || b.Text == model.ApCommandsText)).ToList();
            Assert.Equal(2, boxes.Count);
            foreach (var box in boxes)
            {
                var text = box.GetVisualDescendants().OfType<TextPresenter>().Single();
                double above = text.TranslatePoint(default, box)!.Value.Y;
                double below = box.Bounds.Height - above - text.TextLayout.Height;
                Assert.InRange(above, 0, 12);
                Assert.InRange(below, 0, 12);
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData(640)]
    [InlineData(760)]
    [InlineData(1440)]
    public void Linux_window_buttons_sit_in_the_title_bar_and_work(double width)
    {
        var window = new MainWindow { MinWidth = 640, Width = width, Height = 700 };
        try
        {
            window.Show();
            Assert.IsType<MainViewModel>(window.DataContext).IsUpdateAvailable = true;
            Dispatcher.UIThread.RunJobs();
            // Opening may shrink the window to the test screen, so set the width again.
            window.Width = width;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var buttons = window.FindControl<StackPanel>("WindowCaptionButtons")!;
            // Windows and macOS draw their own buttons into the title bar.
            Assert.Equal(OperatingSystem.IsLinux(), buttons.IsVisible);
            var edges = window.FindControl<Panel>("ResizeEdges")!;
            Assert.Equal(OperatingSystem.IsLinux(), edges.IsVisible);
            if (!OperatingSystem.IsLinux()) return;

            Assert.Equal(SystemDecorations.BorderOnly, window.SystemDecorations);
            var titleBar = window.FindControl<Grid>("TitleBar")!;
            Assert.Equal(titleBar.Bounds.Width, buttons.Bounds.Right, 1);
            var trailing = window.FindControl<StackPanel>("TitleBarTrailingContent")!;
            Assert.InRange(trailing.Bounds.Left, 100, buttons.Bounds.Left - trailing.Bounds.Width);

            // The borderless window is resized by our own edges: each side and corner names a real edge.
            Assert.Equal(Enum.GetNames<WindowEdge>().Order(), edges.Children.Select(c => c.Tag as string).OfType<string>().Order());
            var maximize = window.FindControl<Button>("MaximizeButton")!;
            void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Click(maximize);
            Assert.Equal(WindowState.Maximized, window.WindowState);
            Assert.Equal("Restore", ToolTip.GetTip(maximize));
            Assert.False(edges.IsVisible);
            Click(maximize);
            Assert.Equal(WindowState.Normal, window.WindowState);
            Assert.Equal("Maximize", ToolTip.GetTip(maximize));
            Click(window.FindControl<Button>("MinimizeButton")!);
            Assert.Equal(WindowState.Minimized, window.WindowState);
            bool closed = false;
            window.Closed += (_, _) => closed = true;
            Click(window.FindControl<Button>("CloseButton")!);
            Assert.True(closed);
        }
        finally { window.Close(); }
    }

    [Fact]
    public void FitStartupSize_clamps_to_working_area_and_caps_default()
    {
        var small = MainWindow.FitStartupSize(new Size(1366 * 1.5, 768 * 1.5), 1.5);
        Assert.Equal(1334, small.Width, 3);
        Assert.Equal(736, small.Height, 3);
        var large = MainWindow.FitStartupSize(new Size(3840, 2160), 1.0);
        Assert.Equal(1420, large.Width, 3);
        Assert.Equal(880, large.Height, 3);
        var invalid = MainWindow.FitStartupSize(new Size(1920, 1080), double.NaN);
        Assert.Equal(1420, invalid.Width, 3);
    }

    [AvaloniaFact]
    public void Title_bar_quick_toggle_flips_between_dark_and_light()
    {
        var model = new MainViewModel();
        try
        {
            model.SetTheme(1);
            model.ToggleThemeCommand.Execute(null);
            Assert.Equal(2, model.CurrentThemeIndex);
            Assert.Equal("Light Mode", model.ThemeButtonText);
            model.ToggleThemeCommand.Execute(null);
            Assert.Equal(1, model.CurrentThemeIndex);
            model.SetUiScale(7);
            Assert.Equal(1.25, model.Zoom, 3);
            model.ZoomInCommand.Execute(null);
            Assert.Equal(1.30, model.Zoom, 3);
            model.ZoomInCommand.Execute(null);
            Assert.Equal(1.30, model.Zoom, 3);
        }
        finally { model.DisposeVault(); }
    }

    private sealed class FakeUpdateService(UpdateInfo result) : IUpdateService
    {
        public bool SupportsInstallation => true;
        public Task<UpdateInfo> CheckForUpdatesAsync(string? customManifestUrlOrPath = null, CancellationToken ct = default) => Task.FromResult(result);
        public Task<string> DownloadUpdateAsync(UpdateInfo info, IProgress<double>? progress = null, CancellationToken ct = default) => Task.FromResult(string.Empty);
        public Task InstallAndRestartAsync(string packagePath) => Task.CompletedTask;
    }
}
