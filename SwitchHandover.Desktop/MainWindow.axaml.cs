using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using FluentAvalonia.UI.Controls;

namespace SwitchHandover.Desktop;

public partial class MainWindow : Window
{
    readonly MainViewModel _model = new();

    bool _isSyncingNavigation;

    public MainWindow()
    {
        InitializeComponent();
        WorkspaceScroll.SizeChanged += (_, _) => FitWorkspaceWidth();
        DataContext = _model;

        UpdateTitleBarMetrics();

        Closing += (_, _) => _model.CancelCommand.Execute(null);

        // High-DPI auto detection & scaling subscription
        ScalingChanged += (_, _) => _model.SetDetectedRenderScaling(RenderScaling);
        Loaded += (_, _) => _model.SetDetectedRenderScaling(RenderScaling);

        RootNavigation.SelectionChanged += OnNavigationSelectionChanged;
        _model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.CurrentPage)) SyncNavigationSelection();
            else if (e.PropertyName == nameof(MainViewModel.Zoom)) UpdateResponsiveLayout();
        };
        SyncNavigationSelection();

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && _model.IsAlertOverlayOpen)
            {
                _model.IsAlertOverlayOpen = false;
                e.Handled = true;
                return;
            }
            // Keyboard zoom shortcuts (Ctrl +, Ctrl -, Ctrl 0)
            if (!e.KeyModifiers.HasFlag(KeyModifiers.Control)) return;
            if (e.Key is Key.OemPlus or Key.Add) { _model.ZoomInCommand.Execute(null); e.Handled = true; }
            else if (e.Key is Key.OemMinus or Key.Subtract) { _model.ZoomOutCommand.Execute(null); e.Handled = true; }
            else if (e.Key is Key.D0 or Key.NumPad0) { _model.ResetZoomCommand.Execute(null); e.Handled = true; }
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
                _model.CurrentPage = "Workspace";
            }
        });
    }

    internal MainViewModel Model => _model;

    public void DisposeVault() => _model.DisposeVault();

    private void OnNavigationSelectionChanged(object? sender, NavigationViewSelectionChangedEventArgs e)
    {
        if (_isSyncingNavigation) return;
        if (e.SelectedItem is NavigationViewItem { Tag: string tag })
            _model.NavigateCommand.Execute(tag);
    }

    private void SyncNavigationSelection()
    {
        _isSyncingNavigation = true;
        try
        {
            foreach (var item in RootNavigation.MenuItems.Concat(RootNavigation.FooterMenuItems))
            {
                if (item is NavigationViewItem { Tag: string tag } navItem && tag == _model.CurrentPage)
                {
                    if (!ReferenceEquals(RootNavigation.SelectedItem, navItem))
                        RootNavigation.SelectedItem = navItem;
                    return;
                }
            }
        }
        finally
        {
            _isSyncingNavigation = false;
        }
    }

    private void UpdateTitleBarMetrics()
    {
        if (OperatingSystem.IsWindows())
        {
            // Reserve the Windows caption buttons and an additional gap before the app controls.
            TitleBarLeadingContent.Margin = new Thickness(8, 0, 12, 0);
            TitleBarTrailingContent.Margin = new Thickness(0, 0, 154, 0);
        }
        else if (OperatingSystem.IsMacOS())
        {
            // macOS traffic lights sit on the top-left (0..72px).
            TitleBarLeadingContent.Margin = new Thickness(78, 0, 12, 0);
            TitleBarTrailingContent.Margin = new Thickness(0, 0, 14, 0);
        }
        else
        {
            // Avalonia's X11 backend ignores ExtendClientAreaToDecorationsHint and would leave the
            // system title bar above ours, so drop the system frame and show our own buttons and resize edges.
            ExtendClientAreaToDecorationsHint = false;
            SystemDecorations = SystemDecorations.BorderOnly;
            TitleBarLeadingContent.Margin = new Thickness(8, 0, 12, 0);
            TitleBarTrailingContent.Margin = new Thickness(0, 0, 8, 0);
            WindowCaptionButtons.IsVisible = true;
            UpdateWindowStateControls();
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == WindowStateProperty && MaximizeGlyph != null) UpdateWindowStateControls();
    }

    private void UpdateWindowStateControls()
    {
        bool maximized = WindowState == WindowState.Maximized;
        ResizeEdges.IsVisible = WindowCaptionButtons.IsVisible && WindowState == WindowState.Normal;
        MaximizeGlyph.Data = Avalonia.Media.Geometry.Parse(maximized
            ? "M 2.5,2.5 V 0.5 H 9.5 V 7.5 H 7.5 M 0.5,2.5 H 7.5 V 9.5 H 0.5 Z"
            : "M 0.5,0.5 H 9.5 V 9.5 H 0.5 Z");
        ToolTip.SetTip(MaximizeButton, maximized ? "Restore" : "Maximize");
        Avalonia.Automation.AutomationProperties.SetName(MaximizeButton, maximized ? "Restore window" : "Maximize window");
    }

    private void OnResizeEdgePressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Border { Tag: string edge } || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        BeginResizeDrag(Enum.Parse<WindowEdge>(edge), e);
        e.Handled = true;
    }

    private void OnMinimizeClick(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeRestoreClick(object? sender, RoutedEventArgs e) => ToggleMaximized();

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    private void ToggleMaximized() =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen != null && WindowState == WindowState.Normal)
        {
            var size = FitStartupSize(new Size(screen.WorkingArea.Width, screen.WorkingArea.Height), screen.Scaling);
            MinWidth = Math.Min(640, size.Width);
            MinHeight = Math.Min(420, size.Height);
            Width = Math.Min(Width, size.Width);
            Height = Math.Min(Height, size.Height);
            Position = new PixelPoint(screen.WorkingArea.X + Math.Max(0, (screen.WorkingArea.Width - (int)(Width * screen.Scaling)) / 2),
                screen.WorkingArea.Y + Math.Max(0, (screen.WorkingArea.Height - (int)(Height * screen.Scaling)) / 2));
        }
        UpdateResponsiveLayout();
        _model.StartBackgroundUpdateCheck();
    }

    /// <summary>Clamps the startup window to the working area (in DIPs) so it never opens larger than the screen.</summary>
    public static Size FitStartupSize(Size workingAreaPixels, double scaling)
    {
        double density = double.IsFinite(scaling) && scaling > 0 ? scaling : 1;
        return new Size(Math.Min(1420, Math.Max(1, workingAreaPixels.Width / density - 32)),
            Math.Min(880, Math.Max(1, workingAreaPixels.Height / density - 32)));
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (RootNavigation != null) UpdateResponsiveLayout();
    }

    private void UpdateResponsiveLayout()
    {
        double width = ClientSize.Width > 0 ? ClientSize.Width : Width;
        DeveloperBadge.IsVisible = width >= 1050;
        ThemeToggleLabel.IsVisible = width >= 850;
        double scale = _model.Zoom > 0 ? _model.Zoom : 1;
        double contentWidth = width / scale;
        // An expanded, labelled pane where the workspace fits beside it, the compact icon rail below that.
        if (contentWidth < 1276)
        {
            RootNavigation.PaneDisplayMode = NavigationViewPaneDisplayMode.LeftCompact;
            RootNavigation.IsPaneOpen = false;
        }
        else
        {
            RootNavigation.PaneDisplayMode = NavigationViewPaneDisplayMode.Left;
            RootNavigation.IsPaneOpen = true;
        }
    }

    internal const double WorkspaceMinWidth = 1016;

    private void FitWorkspaceWidth()
        => WorkspaceContent.Width = Math.Max(WorkspaceMinWidth, WorkspaceScroll.Bounds.Width);

    private void OnPaneToggleClick(object? sender, RoutedEventArgs e)
        => RootNavigation.IsPaneOpen = !RootNavigation.IsPaneOpen;

    private static bool IsTitleBarButton(object? source) =>
        source is Avalonia.Visual visual && visual.GetSelfAndVisualAncestors().Any(c => c is Button);

    private void OnTitleBarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (IsTitleBarButton(e.Source)) return;
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && e.ClickCount == 1)
            BeginMoveDrag(e);
    }

    private void OnTitleBarDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (IsTitleBarButton(e.Source))
        {
            e.Handled = true;
            return;
        }
        if (CanResize) ToggleMaximized();
    }

    private void OnOverlayBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_model.IsAlertOverlayOpen) _model.IsAlertOverlayOpen = false;
    }

    private void OnVaultUnlockKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _model.UnlockVaultCommand.CanExecute(null))
        {
            _model.UnlockVaultCommand.Execute(null);
            e.Handled = true;
        }
    }

    async void ResetVaultClick(object? s, RoutedEventArgs e) => await Guard(async () =>
    {
        var dialog = new ContentDialog
        {
            Title = "Erase & Reset Credential Vault?",
            Content = "This permanently deletes all saved encrypted credential presets on this machine and cannot be undone.",
            PrimaryButtonText = "Erase & Reset",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close
        };
        if (await dialog.ShowAsync(this) == ContentDialogResult.Primary)
            await _model.ResetVaultCommand.ExecuteAsync(null);
    });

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

    // Adds to the selection like Files / ZIP and drag-and-drop; Clear or the source list removes items.
    async void Folder(object? s, RoutedEventArgs e) => await Guard(async () =>
    {
        var dirs = await StorageProvider.OpenFolderPickerAsync(new() { Title = "Capture folders", AllowMultiple = true });
        if (dirs.Count > 0) _model.AddInputPaths(dirs.Select(d => d.TryGetLocalPath()));
    });

    async void CaptureFolder(object? s, RoutedEventArgs e) => await Guard(async () =>
    {
        var dirs = await StorageProvider.OpenFolderPickerAsync(new() { Title = "Save live captures in", AllowMultiple = false });
        if (dirs.Count > 0 && dirs[0].TryGetLocalPath() is { } path) _model.CaptureDirectory = path;
    });

    async Task CopyText(string text, string done)
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
        {
            await clipboard.SetTextAsync(text);
            _model.Status = done;
        }
    }

    async void CopyLog(object? s, RoutedEventArgs e) => await Guard(() => CopyText(_model.Logs, "Evidence log copied to clipboard."));

    async void CopyAlert(object? s, RoutedEventArgs e) =>
        await Guard(() => CopyText(_model.AlertTitle + Environment.NewLine + _model.AlertMessage, "Message copied to clipboard."));

    async void SaveLog(object? s, RoutedEventArgs e) => await Guard(async () =>
    {
        var path = await FileDialogs.SaveAsync(this, $"Evidence_Log_{DateTime.Now:yyyyMMdd_HHmm}.txt", "txt");
        if (path is null) return;
        await SwitchHandover.Core.AtomicFile.WriteAsync(path, _model.Branding.TextHeading() + _model.Logs);
        _model.Status = "Evidence log saved: " + Path.GetFileName(path);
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
    async void CopyCommands(object? s, RoutedEventArgs e) =>
        await Guard(() => CopyText(_model.AllRequiredCommandsText, "Required CLI commands copied to clipboard."));

    async Task Export(string kind, string filename, string? ext = null) => await Guard(async () =>
    {
        var p = await FileDialogs.SaveAsync(this, filename, ext ?? kind);
        if (p is not null) await _model.ExportAsync(p, kind);
    });

    async void Excel(object? s, RoutedEventArgs e) => await Export("xlsx", "Complete_Handover_Report.xlsx");
    async void Pdf(object? s, RoutedEventArgs e) => await Export("pdf", "Switch_Handover_Report.pdf");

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
    void FitTopology(object? s, RoutedEventArgs e) => TopologyPreview.Fit();
    async void DrawIo(object? s, RoutedEventArgs e) => await Export("drawio", "Handover_Topology.drawio");
    async void CapturesZip(object? s, RoutedEventArgs e) => await Export("captures", "Switch_Backups.zip", "zip");
}
