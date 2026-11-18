using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
namespace SwitchHandover.Desktop;

public partial class MainWindow : Window
{
    readonly MainViewModel _model = new();
    public MainWindow()
    {
        InitializeComponent();
        DataContext = _model;
        Closing += (_, _) => _model.CancelCommand.Execute(null);
        KeyDown += (_, e) =>
        {
            if (!e.KeyModifiers.HasFlag(KeyModifiers.Control)) return;
            if (e.Key is Key.OemPlus or Key.Add) _model.Zoom = Math.Clamp(_model.Zoom + .1, .75, 1.5);
            if (e.Key is Key.OemMinus or Key.Subtract) _model.Zoom = Math.Clamp(_model.Zoom - .1, .75, 1.5);
            if (e.Key == Key.D0) _model.Zoom = 1;
        };
        AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            e.DragEffects = e.Data.Contains(DataFormats.Files) ? DragDropEffects.Copy : DragDropEffects.None;
        });
        AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            if (e.Data.GetFiles() is { } items)
            {
                _model.AddInputPaths(items.Select(i => i.TryGetLocalPath()));
            }
        });
    }

    async Task Guard(Func<Task> task)
    {
        try { await task(); }
        catch (Exception ex) { _model.Status = ex.Message; }
    }

    async void Files(object? s, RoutedEventArgs e) => await Guard(async () =>
    {
        var files = await StorageProvider.OpenFilePickerAsync(new()
        {
            Title = "Cisco command captures and ZIPs",
            AllowMultiple = true,
            FileTypeFilter = [new("Captures") { Patterns = ["*.txt", "*.log", "*.cfg", "*.conf", "*.zip"] }]
        });
        _model.AddInputPaths(files.Select(f => f.TryGetLocalPath()));
    });

    async void Folder(object? s, RoutedEventArgs e) => await Guard(async () =>
    {
        var dirs = await StorageProvider.OpenFolderPickerAsync(new() { Title = "Capture folder", AllowMultiple = false });
        if (dirs.Count > 0) _model.AddInputPaths([dirs[0].TryGetLocalPath()]);
    });

    async void SeedFile(object? s, RoutedEventArgs e) => await Guard(async () =>
    {
        var path = await FileDialogs.OpenAsync(this, "Seed IP list", "*.txt", "*.csv");
        if (path is not null && File.Exists(path))
        {
            _model.Seed = await File.ReadAllTextAsync(path);
            _model.Status = "Loaded seed IPs from " + Path.GetFileName(path);
        }
    });

    async void Analyze(object? s, RoutedEventArgs e) => await _model.AnalyzeAsync();
    async void Capture(object? s, RoutedEventArgs e) => await _model.CaptureAsync();

    async Task Export(string kind, string filename, string? ext = null) => await Guard(async () =>
    {
        var p = await FileDialogs.SaveAsync(this, filename, ext ?? kind);
        if (p is not null) await _model.ExportAsync(p, kind);
    });

    async void Excel(object? s, RoutedEventArgs e) => await Export("xlsx", "Complete_Handover_Report.xlsx");

    async void Csv(object? s, RoutedEventArgs e)
    {
        string suggested = _model.SelectedCsvKind switch
        {
            "switches" => "Switch_Details.csv",
            "sfp" => "SFP_Inventory.csv",
            "allports" => "Complete_Port_Config.csv",
            "vlans" => "VLAN_Subnets.csv",
            "capacity" => "Port_Capacity.csv",
            "portchannels" => "Port_Channels.csv",
            "audit" => "Health_Audit.csv",
            _ => "Port_Mapping.csv"
        };
        await Export("csv", suggested);
    }

    async void Bundle(object? s, RoutedEventArgs e) => await Export("zip", "Handover_Reports.zip");
    async void Visio(object? s, RoutedEventArgs e) => await Export("vsdx", "Handover_Topology.vsdx");
    async void CapturesZip(object? s, RoutedEventArgs e) => await Export("captures", "Switch_Backups.zip", "zip");

    void Reset(object? s, RoutedEventArgs e)
    {
        try { _model.ResetLayout(); }
        catch (Exception ex) { _model.Status = ex.Message; }
    }

    void ToggleTheme(object? s, RoutedEventArgs e)
    {
        if (Application.Current is { } app)
            app.RequestedThemeVariant = app.ActualThemeVariant == ThemeVariant.Dark ? ThemeVariant.Light : ThemeVariant.Dark;
    }
}
