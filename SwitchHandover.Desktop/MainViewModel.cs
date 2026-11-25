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
using VisioCreator.Core.Graph;
using VisioCreator.Core.Layout;

namespace SwitchHandover.Desktop;

public sealed record CsvExportOption(string Key, string Label)
{
    public override string ToString() => Label;
}

public sealed record ChangelogEntryItem(string VersionTag, string ReleaseDate, string Summary, IReadOnlyList<string> Highlights);

public partial class MainViewModel : UiOperation
{
    private readonly CredentialVault _vault = new();
    private readonly UpdateService _updateService = new();
    private UpdateInfo? _latestUpdateInfo;

    // Window / Theme / Scaling state (System Default = 0)
    [ObservableProperty] private int currentThemeIndex = 0; // 0 = System, 1 = Dark, 2 = Light
    [ObservableProperty] private Symbol themeSymbol = Symbol.DarkTheme;
    [ObservableProperty] private string themeButtonText = "System";
    [ObservableProperty] private double detectedRenderScaling = 1.0;
    [ObservableProperty] private int currentUiScaleIndex = 0; // 0 = Auto
    [ObservableProperty] private double zoom = 1.0;
    [ObservableProperty] private string uiScaleText = "100% (Auto)";

    // Overlay visibility for centered modals
    [ObservableProperty] private bool isLiveSshOverlayOpen;
    [ObservableProperty] private bool isCommandsOverlayOpen;
    [ObservableProperty] private bool isAboutOverlayOpen;
    [ObservableProperty] private bool isAlertOverlayOpen;
    [ObservableProperty] private string alertTitle = "";
    [ObservableProperty] private string alertMessage = "";
    [ObservableProperty] private bool alertIsError = true;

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
    [ObservableProperty] private string captureDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SwitchHandover", "Captures", DateTime.Now.ToString("yyyyMMdd_HHmmss"));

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

    // Required Commands Reference
    public string SwitchCommandsText { get; } = string.Join(Environment.NewLine,
        new[] { "terminal length 0" }.Concat(BoundedLiveCapture.SwitchCommands));
    public string ApCommandsText { get; } = string.Join(Environment.NewLine, BoundedLiveCapture.ApCommands);
    public string AllRequiredCommandsText => $"! --- Cisco Switch (IOS / IOS-XE) ---{Environment.NewLine}{SwitchCommandsText}{Environment.NewLine}{Environment.NewLine}! --- Cisco Access Point ---{Environment.NewLine}{ApCommandsText}";

    // About & Updates (NetHealth parity, LazyAutomatar feed)
    public string AppVersion => UpdateService.CurrentVersion;
    public string BuildIdentity => typeof(MainViewModel).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? UpdateService.CurrentVersion;
    public string RuntimeDetails => $"{RuntimeInformation.OSDescription} • {RuntimeInformation.ProcessArchitecture}";
    public string ReleaseChannel => UpdateService.CurrentVersion.Contains('-') ? "Test / prerelease" : "Stable / release";
    public string Framework => ".NET 8.0 Runtime with Avalonia 11 Fluent UI";
    public string DeveloperName => "Yash Nalawde";
    public string RepositoryUrl => $"https://github.com/{UpdateService.GitHubRepo}";

    [ObservableProperty] private bool isCheckingUpdate;
    [ObservableProperty] private bool isDownloadingUpdate;
    [ObservableProperty] private double downloadProgress;
    [ObservableProperty] private string updateStatusText = string.Empty;
    [ObservableProperty] private bool hasUpdateMessage;
    [ObservableProperty] private bool isUpdateAvailable;
    [ObservableProperty] private string releaseNotes = string.Empty;
    [ObservableProperty] private bool isChangelogVisible;
    [ObservableProperty] private string changelogToggleText = "View Release History";
    public ObservableCollection<ChangelogEntryItem> ChangelogHistory { get; } = [];

