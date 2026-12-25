using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Styling;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentAvalonia.UI.Controls;
using SwitchHandover.Core.Models;
using SwitchHandover.Core.Services;
using SwitchHandover.Desktop.Services;
using VisioCreator.Core.Graph;
using VisioCreator.Core.Layout;

namespace SwitchHandover.Desktop;

public sealed record CsvExportOption(string Key, string Label)
{
    public override string ToString() => Label;
}

/// <summary>One selected capture source as shown in the source list.</summary>
public sealed record InputSourceItem(string Path, string Name, string Kind, bool Exists)
{
    public string Detail => Exists ? Kind : "Missing: path not found";
}

public partial class MainViewModel : UiOperation
{
    private readonly CredentialVault _vault = new();
    private readonly IUpdateService _updateService;
    private int _startupUpdateCheckStarted;

    public AboutViewModel About { get; }
    public SettingsViewModel Settings { get; }

    // Window / Theme / Scaling state (System Default = 0)
    [ObservableProperty] private int currentThemeIndex = 1; // 0 = System, 1 = Dark (default), 2 = Light
    [ObservableProperty] private Symbol themeSymbol = Symbol.DarkTheme;
    [ObservableProperty] private string themeButtonText = "Dark Mode";
    [ObservableProperty] private double detectedRenderScaling = 1.0;
    [ObservableProperty] private int currentUiScaleIndex = 0; // 0 = Auto
    [ObservableProperty] private double zoom = 1.0;
    [ObservableProperty] private string uiScaleText = "100% (Auto)";

    // Title-bar automatic update pill (Feature 04-auto-update-check)
    [ObservableProperty] private bool isUpdateAvailable;
    [ObservableProperty] private string availableUpdateText = string.Empty;

