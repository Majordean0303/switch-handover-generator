using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace SwitchHandover.Desktop;

public partial class SettingsViewModel : ObservableObject
{
    private readonly MainViewModel _main;
    private bool _syncing;

    [ObservableProperty] private int selectedThemeIndex;
    [ObservableProperty] private int selectedUiScaleIndex;
    [ObservableProperty] private string detectedScalingSummary = "Windows Host DPI: 100%  •  Active Scale: 100% (Auto)";

    [ObservableProperty] private string defaultLocationType = "Branch";
    [ObservableProperty] private bool defaultIncludeSfps = true;
    [ObservableProperty] private bool defaultIncludeAllPorts = true;
    [ObservableProperty] private bool defaultUseVaultFallback = true;
    [ObservableProperty] private bool redactSecretsInLogs = true;

    [ObservableProperty] private string organization = "";
    [ObservableProperty] private string engineer = "";
    [ObservableProperty] private Bitmap? logoPreview;
    [ObservableProperty] private string logoText = NoLogo;
    const string NoLogo = "No logo selected";

    public string[] LocationTypes => _main.LocationTypes;

    public SettingsViewModel(MainViewModel main)
    {
        _main = main;
        SyncFromMain();
    }

    public void SyncFromMain()
    {
        _syncing = true;
        try
        {
            SelectedThemeIndex = _main.CurrentThemeIndex;
            SelectedUiScaleIndex = _main.CurrentUiScaleIndex switch
            {
                0 => 0,
                1 => 1,
                2 => 2,
                3 => 3,
                4 => 4,
                5 => 5,
                6 => 6,
                7 => 7,
                _ => 0
            };
            var dpiPct = (int)Math.Round(_main.DetectedRenderScaling * 100);
            DetectedScalingSummary = $"Windows Host DPI: {dpiPct}%  •  Active Scale: {_main.UiScaleText}";
            DefaultLocationType = _main.LocationType;
            DefaultIncludeSfps = _main.IncludeSfps;
            DefaultIncludeAllPorts = _main.IncludeAllPorts;
            DefaultUseVaultFallback = _main.UseVaultAsFallback;
            RedactSecretsInLogs = _main.RedactSecretsInLogs;
            Organization = _main.ReportOrganization;
            Engineer = _main.ReportEngineer;
            ShowLogo(_main.ReportLogo);
        }
        finally
        {
            _syncing = false;
        }
    }

    /// <summary>Takes a picture as the report logo; false when the file cannot be used.</summary>
    public bool UseLogo(string path)
    {
        if (ReportLogo.FromFile(path) is not { } png)
        {
            LogoText = "This file is not a usable picture. Choose a PNG, JPEG, BMP or WebP file.";
            return false;
        }
        _main.ReportLogo = png;
        ShowLogo(png);
        return true;
    }

    [RelayCommand]
    private void ClearLogo()
    {
        _main.ReportLogo = null;
        ShowLogo(null);
    }

    void ShowLogo(byte[]? png)
    {
        var old = LogoPreview;
        LogoPreview = png is null ? null : new Bitmap(new MemoryStream(png));
        LogoText = png is null ? NoLogo : "";
        old?.Dispose();
    }

    partial void OnOrganizationChanged(string value)
    {
        if (!_syncing) _main.ReportOrganization = value ?? "";
    }

    partial void OnEngineerChanged(string value)
    {
        if (!_syncing) _main.ReportEngineer = value ?? "";
    }

    partial void OnSelectedThemeIndexChanged(int value)
    {
        if (_syncing) return;
        if (_main.CurrentThemeIndex != value)
            _main.SetTheme(value);
    }

    partial void OnSelectedUiScaleIndexChanged(int value)
    {
        if (_syncing) return;
        _main.SetUiScale(value);
    }

    partial void OnDefaultLocationTypeChanged(string value)
    {
        if (_syncing || string.IsNullOrWhiteSpace(value)) return;
        _main.LocationType = value;
    }

    partial void OnDefaultIncludeSfpsChanged(bool value)
    {
        if (_syncing) return;
        _main.IncludeSfps = value;
    }

    partial void OnDefaultIncludeAllPortsChanged(bool value)
    {
        if (_syncing) return;
        _main.IncludeAllPorts = value;
    }

    partial void OnDefaultUseVaultFallbackChanged(bool value)
    {
        if (_syncing) return;
        _main.UseVaultAsFallback = value;
    }

    partial void OnRedactSecretsInLogsChanged(bool value)
    {
        if (_syncing) return;
        _main.RedactSecretsInLogs = value;
    }
}