    public string[] LocationTypes { get; } = ["Branch", "DC", "DR", "Vendor"];
    public CsvExportOption[] CsvKinds { get; } =
    [
        new("ports", "Neighbor Ports"),
        new("switches", "Devices"),
        new("sfp", "SFP Inventory"),
        new("allports", "All Ports"),
        new("vlans", "VLANs & Subnets"),
        new("capacity", "Port Capacity"),
        new("portchannels", "Port-Channels")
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

    public MainViewModel()
    {
        selectedCsvOption = CsvKinds[0];
        SetTheme(0); // Default to System theme
        RefreshStoredCredentials();
        InitializeChangelog();

        if (Application.Current != null)
        {
            Application.Current.ActualThemeVariantChanged += (_, _) =>
            {
                if (CurrentThemeIndex == 0)
                    Dispatcher.UIThread.Post(() => UpdateThemeState(0));
            };
        }
    }

    private void InitializeChangelog()
    {
        ChangelogHistory.Add(new ChangelogEntryItem(
            "v2.0.0",
            "2026-11-25",
            "Single-window pill UI, Credential Vault, Draw.io export & custom app logo",
            [
                "Redesigned single-window layout with NetHealth-style title bar, System-default 3-way theme toggle, and UI zoom controls.",
                "Added Live SSH Discovery + AES-256-GCM encrypted Credential Vault modal with CIDR/range expansion and multi-credential failover.",
                "Replaced Visio (.vsdx) output with Draw.io (.drawio) topology export and refreshed left-aligned pill-tab tables.",
                "Added Required Commands reference, About & LazyAutomatar update checker, and responsive non-blocking analysis with cancellation."
            ]));
        ChangelogHistory.Add(new ChangelogEntryItem(
            "v1.3.0",
            "2026-10-15",
            "VLAN & Subnet mapping, Port Capacity, Port-Channels, and Health Audit",
            [
                "Added automated SVI/HSRP/VRRP/DHCP helper extraction, per-switch port utilization, EtherChannel aggregation, and Health Audit findings."
            ]));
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
    }

    private void UpdateThemeState(int themeIndex)
    {
        if (themeIndex == 2)
        {
            ThemeSymbol = Symbol.Highlight;
            ThemeButtonText = "Light Mode";
        }
        else if (themeIndex == 1)
        {
            ThemeSymbol = Symbol.DarkTheme;
            ThemeButtonText = "Dark Mode";
        }
        else
        {
            bool isActuallyDark = Application.Current?.ActualThemeVariant != ThemeVariant.Light;
            ThemeSymbol = isActuallyDark ? Symbol.DarkTheme : Symbol.Highlight;
            ThemeButtonText = isActuallyDark ? "Dark (System)" : "Light (System)";
        }
    }

    [RelayCommand]
    private void ToggleTheme() => SetTheme((CurrentThemeIndex + 1) % 3);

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
    }

    [RelayCommand]
    private void ZoomIn()
    {
        CurrentUiScaleIndex = -1;
        Zoom = Math.Clamp(Math.Round(Zoom + 0.05, 2), 0.70, 1.35);
        UiScaleText = $"{(int)Math.Round(Zoom * 100)}%";
    }

    [RelayCommand]
    private void ZoomOut()
    {
        CurrentUiScaleIndex = -1;
        Zoom = Math.Clamp(Math.Round(Zoom - 0.05, 2), 0.70, 1.35);
        UiScaleText = $"{(int)Math.Round(Zoom * 100)}%";
    }

    [RelayCommand]
    private void ResetZoom()
    {
        CurrentUiScaleIndex = 0;
        ApplyAutoScaling();
    }

    [RelayCommand]
    private void OpenLiveSshOverlay()
    {
        IsCommandsOverlayOpen = false;
        IsAboutOverlayOpen = false;
        IsLiveSshOverlayOpen = true;
    }

    [RelayCommand]
    private void CloseLiveSshOverlay()
    {
        if (!IsBusy) IsLiveSshOverlayOpen = false;
    }

    [RelayCommand]
    private void OpenCommandsOverlay()
    {
        IsLiveSshOverlayOpen = false;
        IsAboutOverlayOpen = false;
        IsCommandsOverlayOpen = true;
    }

    [RelayCommand]
    private void CloseCommandsOverlay() => IsCommandsOverlayOpen = false;

