using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;

namespace SwitchHandover.Desktop;

public partial class MainWindow : Window
{
    readonly MainViewModel _model = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _model;

        UpdateTitleBarMetrics();
        ConfigureResponsiveLayout();

        Closing += (_, _) => _model.CancelCommand.Execute(null);

        ScalingChanged += (_, _) => _model.SetDetectedRenderScaling(RenderScaling);
        Loaded += (_, _) => _model.SetDetectedRenderScaling(RenderScaling);

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                if (_model.IsAlertOverlayOpen)
                {
                    _model.IsAlertOverlayOpen = false;
                    e.Handled = true;
                    return;
                }
                if (_model.IsCommandsOverlayOpen)
                {
                    _model.IsCommandsOverlayOpen = false;
                    e.Handled = true;
                    return;
                }
                if (_model.IsAboutOverlayOpen)
                {
                    _model.IsAboutOverlayOpen = false;
                    e.Handled = true;
                    return;
                }
                if (_model.IsLiveSshOverlayOpen && !_model.IsBusy)
                {
                    _model.IsLiveSshOverlayOpen = false;
                    e.Handled = true;
                    return;
                }
            }
            if (!e.KeyModifiers.HasFlag(KeyModifiers.Control)) return;
            if (e.Key is Key.OemPlus or Key.Add) { _model.ZoomInCommand.Execute(null); e.Handled = true; }
            if (e.Key is Key.OemMinus or Key.Subtract) { _model.ZoomOutCommand.Execute(null); e.Handled = true; }
            if (e.Key is Key.D0 or Key.NumPad0) { _model.ResetZoomCommand.Execute(null); e.Handled = true; }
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

    private void UpdateTitleBarMetrics()
    {
        if (OperatingSystem.IsWindows())
        {
            TitleBarLeadingContent.Margin = new Thickness(14, 0, 0, 0);
            TitleBarTrailingContent.Margin = new Thickness(0, 0, 142, 0);
        }
        else if (OperatingSystem.IsMacOS())
        {
            TitleBarLeadingContent.Margin = new Thickness(78, 0, 0, 0);
            TitleBarTrailingContent.Margin = new Thickness(0, 0, 14, 0);
        }
        else
        {
            TitleBarLeadingContent.Margin = new Thickness(14, 0, 0, 0);
            TitleBarTrailingContent.Margin = new Thickness(0, 0, 14, 0);
        }
    }

    private void ConfigureResponsiveLayout()
    {
        SizeChanged += (_, _) => UpdateHeaderLayout();
        Opened += (_, _) =>
        {
            var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
            if (screen != null && WindowState == WindowState.Normal)
            {
                var area = screen.WorkingArea;
                double scale = RenderScaling;
                double availableWidth = Math.Max(1, area.Width / scale - 16);
                double availableHeight = Math.Max(1, area.Height / scale - 16);
                MinWidth = Math.Min(920, availableWidth);
                MinHeight = Math.Min(620, availableHeight);
                Width = Math.Min(Width, availableWidth);
                Height = Math.Min(Height, availableHeight);
            }
            UpdateHeaderLayout();
        };
        UpdateHeaderLayout();
    }

    private void UpdateHeaderLayout()
    {
        DeveloperTag.IsVisible = Bounds.Width >= 960;
        ThemeButtonLabel.IsVisible = Bounds.Width >= 780;
    }

    private void OnTitleBarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.Pointer.IsPrimary ||
            e.GetCurrentPoint(this).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed ||
            WindowState is not (WindowState.Normal or WindowState.Maximized) ||
            e.Source is Visual source && source.FindAncestorOfType<Button>(includeSelf: true) != null)
        {
            return;
        }

        e.Handled = true;
        if (e.ClickCount == 2 && CanResize)
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        else
            BeginMoveDrag(e);
    }

    private void OnOverlayBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_model.IsAlertOverlayOpen) { _model.IsAlertOverlayOpen = false; return; }
        if (_model.IsCommandsOverlayOpen) _model.IsCommandsOverlayOpen = false;
        if (_model.IsAboutOverlayOpen) _model.IsAboutOverlayOpen = false;
        if (!_model.IsBusy) _model.IsLiveSshOverlayOpen = false;
    }

    async Task Guard(Func<Task> task)
    {
        try { await task(); }
        catch (Exception ex)
        {
            _model.Status = ex.Message;
            _model.ShowAlert("Error", ex.Message, isError: true);
        }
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
        if (dirs.Count > 0) _model.ReplaceInputPaths([dirs[0].TryGetLocalPath()]);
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
    async void CopyCommands(object? s, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(_model.AllRequiredCommandsText);
            _model.Status = "Required CLI commands copied to clipboard.";
        }
    }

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
    async void DrawIo(object? s, RoutedEventArgs e) => await Export("drawio", "Handover_Topology.drawio");
    async void CapturesZip(object? s, RoutedEventArgs e) => await Export("captures", "Switch_Backups.zip", "zip");
}
