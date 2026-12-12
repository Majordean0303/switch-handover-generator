using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using SwitchHandover.Core.Models;
using SwitchHandover.Desktop;
using SwitchHandover.Desktop.Services;
using Xunit;

namespace SwitchHandover.UiTests;

/// <summary>Input validation, source reporting, stale results and saved preferences in the workspace.</summary>
public class WorkspaceFlowTests
{
    static string Fixture => Path.Combine(AppContext.BaseDirectory, "Fixtures", "access.txt");

    [AvaloniaFact]
    public async Task Analyze_reports_bad_files_and_flags_stale_results()
    {
        var dir = Path.Combine(Path.GetTempPath(), "shg_ui_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var window = new MainWindow();
        try
        {
            File.Copy(Fixture, Path.Combine(dir, "access.txt"));
            File.WriteAllText(Path.Combine(dir, "readme.txt"), "not a capture");
            window.Show();
            var model = Assert.IsType<MainViewModel>(window.DataContext);

            Assert.False(model.CanAnalyze);
            Assert.Contains("location name", model.AnalyzeHint);
            model.Site = "Lab";
            Assert.False(model.CanAnalyze);
            model.AddInputPaths([dir]);
            Assert.True(model.CanAnalyze);
            model.ManagementVlan = "vlan 5000";
            Assert.False(model.CanAnalyze);
            Assert.NotEmpty(model.MgmtVlanError);
            model.ManagementVlan = "";
            Assert.True(model.CanAnalyze);

            Assert.False(model.HasAnalysis);
            await model.AnalyzeAsync();
            Dispatcher.UIThread.RunJobs();

            Assert.True(model.HasAnalysis);
            Assert.Single(model.Switches);
            Assert.Equal(1, model.SourceProblemCount);
            Assert.Contains(model.Sources, s => s.File == "readme.txt" && s.Status == SourceResult.NotRecognised);
            Assert.Equal(StatusKind.Warning, model.StatusKind);
            Assert.Contains("need attention", model.Status);
            Assert.False(model.IsAnalysisStale);

            model.Site = "Lab-2";
            Assert.True(model.IsAnalysisStale);
            model.Site = "Lab";
            Assert.False(model.IsAnalysisStale);

            var tabs = window.FindControl<TabControl>("WorkspaceTabs");
            Assert.Equal(10, tabs!.ItemCount);
            Assert.Contains(model.CsvKinds, k => k.Key == "audit");
        }
        finally
        {
            window.Close();
            Directory.Delete(dir, true);
        }
    }

    [AvaloniaFact]
    public async Task Analysis_with_no_usable_file_lists_reasons_and_clears_old_results()
    {
        var dir = Path.Combine(Path.GetTempPath(), "shg_ui_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var model = new MainViewModel();
        try
        {
            var junk = Path.Combine(dir, "junk.txt");
            File.WriteAllText(junk, "hello");
            model.Site = "Lab";
            model.InputPaths = Fixture;
            await model.AnalyzeAsync();
            Assert.True(model.HasAnalysis);

            model.InputPaths = junk;
            await model.AnalyzeAsync();
            Dispatcher.UIThread.RunJobs();

            Assert.False(model.HasAnalysis);
            Assert.Empty(model.Switches);
            Assert.Equal(MainViewModel.SourcesTabIndex, model.SelectedTabIndex);
            Assert.Contains(model.Sources, s => s.File == "junk.txt");
            Assert.True(model.IsAlertOverlayOpen);
            Assert.Equal("No Usable Captures", model.AlertTitle);
            Assert.Equal(StatusKind.Error, model.StatusKind);
        }
        finally
        {
            model.DisposeVault();
            Directory.Delete(dir, true);
        }
    }

    [AvaloniaFact]
    public void Source_list_tracks_missing_items_and_removal()
    {
        var model = new MainViewModel();
        try
        {
            var missing = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".txt");
            model.AddInputPaths([Fixture, missing]);
            Assert.Equal(2, model.InputItems.Count);
            Assert.Contains("1 missing", model.InputSummary);
            var gone = Assert.Single(model.InputItems, i => !i.Exists);
            model.RemoveInputCommand.Execute(gone);
            Assert.Single(model.InputItems);
            Assert.DoesNotContain("missing", model.InputSummary);
        }
        finally { model.DisposeVault(); }
    }

    [AvaloniaFact]
    public void Seed_box_flags_invalid_entries()
    {
        var model = new MainViewModel();
        try
        {
            model.Seed = "10.0.0.1\n10.0.0.0/8\n999.1.1.1";
            Assert.True(model.HasInvalidSeeds);
            Assert.Contains("2 invalid", model.SeedCountText);
            Assert.Contains("10.0.0.0/8", model.SeedInvalidText);
            model.Seed = "10.0.0.1";
            Assert.False(model.HasInvalidSeeds);
        }
        finally { model.DisposeVault(); }
    }

    [AvaloniaFact]
    public void Preferences_are_saved_and_restored()
    {
        var path = Path.Combine(Path.GetTempPath(), "shg_settings_" + Guid.NewGuid().ToString("N") + ".json");
        var first = new MainViewModel();
        var second = new MainViewModel();
        try
        {
            var store = new SettingsStore(path);
            first.AttachSettings(store);
            first.SetTheme(2);
            first.LocationType = "DC";
            first.IncludeSfps = false;
            first.Workers = 12;
            first.SetUiScale(3);
            Assert.True(File.Exists(path));

            second.AttachSettings(new SettingsStore(path));
            Assert.Equal(2, second.CurrentThemeIndex);
            Assert.Equal("DC", second.LocationType);
            Assert.False(second.IncludeSfps);
            Assert.Equal(12, second.Workers);
            Assert.Equal(0.85, second.Zoom, 3);

            File.WriteAllText(path, "{ not json");
            Assert.Equal(1, new SettingsStore(path).Load().ThemeIndex);
        }
        finally
        {
            first.SetTheme(1);
            first.DisposeVault();
            second.DisposeVault();
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