    [RelayCommand]
    private void OpenAboutOverlay()
    {
        IsLiveSshOverlayOpen = false;
        IsCommandsOverlayOpen = false;
        IsAboutOverlayOpen = true;
    }

    [RelayCommand]
    private void CloseAboutOverlay() => IsAboutOverlayOpen = false;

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
        Dispatcher.UIThread.Post(() => ShowAlert("Operation Failed", ex.Message, isError: true));
    }

    [RelayCommand]
    private void ToggleChangelog()
    {
        IsChangelogVisible = !IsChangelogVisible;
        ChangelogToggleText = IsChangelogVisible ? "Hide Release History" : "View Release History";
    }

    [RelayCommand]
    private void OpenReleases() => OpenBrowser($"{RepositoryUrl}/releases");

    [RelayCommand]
    private void OpenIssues() => OpenBrowser($"{RepositoryUrl}/issues");

    [RelayCommand]
    private void OpenLinkedIn() => OpenBrowser("https://www.linkedin.com/in/yash-nalawde");

    [RelayCommand]
    private void OpenGitHub() => OpenBrowser("https://github.com/Majordean0303");

    private static void OpenBrowser(string url)
    {
        try { Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true }); }
        catch { }
    }

    [RelayCommand]
    private async Task CheckForUpdatesAsync()
    {
        if (IsCheckingUpdate) return;
        IsCheckingUpdate = true;
        HasUpdateMessage = true;
        IsUpdateAvailable = false;
        UpdateStatusText = "Checking LazyAutomatar releases for updates...";

        try
        {
            var info = await _updateService.CheckForUpdatesAsync();
            _latestUpdateInfo = info;

            if (!string.IsNullOrEmpty(info.ErrorMessage))
            {
                UpdateStatusText = info.ErrorMessage;
            }
            else if (info.IsUpdateAvailable)
            {
                IsUpdateAvailable = true;
                ReleaseNotes = string.IsNullOrWhiteSpace(info.ReleaseNotes) ? "New release available on GitHub." : info.ReleaseNotes;
                UpdateStatusText = $"Update available: v{info.LatestVersion} (current v{info.CurrentVersion})";
            }
            else
            {
                UpdateStatusText = $"You are running the latest version (v{info.CurrentVersion}).";
            }
        }
        catch (Exception ex)
        {
            UpdateStatusText = $"Update check failed: {ex.Message}";
        }
        finally
        {
            IsCheckingUpdate = false;
        }
    }

    [RelayCommand]
    private async Task DownloadAndInstallUpdateAsync()
    {
        if (_latestUpdateInfo is not { IsUpdateAvailable: true } info || IsDownloadingUpdate) return;
        IsDownloadingUpdate = true;
        DownloadProgress = 0;
        UpdateStatusText = $"Downloading v{info.LatestVersion}...";

        try
        {
            var progress = new Progress<double>(p => Dispatcher.UIThread.Post(() => DownloadProgress = p));
            await _updateService.DownloadAndInstallAsync(info, progress);
            UpdateStatusText = "Launching installer...";
        }
        catch (Exception ex)
        {
            UpdateStatusText = $"Update download failed: {ex.Message}";
        }
        finally
        {
            IsDownloadingUpdate = false;
        }
    }

    partial void OnSeedChanged(string value)
    {
        var count = IpTargetParser.ExpandTargets(value).Count;
        SeedCountText = count == 1 ? "1 target" : $"{count} targets";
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
        if (list.Length == 0)
        {
            InputSummary = "No capture sources selected — browse Files / ZIP, Folder, or drop items here";
            return;
        }
        var names = list.Take(3).Select(p => Path.GetFileName(p.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));
        var preview = string.Join(", ", names);
        if (list.Length > 3) preview += $", +{list.Length - 3} more";
        InputSummary = $"{list.Length} source{(list.Length == 1 ? "" : "s")} selected: {preview}";
    }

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

    void AddLog(string message) => Logs += message + Environment.NewLine;

    void SetAnalysis(HandoverAnalysis result)
    {
        Analysis = result;
        Diagram = result.Layout;
        Graph = result.Graph;
        Refresh();
        if (result.Notes.Count > 0)
            Logs += string.Join(Environment.NewLine, result.Notes) + Environment.NewLine;
        Status = $"{result.Switches.Count} inventory rows · {result.Ports.Count} neighbor ports · {result.Sfps.Count} SFPs · {result.Vlans.Count} VLANs · {result.AuditFindings.Count} audit findings · {result.Layout.Links.Count} topology wires";
    }

    partial void OnSearchChanged(string value) => Refresh();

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
        foreach (var af in a.AuditFindings.Where(af => Matches($"{af.Severity} {af.Category} {af.Hostname} {af.Target} {af.Finding}")))
            AuditFindings.Add(af);
    }

    public Task AnalyzeAsync() => RunAsync(async token =>
    {
        if (string.IsNullOrWhiteSpace(Site))
            throw new ArgumentException("Location name is required before analyzing captures.");

        var inputs = InputPaths.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (inputs.Length == 0)
            throw new ArgumentException("Select at least one capture file, ZIP archive, or folder first.");

        string? normalizedMgmtVlan = NormalizeMgmtVlan(ManagementVlan);
        Logs = "";
        Status = "Scanning capture sources...";
        var options = Options;
        var messages = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var result = await Task.Run(() => HandoverAnalysis.FromFiles(inputs, options, message =>
        {
            messages.Enqueue(message);
            Dispatcher.UIThread.Post(() => Status = message);
        }, token), token);
        token.ThrowIfCancellationRequested();
        Logs = string.Join(Environment.NewLine, messages) + (messages.IsEmpty ? "" : Environment.NewLine);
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
        if (string.IsNullOrWhiteSpace(Site)) throw new ArgumentException("Enter a site location in the top bar first.");
        var options = Options;
        var seeds = IpTargetParser.ExpandTargets(Seed);
        if (seeds.Count == 0) throw new ArgumentException("Enter at least one seed IP, CIDR, or IP range.");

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

        var service = new BoundedLiveCapture(new SshTelnetSessionFactory());
        var result = await service.RunAsync(seeds, credPool, CaptureDirectory,
            new((int)Workers, (int)MaxHops, Traverse: Traverse, IncludeAps: IncludeAps, SubnetFilter: SubnetFilter),
            message => Dispatcher.UIThread.Post(() => Status = message), token);
        foreach (var e in result.Errors) AddLog(e);
        InputPaths = string.Join(Environment.NewLine, result.Files);
        if (result.Files.Count == 0) throw new IOException("No complete captures were collected. Inspect Evidence log.");
        IsLiveSshOverlayOpen = false;
        SetAnalysis(await Task.Run(() => HandoverAnalysis.FromFiles(result.Files, options, token: token), token));
    });

    public Task ExportAsync(string path, string kind) => RunAsync(async token =>
    {
        if (kind == "captures")
        {
            await Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                ZipArchiveService.CreateBackupsZip(CaptureDirectory, path);
            }, token);
            Status = "Captured logs exported: " + Path.GetFileName(path);
            return;
        }
        var analysis = Analysis ?? throw new InvalidOperationException("Analyze captures first.");
        var snapshot = analysis with { Layout = analysis.Layout.CreateSnapshot() };
        var csvKind = SelectedCsvKind;
        await Task.Run(() =>
        {
            token.ThrowIfCancellationRequested();
            switch (kind)
            {
                case "xlsx": snapshot.ExportExcel(path, "full"); break;
                case "csv": snapshot.ExportCsv(path, csvKind); break;
                case "zip": snapshot.ExportBundle(path); break;
                case "drawio": snapshot.ExportDrawIo(path); break;
            }
        }, token);
        Status = "Export saved: " + Path.GetFileName(path);
    });

    public void ResetLayout()
    {
        if (Analysis is { } a && !IsBusy)
        {
            Diagram = DiagramLayoutEngine.Build(
                a.Layout.Nodes.Values.Select(n => new DiagramNode(n.Id, n.Role, n.Location)),
                a.Layout.Links.Select(l => new DiagramLink(l.Id, l.A, l.B, l.APort, l.BPort, l.Kind, l.PortChannelId, l.IsFiber, l.MediaType)));
            Analysis = a with { Layout = Diagram };
        }
    }
}