    // NavigationView page selection (Workspace, Live, Commands, Settings, About)
    public static readonly string[] Pages = ["Workspace", "Live", "Commands", "Settings", "About"];
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWorkspacePage), nameof(IsLivePage), nameof(IsCommandsPage), nameof(IsSettingsPage), nameof(IsAboutPage))]
    private string currentPage = "Workspace";
    public bool IsWorkspacePage => CurrentPage == "Workspace";
    public bool IsLivePage => CurrentPage == "Live";
    public bool IsCommandsPage => CurrentPage == "Commands";
    public bool IsSettingsPage => CurrentPage == "Settings";
    public bool IsAboutPage => CurrentPage == "About";
    [ObservableProperty] private bool isAlertOverlayOpen;
    [ObservableProperty] private string alertTitle = "";
    [ObservableProperty] private string alertMessage = "";
    [ObservableProperty] private bool alertIsError = true;
    [ObservableProperty] private bool redactSecretsInLogs = true;

    // Upper Horizontal Input Card properties
    [ObservableProperty] private string inputPaths = "";
    [ObservableProperty] private string inputSummary = "No capture sources selected — browse Files / ZIP, Folder, or drop items here";
    [ObservableProperty] private bool hasInputPaths;
    [ObservableProperty] private string site = "";
    [ObservableProperty] private string locationType = "Branch";
    [ObservableProperty] private string managementVlan = "";
    [ObservableProperty] private bool includeSfps = true;
    [ObservableProperty] private bool includeAllPorts = true;
    [ObservableProperty] private string search = "";
    [ObservableProperty] private int selectedTabIndex = 0;

    // Workspace tab positions (Readiness, Topology and Sources are opened from code).
    public const int ReadinessTabIndex = 7;
    public const int TopologyTabIndex = 8;
    public const int SourcesTabIndex = 9;

    public ObservableCollection<InputSourceItem> InputItems { get; } = [];
    [ObservableProperty] private string mgmtVlanError = "";
    [ObservableProperty] private bool isAnalysisStale;
    [ObservableProperty] private bool hasAnalysis;
    [ObservableProperty] private string emptyTableText = "Add capture sources, then choose Analyze captures to fill this table.";
    [ObservableProperty] private string lastExportPath = "";
    [ObservableProperty] private bool hasLastExport;
    [ObservableProperty] private int sourceProblemCount;
    public ObservableCollection<SourceResult> Sources { get; } = [];
    private string? _analyzedSignature;
    private DispatcherTimer? _searchTimer;

    /// <summary>True when everything Analyze needs is present; the button is disabled otherwise.</summary>
    public bool CanAnalyze => !string.IsNullOrWhiteSpace(Site) && HasInputPaths && MgmtVlanError.Length == 0;

    /// <summary>Tells the user what is still missing before Analyze can run.</summary>
    public string AnalyzeHint =>
        string.IsNullOrWhiteSpace(Site) && !HasInputPaths ? "Enter a location name and add capture files, a ZIP or a folder."
        : string.IsNullOrWhiteSpace(Site) ? "Enter a location name first."
        : !HasInputPaths ? "Add capture files, a ZIP or a folder first."
        : MgmtVlanError.Length > 0 ? MgmtVlanError
        : "Parse the selected captures and build all tables.";

    // Live SSH Discovery properties
    [ObservableProperty] private string seed = "";
    [ObservableProperty] private string seedCountText = "0 targets";
    [ObservableProperty] private string username = "";
    [ObservableProperty] private string password = "";
    [ObservableProperty] private string enableSecret = "";
    [ObservableProperty] private bool useVaultAsFallback = true;
    [ObservableProperty] private bool traverse = true;
    [ObservableProperty] private bool includeAps = true;
    [ObservableProperty] private string subnetFilter = "";
    [ObservableProperty] private decimal workers = 5;
    [ObservableProperty] private decimal maxHops = 8;
    [ObservableProperty] private string captureDirectory = NewCaptureDirectory();
    [ObservableProperty] private string seedInvalidText = "";
    [ObservableProperty] private bool hasInvalidSeeds;
    [ObservableProperty] private string captureSummary = "";
    [ObservableProperty] private bool hasCaptureResults;
    public ObservableCollection<DeviceCaptureResult> CaptureResults { get; } = [];
    private bool _captureDirIsAuto = true;
    private bool _settingCaptureDir;

    /// <summary>A fresh, timestamped folder so each live run keeps its own captures.</summary>
    public static string NewCaptureDirectory() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SwitchHandover", "Captures", DateTime.Now.ToString("yyyyMMdd_HHmmss"));

    partial void OnCaptureDirectoryChanged(string value)
    {
        if (!_settingCaptureDir) _captureDirIsAuto = false;
    }

    void SetCaptureDirectory(string path)
    {
        _settingCaptureDir = true;
        try { CaptureDirectory = path; }
        finally { _settingCaptureDir = false; }
    }

    // Encrypted Credential Vault properties
    [ObservableProperty] private string vaultPassword = "";
    [ObservableProperty] private string vaultConfirmation = "";
    [ObservableProperty] private bool isVaultUnlocked;
    [ObservableProperty] private bool isVaultBusy;
    [ObservableProperty] private bool needsVaultCreation;
    [ObservableProperty] private bool hasStoredCredentials;
    [ObservableProperty] private string vaultStatus = "Vault locked. Enter master password to unlock.";
    [ObservableProperty] private string newCredProfileName = "";
    [ObservableProperty] private string newCredUsername = "";
    [ObservableProperty] private string newCredPassword = "";
    [ObservableProperty] private string newCredSecret = "";
    [ObservableProperty] private CredentialProfile? selectedVaultPreset;
    public ObservableCollection<CredentialProfile> StoredCredentials { get; } = [];

    // Diagnostics & Topology Output properties
    [ObservableProperty] private string logs = "";
    [ObservableProperty] private CsvExportOption selectedCsvOption;
    [ObservableProperty] private DiagramLayout? diagram;
    [ObservableProperty] private TopologyGraph? graph;
    [ObservableProperty] private double diagramScale = 70;

    // Report branding (Settings page)
    [ObservableProperty] private string reportOrganization = "";
    [ObservableProperty] private string reportEngineer = "";
    [ObservableProperty] private byte[]? reportLogo;
    /// <summary>The evidence log as it is saved to a file, with the names on top.</summary>
    public string LogFileText => Branding.TextHeading() + Logs;
    public ReportBranding Branding => new(ReportOrganization, ReportEngineer, ReportLogo);

    // Required Commands Reference
    public string SwitchCommandsText { get; } = string.Join(Environment.NewLine,
        new[] { "terminal length 0" }.Concat(BoundedLiveCapture.SwitchCommands));
    public string ApCommandsText { get; } = string.Join(Environment.NewLine, BoundedLiveCapture.ApCommands);
    public string AllRequiredCommandsText => $"! --- Cisco Switch (IOS / IOS-XE) ---{Environment.NewLine}{SwitchCommandsText}{Environment.NewLine}{Environment.NewLine}! --- Cisco Access Point ---{Environment.NewLine}{ApCommandsText}";

    // About & Updates (NetHealth / BulkBackup parity, LazyAutomatar feed)
    public string AppVersion => About.AppVersion;
    public string BuildIdentity => About.BuildIdentity;
    public string RuntimeDetails => About.RuntimeDetails;
    public string ReleaseChannel => About.ReleaseChannel;
    public string Framework => About.Framework;
    public string DeveloperName => About.DeveloperName;
    public string RepositoryUrl => About.RepositoryUrl;

    public string[] LocationTypes { get; } = ["Branch", "DC", "DR", "Vendor"];
    public CsvExportOption[] CsvKinds { get; } =
    [
        new("ports", "Neighbor Ports"),
        new("switches", "Devices"),
        new("sfp", "SFP Inventory"),
        new("allports", "All Ports"),
        new("vlans", "VLANs & Subnets"),
        new("capacity", "Port Capacity"),
        new("portchannels", "Port-Channels"),
        new("audit", "Readiness Audit")
    ];

    public string SelectedCsvKind
    {
        get => SelectedCsvOption.Key;
        set => SelectedCsvOption = CsvKinds.FirstOrDefault(k => k.Key.Equals(value, StringComparison.OrdinalIgnoreCase)) ?? CsvKinds[0];
    }

    public ObservableCollection<SwitchDetails> Switches { get; } = [];
    public ObservableCollection<PortMapping> Ports { get; } = [];
    public ObservableCollection<SfpInventory> Sfps { get; } = [];
    public ObservableCollection<PortMapping> AllPorts { get; } = [];
    public ObservableCollection<VlanSummary> Vlans { get; } = [];
    public ObservableCollection<PortCapacitySummary> Capacities { get; } = [];
    public ObservableCollection<PortChannelSummary> PortChannels { get; } = [];
    public ObservableCollection<AuditFinding> AuditFindings { get; } = [];

    public HandoverAnalysis? Analysis { get; private set; }

    AnalysisOptions Options => new(Site, LocationType, string.IsNullOrWhiteSpace(ManagementVlan) ? null : ManagementVlan, IncludeSfps, IncludeAllPorts);

    public MainViewModel() : this(null) { }

    public MainViewModel(IUpdateService? updateService)
    {
        _updateService = updateService ?? new UpdateService();
        About = new AboutViewModel(_updateService);
        Settings = new SettingsViewModel(this);

        selectedCsvOption = CsvKinds[0];
        SetTheme(1); // Dark by default, like Network Health Reporter
        RefreshStoredCredentials();

        if (Application.Current != null)
        {
            Application.Current.ActualThemeVariantChanged += (_, _) =>
            {
                Dispatcher.UIThread.Post(() => UpdateThemeState(CurrentThemeIndex));
            };
        }
    }

    public void DisposeVault() => _vault.Dispose();

    static readonly HashSet<string> PersistedProperties =
    [
        nameof(CurrentThemeIndex), nameof(CurrentUiScaleIndex), nameof(Zoom), nameof(LocationType), nameof(IncludeSfps),
        nameof(IncludeAllPorts), nameof(UseVaultAsFallback), nameof(RedactSecretsInLogs), nameof(Traverse), nameof(IncludeAps),
        nameof(Workers), nameof(MaxHops), nameof(ReportOrganization), nameof(ReportEngineer), nameof(ReportLogo)
    ];
    SettingsStore? _settingsStore;
    bool _applyingSettings;

    /// <summary>Loads saved preferences and saves them again whenever one changes.</summary>
    public void AttachSettings(SettingsStore store)
    {
        ApplySettings(store.Load());
        _settingsStore = store;
        PropertyChanged += (_, e) =>
        {
            if (!_applyingSettings && e.PropertyName is { } name && PersistedProperties.Contains(name))
                _settingsStore?.Save(CaptureSettings());
        };
    }

    public AppSettings CaptureSettings() => new()
    {
        ThemeIndex = CurrentThemeIndex,
        UiScaleIndex = CurrentUiScaleIndex,
        Zoom = Zoom,
        LocationType = LocationType,
        IncludeSfps = IncludeSfps,
        IncludeAllPorts = IncludeAllPorts,
        UseVaultAsFallback = UseVaultAsFallback,
        RedactSecretsInLogs = RedactSecretsInLogs,
        Traverse = Traverse,
        IncludeAps = IncludeAps,
        Workers = (int)Workers,
        MaxHops = (int)MaxHops,
        ReportOrganization = ReportOrganization,
        ReportEngineer = ReportEngineer,
        ReportLogo = ReportLogo is { } logo ? Convert.ToBase64String(logo) : null
    };

    public void ApplySettings(AppSettings s)
    {
        _applyingSettings = true;
        try
        {
            SetTheme(s.ThemeIndex is >= 0 and <= 2 ? s.ThemeIndex : 1);
            if (s.UiScaleIndex is >= 0 and <= 7) SetUiScale(s.UiScaleIndex);
            else
            {
                CurrentUiScaleIndex = -1;
                Zoom = Math.Clamp(Math.Round(s.Zoom, 2), 0.70, 1.30);
                UiScaleText = $"{(int)Math.Round(Zoom * 100)}%";
            }
            LocationType = LocationTypes.Contains(s.LocationType) ? s.LocationType : "Branch";
            IncludeSfps = s.IncludeSfps;
            IncludeAllPorts = s.IncludeAllPorts;
            UseVaultAsFallback = s.UseVaultAsFallback;
            RedactSecretsInLogs = s.RedactSecretsInLogs;
            Traverse = s.Traverse;
            IncludeAps = s.IncludeAps;
            Workers = Math.Clamp(s.Workers, 1, 32);
            MaxHops = Math.Clamp(s.MaxHops, 0, 32);
            ReportOrganization = s.ReportOrganization ?? "";
            ReportEngineer = s.ReportEngineer ?? "";
            ReportLogo = Desktop.ReportLogo.FromText(s.ReportLogo);
            Settings?.SyncFromMain();
        }
        finally { _applyingSettings = false; }
    }

    public void SetTheme(int themeIndex)
    {
        CurrentThemeIndex = themeIndex;
        if (Application.Current != null)
        {
            Application.Current.RequestedThemeVariant = themeIndex switch
            {
                1 => ThemeVariant.Dark,
                2 => ThemeVariant.Light,
                _ => ThemeVariant.Default
            };
        }
        UpdateThemeState(themeIndex);
        Settings?.SyncFromMain();
    }

    private void UpdateThemeState(int themeIndex)
    {
        bool isDark = Application.Current is { } app ? app.ActualThemeVariant == ThemeVariant.Dark : themeIndex != 2;
        ThemeSymbol = isDark ? Symbol.DarkTheme : Symbol.Highlight;
        ThemeButtonText = (isDark ? "Dark" : "Light") + (themeIndex == 0 ? " (System)" : " Mode");
    }

    /// <summary>Title-bar quick toggle: flips between explicit Dark and Light (Settings offers System).</summary>
    [RelayCommand]
    private void ToggleTheme()
    {
        bool actualDark = Application.Current is { } app ? app.ActualThemeVariant == ThemeVariant.Dark : CurrentThemeIndex != 2;
        SetTheme(actualDark ? 2 : 1);
    }

    public void SetDetectedRenderScaling(double renderScaling)
    {
        DetectedRenderScaling = renderScaling;
        if (CurrentUiScaleIndex == 0) ApplyAutoScaling();
    }

    private void ApplyAutoScaling()
    {
        Zoom = DetectedRenderScaling switch
        {
            >= 1.75 => 0.75,
            >= 1.35 => 0.85,
            _ => 1.00
        };
        UiScaleText = $"{(int)Math.Round(Zoom * 100)}% (Auto)";
        Settings?.SyncFromMain();
    }

    public void SetUiScale(int scaleIndex)
    {
        CurrentUiScaleIndex = scaleIndex;
        if (scaleIndex == 0)
        {
            ApplyAutoScaling();
            return;
        }
        Zoom = scaleIndex switch
        {
            1 => 0.75,
            2 => 0.80,
            3 => 0.85,
            4 => 0.90,
            5 => 1.00,
            6 => 1.10,
            7 => 1.25,
            _ => 1.00
        };
        UiScaleText = $"{(int)Math.Round(Zoom * 100)}%";
        Settings?.SyncFromMain();
    }

    [RelayCommand]
    private void ZoomIn()
    {
        CurrentUiScaleIndex = -1;
        Zoom = Math.Clamp(Math.Round(Zoom + 0.05, 2), 0.70, 1.30);
        UiScaleText = $"{(int)Math.Round(Zoom * 100)}%";
        Settings?.SyncFromMain();
    }

    [RelayCommand]
    private void ZoomOut()
    {
        CurrentUiScaleIndex = -1;
        Zoom = Math.Clamp(Math.Round(Zoom - 0.05, 2), 0.70, 1.30);
        UiScaleText = $"{(int)Math.Round(Zoom * 100)}%";
        Settings?.SyncFromMain();
    }

    [RelayCommand]
    private void ResetZoom()
    {
        CurrentUiScaleIndex = 0;
        ApplyAutoScaling();
    }

    [RelayCommand]
    private void Navigate(string? page) =>
        CurrentPage = page != null && Pages.Contains(page, StringComparer.OrdinalIgnoreCase)
            ? Pages.First(p => p.Equals(page, StringComparison.OrdinalIgnoreCase))
            : "Workspace";

    public void StartBackgroundUpdateCheck(int initialDelayMs = 2000)
    {
        if (Interlocked.Exchange(ref _startupUpdateCheckStarted, 1) != 0)
            return;

        _ = RunStartupUpdateCheckAsync(initialDelayMs);
    }

    public async Task RunStartupUpdateCheckAsync(int initialDelayMs = 2000)
    {
        try
        {
            if (initialDelayMs > 0)
                await Task.Delay(initialDelayMs).ConfigureAwait(false);

            var info = await _updateService.CheckForUpdatesAsync(null, CancellationToken.None).ConfigureAwait(false);
            if (string.IsNullOrEmpty(info.ErrorMessage))
            {
                void Apply()
                {
                    About.ApplyUpdateCheckResult(info);
                    if (info.IsUpdateAvailable)
                    {
                        AvailableUpdateText = $"Update v{info.LatestVersion}";
                        IsUpdateAvailable = true;
                    }
                    else
                    {
                        AvailableUpdateText = string.Empty;
                        IsUpdateAvailable = false;
                    }
                }

                if (Dispatcher.UIThread.CheckAccess()) Apply();
                else Dispatcher.UIThread.Post(Apply);
            }
        }
        catch
        {
            // Silent failure on startup background check for offline/air-gapped deployments.
        }
    }

    [RelayCommand]
    private void PromptUpdate()
    {
        CurrentPage = "About";
        if (About.CanReviewUpdate)
            About.ReviewUpdateCommand.Execute(null);
    }

    [RelayCommand]
    private void CloseAlertOverlay() => IsAlertOverlayOpen = false;

    public void ShowAlert(string title, string message, bool isError = true)
    {
        AlertTitle = title;
        AlertMessage = message;
        AlertIsError = isError;
        IsAlertOverlayOpen = true;
    }

    protected override void OnOperationError(Exception ex)
    {
        var (title, isError) = ex switch
        {
            CaptureSourceException => ("No Usable Captures", true),
            ArgumentException => ("Check the Inputs", false),
            _ => ("Operation Failed", true)
        };
        if (Dispatcher.UIThread.CheckAccess()) ShowAlert(title, ex.Message, isError);
        else Dispatcher.UIThread.Post(() => ShowAlert(title, ex.Message, isError));
    }

    partial void OnSeedChanged(string value)
    {
        var parsed = IpTargetParser.Parse(value);
        var count = parsed.Targets.Count;
        SeedCountText = (count == 1 ? "1 target" : $"{count} targets") + (parsed.Invalid.Count > 0 ? $" · {parsed.Invalid.Count} invalid" : "");
        HasInvalidSeeds = parsed.Invalid.Count > 0;
        SeedInvalidText = string.Join(Environment.NewLine, parsed.Invalid.Take(6).Select(i => $"{i.Entry}: {i.Reason}"))
            + (parsed.Invalid.Count > 6 ? $"{Environment.NewLine}…and {parsed.Invalid.Count - 6} more" : "");
    }

    partial void OnSelectedVaultPresetChanged(CredentialProfile? value)
    {
        if (value != null) ApplyCredentialToActive(value);
    }

    public void RefreshStoredCredentials()
    {
        SelectedVaultPreset = null;
        StoredCredentials.Clear();
        try
        {
            NeedsVaultCreation = !_vault.Exists;
            IsVaultUnlocked = _vault.IsUnlocked;
            foreach (var p in _vault.LoadAllCredentials()) StoredCredentials.Add(p);
            VaultStatus = IsVaultUnlocked
                ? $"Vault unlocked ({StoredCredentials.Count} profile{(StoredCredentials.Count == 1 ? "" : "s")})."
                : (NeedsVaultCreation ? "No vault yet. Create a 12+ character master password." : "Vault locked. Enter master password to unlock.");
        }
        catch (Exception ex)
        {
            VaultStatus = ex.Message;
        }
        HasStoredCredentials = StoredCredentials.Count > 0;
    }

    [RelayCommand]
    private async Task UnlockVaultAsync()
    {
        if (IsVaultBusy) return;
        IsVaultBusy = true;
        var pwd = VaultPassword;
        try
        {
            if (!_vault.Exists && pwd != VaultConfirmation)
                throw new InvalidOperationException("Master passwords do not match.");
            await Task.Run(() => { if (_vault.Exists) _vault.Unlock(pwd); else _vault.Create(pwd); });
            VaultStatus = "Vault unlocked for this session.";
        }
        catch (Exception ex) { VaultStatus = ex.Message; }
        finally
        {
            VaultPassword = VaultConfirmation = "";
            IsVaultBusy = false;
            RefreshStoredCredentials();
        }
    }

    [RelayCommand]
    private void LockVault()
    {
        if (IsVaultBusy) return;
        _vault.Lock();
        Username = Password = EnableSecret = "";
        NewCredProfileName = NewCredUsername = NewCredPassword = NewCredSecret = "";
        VaultPassword = VaultConfirmation = "";
        RefreshStoredCredentials();
    }

    [RelayCommand]
    private async Task ResetVaultAsync()
    {
        if (IsVaultBusy) return;
        IsVaultBusy = true;
        try
        {
            await Task.Run(_vault.ResetVault);
            Username = Password = EnableSecret = "";
            NewCredProfileName = NewCredUsername = NewCredPassword = NewCredSecret = "";
            VaultPassword = VaultConfirmation = "";
        }
        catch (Exception ex) { VaultStatus = ex.Message; }
        finally
        {
            IsVaultBusy = false;
            RefreshStoredCredentials();
        }
    }

    [RelayCommand]
    private async Task SaveNewCredentialAsync()
    {
        if (IsVaultBusy || !_vault.IsUnlocked) return;
        if (string.IsNullOrWhiteSpace(NewCredProfileName) || string.IsNullOrWhiteSpace(NewCredUsername) || string.IsNullOrEmpty(NewCredPassword))
        {
            VaultStatus = "Profile name, username, and password are required.";
            return;
        }
        var profile = new CredentialProfile(NewCredProfileName.Trim(), NewCredUsername.Trim(), NewCredPassword, NewCredSecret);
        IsVaultBusy = true;
        try
        {
            await Task.Run(() => _vault.SaveCredential(profile.Name, profile.Username, profile.Password, profile.Secret));
            NewCredProfileName = NewCredUsername = NewCredPassword = NewCredSecret = "";
            RefreshStoredCredentials();
            VaultStatus = $"Saved credential '{profile.Name}'.";
        }
        catch (Exception ex) { VaultStatus = ex.Message; }
        finally { IsVaultBusy = false; }
    }

    [RelayCommand]
    private async Task DeleteStoredCredentialAsync(CredentialProfile? profile)
    {
        if (profile == null || IsVaultBusy || !_vault.IsUnlocked) return;
        IsVaultBusy = true;
        try
        {
            await Task.Run(() => _vault.DeleteCredential(profile.Name));
            RefreshStoredCredentials();
            VaultStatus = $"Deleted '{profile.Name}'.";
        }
        catch (Exception ex) { VaultStatus = ex.Message; }
        finally { IsVaultBusy = false; }
    }

    [RelayCommand]
    private void ApplyCredentialToActive(CredentialProfile? profile)
    {
        if (profile == null || !_vault.IsUnlocked) return;
        Username = profile.Username;
        Password = profile.Password;
        EnableSecret = profile.Secret;
        VaultStatus = $"Applied '{profile.Name}' to active SSH session.";
    }

    partial void OnInputPathsChanged(string value)
    {
        var list = value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        HasInputPaths = list.Length > 0;
        InputItems.Clear();
        foreach (var path in list)
        {
            var name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.IsNullOrEmpty(name)) name = path;
            var kind = Directory.Exists(path) ? "Folder" : File.Exists(path) ? (ZipArchiveService.IsZipFile(path) ? "ZIP archive" : "File") : "Missing";
            InputItems.Add(new(path, name, kind, kind != "Missing"));
        }
        InputsChanged();
        if (list.Length == 0)
        {
            InputSummary = "No capture sources selected — browse Files / ZIP, Folder, or drop items here";
            return;
        }
        var names = list.Take(3).Select(p => Path.GetFileName(p.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));
        var preview = string.Join(", ", names);
        if (list.Length > 3) preview += $", +{list.Length - 3} more";
        int missing = InputItems.Count(i => !i.Exists);
        InputSummary = $"{list.Length} source{(list.Length == 1 ? "" : "s")} selected: {preview}" + (missing > 0 ? $" · {missing} missing" : "");
    }

    [RelayCommand]
    private void RemoveInput(InputSourceItem? item)
    {
        if (item is null) return;
        var remaining = InputItems.Where(i => !ReferenceEquals(i, item)).Select(i => i.Path).ToList();
        InputPaths = string.Join(Environment.NewLine, remaining);
    }

    partial void OnSiteChanged(string value) => InputsChanged();
    partial void OnLocationTypeChanged(string value) => InputsChanged();
    partial void OnIncludeSfpsChanged(bool value) => InputsChanged();
    partial void OnIncludeAllPortsChanged(bool value) => InputsChanged();
    partial void OnHasInputPathsChanged(bool value) => InputsChanged();
    partial void OnManagementVlanChanged(string value)
    {
        try { NormalizeMgmtVlan(value); MgmtVlanError = ""; }
        catch (ArgumentException ex) { MgmtVlanError = ex.Message; }
        InputsChanged();
    }

    /// <summary>Recomputes Analyze readiness and whether the shown results still match the inputs.</summary>
    void InputsChanged()
    {
        OnPropertyChanged(nameof(CanAnalyze));
        OnPropertyChanged(nameof(AnalyzeHint));
        IsAnalysisStale = Analysis is not null && _analyzedSignature is not null && _analyzedSignature != Signature();
    }

    string Signature() => string.Join("|", Site.Trim(), LocationType, ManagementVlan.Trim(), IncludeSfps, IncludeAllPorts,
        string.Join(";", InputItems.Select(i => i.Path).Order(StringComparer.OrdinalIgnoreCase)));

    public void AddInputPaths(IEnumerable<string?> newPaths)
    {
        var existing = InputPaths.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var merged = existing.Concat(newPaths.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()))
                             .Distinct(StringComparer.OrdinalIgnoreCase);
        InputPaths = string.Join(Environment.NewLine, merged);
    }

    public void ReplaceInputPaths(IEnumerable<string?> newPaths)
    {
        var cleaned = newPaths.Where(p => !string.IsNullOrWhiteSpace(p))
                              .Select(p => p!.Trim())
                              .Distinct(StringComparer.OrdinalIgnoreCase);
        InputPaths = string.Join(Environment.NewLine, cleaned);
    }

    [RelayCommand]
    private void ClearInputs() => InputPaths = "";

    void AddLog(string message) => Logs += (RedactSecretsInLogs ? SecretRedactor.Redact(message) : message) + Environment.NewLine;

    internal void SetAnalysis(HandoverAnalysis result)
    {
        Analysis = result;
        Diagram = result.Layout;
        Graph = result.Graph;
        HasAnalysis = result.Switches.Count > 0;
        Sources.Clear();
        foreach (var source in result.Sources) Sources.Add(source);
        SourceProblemCount = result.Sources.Count(s => s.IsProblem);
        _analyzedSignature = Signature();
        IsAnalysisStale = false;
        Refresh();
        if (result.Notes.Count > 0)
        {
            var notesText = string.Join(Environment.NewLine, result.Notes);
            Logs += (RedactSecretsInLogs ? SecretRedactor.Redact(notesText) : notesText) + Environment.NewLine;
        }
        Status = $"{result.Switches.Count} inventory rows · {result.Ports.Count} neighbor ports · {result.Sfps.Count} SFPs · {result.Vlans.Count} VLANs · {result.AuditFindings.Count} readiness findings · {result.Layout.Links.Count} topology wires";
        if (SourceProblemCount > 0)
        {
            Status += $" · {SourceProblemCount} file{(SourceProblemCount == 1 ? "" : "s")} need attention (Sources & log)";
            StatusKind = StatusKind.Warning;
        }
    }

    void ClearAnalysis()
    {
        Analysis = null;
        Diagram = null;
        Graph = null;
        HasAnalysis = false;
        _analyzedSignature = null;
        IsAnalysisStale = false;
        Refresh();
    }

    /// <summary>Small result sets filter on every keystroke; large ones wait for a short pause in typing.</summary>
    partial void OnSearchChanged(string value)
    {
        if (Analysis is not { } a || a.Switches.Count + a.Ports.Count + a.AllPorts.Count + a.Sfps.Count < 4000)
        {
            Refresh();
            return;
        }
        if (_searchTimer is null)
        {
            _searchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _searchTimer.Tick += (_, _) => { _searchTimer.Stop(); Refresh(); };
        }
        _searchTimer.Stop();
        _searchTimer.Start();
    }

    bool Matches(string value) => string.IsNullOrWhiteSpace(Search) || value.Contains(Search, StringComparison.OrdinalIgnoreCase);

    void Refresh()
    {
        Switches.Clear();
        Ports.Clear();
        Sfps.Clear();
        AllPorts.Clear();
        Vlans.Clear();
        Capacities.Clear();
        PortChannels.Clear();
        AuditFindings.Clear();

        EmptyTableText = Analysis is null
            ? "Add capture sources, then choose Analyze captures to fill this table."
            : !string.IsNullOrWhiteSpace(Search)
                ? $"No rows match \"{Search.Trim()}\". Clear the filter to see every row."
                : "The analyzed captures hold no rows for this table.";
        if (Analysis is not { } a) return;

        foreach (var s in a.Switches.Where(s => Matches($"{s.Hostname} {s.IpAddress} {s.Model} {s.Location} {s.StackRole} {s.BootMode} {s.SrNo}")))
            Switches.Add(s);
        foreach (var p in a.Ports.Where(p => Matches($"{p.Hostname} {p.PortNo} {p.NeighbourHostname} {p.Description} {p.PortChannel} {p.VlanId} {p.NeighbourDeviceIp}")))
            Ports.Add(p);
        foreach (var p in a.AllPorts.Where(p => Matches($"{p.Hostname} {p.PortNo} {p.NeighbourHostname} {p.Description} {p.PortChannel} {p.VlanId} {p.MediaType}")))
            AllPorts.Add(p);
        foreach (var s in a.Sfps.Where(s => Matches($"{s.Hostname} {s.Interface} {s.Pid} {s.SerialNumber} {s.Description}")))
            Sfps.Add(s);
        foreach (var v in a.Vlans.Where(v => Matches($"{v.Hostname} {v.VlanId} {v.VlanName} {v.SviIpAddress} {v.GatewayVip}")))
            Vlans.Add(v);
        foreach (var c in a.Capacities.Where(c => Matches($"{c.Hostname} {c.DeviceIp} {c.Model} {c.Location}")))
            Capacities.Add(c);
        foreach (var pc in a.PortChannels.Where(pc => Matches($"{pc.Hostname} {pc.BundleId} {pc.MemberPorts} {pc.PeerHostname} {pc.ProtocolMode}")))
            PortChannels.Add(pc);
        foreach (var af in a.AuditFindings.Where(af => Matches($"{af.Severity} {af.Category} {af.Hostname} {af.Target} {af.Finding}"))
                                          .OrderBy(af => af.Severity switch { "Critical" => 0, "Warning" => 1, _ => 2 }))
            AuditFindings.Add(af);
    }

    public Task AnalyzeAsync() => RunAsync(async token =>
    {
        if (string.IsNullOrWhiteSpace(Site))
            throw new ArgumentException("Enter a location name before analyzing captures. It labels every row in the reports.");

        var inputs = InputPaths.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (inputs.Length == 0)
            throw new ArgumentException("Add at least one capture file, ZIP archive or folder first.");

        string? normalizedMgmtVlan = NormalizeMgmtVlan(ManagementVlan);
        Logs = "";
        Status = "Scanning capture sources...";
        var options = Options;
        var messages = new System.Collections.Concurrent.ConcurrentQueue<string>();
        HandoverAnalysis result;
        bool finished = false; // progress posted after the run ends must not overwrite the final status
        try
        {
            result = await Task.Run(() => HandoverAnalysis.FromFiles(inputs, options, message =>
            {
                messages.Enqueue(message);
                Dispatcher.UIThread.Post(() => { if (!finished) Status = message; });
            }, token), token);
            finished = true;
        }
        catch (CaptureSourceException ex)
        {
            finished = true;
            // Show why each file was rejected instead of keeping tables from an older run.
            ClearAnalysis();
            Sources.Clear();
            foreach (var source in ex.Sources) Sources.Add(source);
            SourceProblemCount = ex.Sources.Count(s => s.IsProblem);
            Logs = string.Join(Environment.NewLine, messages) + Environment.NewLine;
            SelectedTabIndex = SourcesTabIndex;
            throw;
        }
        token.ThrowIfCancellationRequested();
        var logText = string.Join(Environment.NewLine, messages) + (messages.IsEmpty ? "" : Environment.NewLine);
        Logs = RedactSecretsInLogs ? SecretRedactor.Redact(logText) : logText;
        SetAnalysis(result);
        ValidateAnalysisWarnings(result, normalizedMgmtVlan);
    });

    private static string? NormalizeMgmtVlan(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var trimmed = raw.Trim();
        if (trimmed.StartsWith("vlan", StringComparison.OrdinalIgnoreCase))
            trimmed = trimmed[4..].Trim();
        if (!int.TryParse(trimmed, out int vlanId) || vlanId < 1 || vlanId > 4094)
            throw new ArgumentException($"Invalid Management VLAN '{raw}'. Enter a VLAN ID between 1 and 4094.");
        return vlanId.ToString();
    }

    private void ValidateAnalysisWarnings(HandoverAnalysis result, string? normalizedMgmtVlan)
    {
        if (result.Switches.Count == 0)
        {
            ShowAlert("No Devices Recognized", "No Cisco switch or AP outputs were recognized in the selected capture files. Check the Required Commands reference and Evidence log.", isError: false);
            return;
        }

        if (!string.IsNullOrEmpty(normalizedMgmtVlan))
        {
            bool vlanPresent = result.Vlans.Any(v => string.Equals(v.VlanId?.Trim(), normalizedMgmtVlan, StringComparison.OrdinalIgnoreCase));
            bool anyIpResolved = result.Switches.Any(s => !string.IsNullOrWhiteSpace(s.IpAddress) && s.IpAddress != "N/A");
            if (!vlanPresent)
            {
                ShowAlert(
                    "Management VLAN Not Found",
                    anyIpResolved
                        ? $"VLAN {normalizedMgmtVlan} was not found in the analyzed switch VLAN tables. Switch management IPs fell back to other interfaces where available."
                        : $"VLAN {normalizedMgmtVlan} was not found in the analyzed captures, and management IPs could not be resolved. Verify the Mgmt VLAN ID or leave it blank.",
                    isError: false);
            }
        }
    }

    public Task CaptureAsync() => RunAsync(async token =>
    {
        var nl = Environment.NewLine;
        if (string.IsNullOrWhiteSpace(Site))
            throw new ArgumentException("Enter a location name on the Handover Workspace page first. It labels every captured device.");
        var parsed = IpTargetParser.Parse(Seed);
        if (parsed.Invalid.Count > 0)
            throw new ArgumentException("Fix these seed entries before starting:" + nl
                + string.Join(nl, parsed.Invalid.Take(8).Select(i => $"• {i.Entry}: {i.Reason}"))
                + (parsed.Invalid.Count > 8 ? $"{nl}• …and {parsed.Invalid.Count - 8} more." : ""));
        var seeds = parsed.Targets;
        if (seeds.Count == 0) throw new ArgumentException("Enter at least one seed IP, hostname, CIDR or IP range.");
        if (seeds.Count > 512) throw new ArgumentException($"The seeds expand to {seeds.Count:N0} devices; one run is limited to 512. Narrow the ranges.");
        try { BoundedLiveCapture.InScope("192.0.2.1", SubnetFilter); }
        catch (ArgumentException) { throw new ArgumentException($"Subnet limit '{SubnetFilter.Trim()}' is not valid. Use an IPv4 CIDR such as 10.1.0.0/16, a prefix such as 10.1., or leave it blank."); }
        var options = Options;

        var credPool = new List<DeviceCredentials>();
        if (!string.IsNullOrWhiteSpace(Username) && !string.IsNullOrEmpty(Password))
            credPool.Add(new DeviceCredentials { Username = Username.Trim(), Password = Password, Secret = EnableSecret });

        if (UseVaultAsFallback && _vault.IsUnlocked)
        {
            foreach (var p in _vault.LoadAllCredentials())
            {
                if (!credPool.Any(c => c.Username.Equals(p.Username, StringComparison.OrdinalIgnoreCase) && c.Password == p.Password))
                    credPool.Add(new DeviceCredentials { Username = p.Username, Password = p.Password, Secret = p.Secret });
            }
        }

        if (credPool.Count == 0)
            throw new ArgumentException("Enter SSH credentials or unlock the Credential Vault with saved profiles.");

        if (_captureDirIsAuto) SetCaptureDirectory(NewCaptureDirectory());
        CaptureResults.Clear();
        HasCaptureResults = false;
        CaptureSummary = "";

        var service = new BoundedLiveCapture(new SshTelnetSessionFactory());
        bool finished = false;
        var result = await service.RunAsync(seeds, credPool, CaptureDirectory,
            new((int)Workers, (int)MaxHops, Traverse: Traverse, IncludeAps: IncludeAps, SubnetFilter: SubnetFilter),
            message => Dispatcher.UIThread.Post(() => { if (!finished) Status = message; }), token);
        finished = true;
        foreach (var e in result.Errors) AddLog(e);
        foreach (var d in result.Devices) CaptureResults.Add(d);
        HasCaptureResults = CaptureResults.Count > 0;

        int ok = result.Devices.Count(d => !d.IsProblem);
        var problems = result.Devices.Where(d => d.IsProblem).GroupBy(d => d.Status).Select(g => $"{g.Count()} {g.Key.ToLowerInvariant()}").ToList();
        CaptureSummary = $"{ok} of {result.Devices.Count} device{(result.Devices.Count == 1 ? "" : "s")} captured" + (problems.Count > 0 ? " · " + string.Join(" · ", problems) : "");
        if (result.Errors.Any(e => e.Contains("limit", StringComparison.OrdinalIgnoreCase)))
            CaptureSummary += " · device limit reached";

        if (result.Files.Count == 0)
            throw new IOException($"No device was captured ({CaptureSummary}). The table on this page lists each device and the reason.");
        InputPaths = string.Join(nl, result.Files);
        SetAnalysis(await Task.Run(() => HandoverAnalysis.FromFiles(result.Files, options, token: token), token));
        if (problems.Count == 0)
        {
            CurrentPage = "Workspace";
        }
        else
        {
            StatusKind = StatusKind.Warning;
            ShowAlert("Capture Finished With Problems",
                $"{CaptureSummary}.{nl}{nl}The captured devices are analyzed in the Handover Workspace. The table on this page lists the devices that failed and why.",
                isError: false);
        }
    });

    [RelayCommand]
    private void ViewWorkspace() => CurrentPage = "Workspace";

    public Task ExportAsync(string path, string kind) => RunAsync(async token =>
    {
        if (kind == "captures")
        {
            if (!Directory.Exists(CaptureDirectory) || !Directory.EnumerateFiles(CaptureDirectory).Any())
                throw new ArgumentException("This capture folder has no captures yet. Run a live capture first, or pick the folder of an earlier run.");
            await Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                ZipArchiveService.CreateBackupsZip(CaptureDirectory, path);
            }, token);
            Status = "Captured logs exported: " + Path.GetFileName(path);
            LastExportPath = path;
            HasLastExport = true;
            return;
        }
        var analysis = Analysis ?? throw new InvalidOperationException("Analyze captures first.");
        var snapshot = analysis with { Layout = analysis.Layout.CreateSnapshot(), Branding = Branding };
        var csvKind = SelectedCsvKind;
        using var topology = kind == "pdf" ? await HandoverPdfExporter.DrawTopologyAsync(snapshot) : null;
        await Task.Run(() =>
        {
            token.ThrowIfCancellationRequested();
            switch (kind)
            {
                case "xlsx": snapshot.ExportExcel(path, "full"); break;
                case "pdf": HandoverPdfExporter.Export(snapshot, topology, path, token); break;
                case "csv": snapshot.ExportCsv(path, csvKind); break;
                case "zip": snapshot.ExportBundle(path); break;
                case "drawio": snapshot.ExportDrawIo(path); break;
            }
        }, token);
        Status = "Export saved: " + Path.GetFileName(path);
        LastExportPath = path;
        HasLastExport = true;
    });

    [RelayCommand]
    private void OpenLastExport()
    {
        if (!string.IsNullOrEmpty(LastExportPath)) Reveal(LastExportPath, selectFile: true);
    }

    [RelayCommand]
    private void OpenCaptureFolder()
    {
        if (Directory.Exists(CaptureDirectory)) Reveal(CaptureDirectory, selectFile: false);
        else ShowAlert("Folder Not Created Yet", "The capture folder is created when a live capture starts.", isError: false);
    }

    /// <summary>Opens the system file manager at a file (selected) or folder.</summary>
    void Reveal(string path, bool selectFile)
    {
        try
        {
            if (OperatingSystem.IsWindows())
                Process.Start(new ProcessStartInfo("explorer.exe", selectFile ? $"/select,\"{path}\"" : $"\"{path}\"") { UseShellExecute = false });
            else if (OperatingSystem.IsMacOS())
                Process.Start("open", selectFile ? ["-R", path] : [path]);
            else
                Process.Start("xdg-open", selectFile ? Path.GetDirectoryName(path)! : path);
        }
        catch (Exception ex)
        {
            ShowAlert("Could Not Open Folder", ex.Message, isError: false);
        }
    }

    [RelayCommand]
    public void ResetLayout()
    {
        if (Analysis is { } a && !IsBusy)
        {
            Diagram = DiagramLayoutEngine.Build(
                a.Layout.Nodes.Values.Select(n => new DiagramNode(n.Id, n.Role, n.Location)),
                a.Layout.Links.Select(l => new DiagramLink(l.Id, l.A, l.B, l.APort, l.BPort, l.Kind, l.PortChannelId, l.IsFiber, l.MediaType)
                {
                    BundleIndex = l.BundleIndex, SourceWire = l.SourceWire,
                    AChannelLabel = l.AChannelLabel, BChannelLabel = l.BChannelLabel
                }));
            Analysis = a with { Layout = Diagram };
        }
    }
}
