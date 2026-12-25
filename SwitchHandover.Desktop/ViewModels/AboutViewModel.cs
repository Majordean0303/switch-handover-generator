using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FluentAvalonia.UI.Controls;

namespace SwitchHandover.Desktop;

public partial class AboutViewModel : ObservableObject
{
    public const string BuyMeACoffeeUrl = "https://buymeacoffee.com/yashn0303";
    public const string LinkedInUrl = "https://www.linkedin.com/in/yash-nalawde";
    public const string DeveloperGitHubUrl = "https://github.com/Majordean0303";

    private readonly IUpdateService _updateService;
    private UpdateInfo? _latestUpdateInfo;

    public string AppVersion => UpdateService.CurrentVersion;
    public string BuildIdentity => typeof(AboutViewModel).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? UpdateService.CurrentVersion;
    public string RuntimeDetails => $"{RuntimeInformation.OSDescription} • {RuntimeInformation.ProcessArchitecture}";
    public string ReleaseChannel => UpdateService.CurrentVersion.Contains('-') ? "Test / prerelease" : "Stable / release";
    public string Framework => ".NET 10.0 Runtime with Avalonia 11 Fluent UI";
    public string DeveloperName => "Yash Nalawde";
    public string RepositoryUrl => $"https://github.com/{UpdateService.GitHubRepo}";
    public string RepositoryDisplay => $"github.com/{UpdateService.GitHubRepo}";
    public string IssuesUrl => $"https://github.com/{UpdateService.GitHubRepo}/issues";

    private static readonly string LogDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SwitchHandover",
        "Captures");

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanReviewUpdate))]
    private bool isCheckingUpdate;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanReviewUpdate))]
    private bool isDownloadingUpdate;

    [ObservableProperty] private double downloadProgress;
    [ObservableProperty] private string updateStatusText = string.Empty;
    [ObservableProperty] private bool hasUpdateMessage;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanReviewUpdate))]
    private bool isUpdateAvailable;

    [ObservableProperty] private string latestVersion = string.Empty;
    [ObservableProperty] private string releaseNotes = string.Empty;
    [ObservableProperty] private bool isReviewingUpdate;

    [ObservableProperty] private bool isChangelogVisible;
    [ObservableProperty] private string changelogToggleText = "View Changelog & Release History";
    [ObservableProperty] private Symbol changelogToggleSymbol = Symbol.Document;

    public bool CanInstallUpdates => _updateService.SupportsInstallation;
    public bool CanReviewUpdate => IsUpdateAvailable && !IsCheckingUpdate &&
        !IsDownloadingUpdate && !string.IsNullOrWhiteSpace(_latestUpdateInfo?.DownloadUrl);

    public ObservableCollection<ChangelogEntryItem> ChangelogHistory { get; } = [];

    public AboutViewModel(IUpdateService updateService)
    {
        _updateService = updateService;
        foreach (var entry in ChangelogService.LoadInstalledHistory())
            ChangelogHistory.Add(entry);
    }

    public AboutViewModel() : this(new UpdateService()) { }

    public void ApplyUpdateCheckResult(UpdateInfo info)
    {
        _latestUpdateInfo = info;
        HasUpdateMessage = true;

        if (!string.IsNullOrEmpty(info.ErrorMessage))
        {
            IsUpdateAvailable = false;
            IsReviewingUpdate = false;
            LatestVersion = string.Empty;
            ReleaseNotes = string.Empty;
            UpdateStatusText = info.ErrorMessage;
            return;
        }

        if (info.IsUpdateAvailable)
        {
            IsUpdateAvailable = true;
            LatestVersion = info.LatestVersion;
            ReleaseNotes = string.IsNullOrWhiteSpace(info.ReleaseNotes)
                ? "New release available on GitHub."
                : info.ReleaseNotes;
            UpdateStatusText = $"Update available: v{info.LatestVersion} (current v{info.CurrentVersion})";
            SyncIncomingVersionToChangelog(info.LatestVersion, ReleaseNotes, info.PublishedAt);
        }
        else
        {
            IsUpdateAvailable = false;
            IsReviewingUpdate = false;
            LatestVersion = info.LatestVersion;
            ReleaseNotes = string.Empty;
            UpdateStatusText = $"Switch Handover Generator is up to date (v{info.CurrentVersion}).";
        }
    }

    public void SyncIncomingVersionToChangelog(string version, string notes, DateTime? publishedAt = null)
    {
        string clean = version.Trim().TrimStart('v', 'V');
        if (string.IsNullOrWhiteSpace(clean)) return;
        string tag = "v" + clean;
        var highlights = ChangelogService.ParseHighlights(notes);
        var incoming = new ChangelogEntryItem(
            tag,
            publishedAt?.ToString("yyyy-MM-dd") ?? "Incoming release",
            $"Release {tag} highlights",
            highlights);

        for (int i = 0; i < ChangelogHistory.Count; i++)
        {
            if (string.Equals(ChangelogHistory[i].VersionTag, tag, StringComparison.OrdinalIgnoreCase))
            {
                ChangelogHistory[i] = incoming;
                return;
            }
        }
        ChangelogHistory.Insert(0, incoming);
    }

    [RelayCommand]
    private async Task CheckForUpdatesAsync()
    {
        if (IsCheckingUpdate || IsDownloadingUpdate) return;
        IsCheckingUpdate = true;
        HasUpdateMessage = true;
        IsUpdateAvailable = false;
        IsReviewingUpdate = false;
        UpdateStatusText = "Checking LazyAutomatar releases for updates...";

        try
        {
            var info = await _updateService.CheckForUpdatesAsync(null, CancellationToken.None);
            ApplyUpdateCheckResult(info);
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
    private void ReviewUpdate()
    {
        if (IsUpdateAvailable)
        {
            HasUpdateMessage = true;
            IsReviewingUpdate = true;
        }
        else if (!IsCheckingUpdate)
        {
            _ = CheckForUpdatesCommand.ExecuteAsync(null);
        }
    }

    [RelayCommand]
    private void CancelUpdateReview() => IsReviewingUpdate = false;

    [RelayCommand]
    private async Task DownloadAndInstallUpdateAsync()
    {
        if (_latestUpdateInfo is not { IsUpdateAvailable: true } info || IsDownloadingUpdate || IsCheckingUpdate || !CanInstallUpdates)
            return;

        IsDownloadingUpdate = true;
        IsReviewingUpdate = false;
        DownloadProgress = 0;
        UpdateStatusText = $"Downloading v{info.LatestVersion}...";

        try
        {
            var progress = new Progress<double>(p => Dispatcher.UIThread.Post(() =>
            {
                DownloadProgress = p;
                UpdateStatusText = $"Downloading v{info.LatestVersion}: {p:P0}";
            }));
            string installerPath = await _updateService.DownloadUpdateAsync(info, progress, CancellationToken.None);
            UpdateStatusText = $"Installing v{info.LatestVersion}...";
            await _updateService.InstallAndRestartAsync(installerPath);
        }
        catch (Exception ex)
        {
            UpdateStatusText = $"Update failed: {ex.Message}";
            IsDownloadingUpdate = false;
        }
    }

    [RelayCommand]
    private void ToggleChangelog()
    {
        IsChangelogVisible = !IsChangelogVisible;
        ChangelogToggleText = IsChangelogVisible ? "Hide Release History" : "View Changelog & Release History";
        ChangelogToggleSymbol = IsChangelogVisible ? Symbol.ChevronUp : Symbol.Document;
    }

    [RelayCommand]
    private void OpenLogFolder()
    {
        try
        {
            Directory.CreateDirectory(LogDirectory);
            Process.Start(new ProcessStartInfo { FileName = LogDirectory, UseShellExecute = true });
        }
        catch { }
    }

    [RelayCommand]
    private void OpenReleases() => OpenBrowser($"{RepositoryUrl}/releases");

    [RelayCommand]
    private void OpenIssues() => OpenBrowser(IssuesUrl);

    [RelayCommand]
    private void OpenLinkedIn() => OpenBrowser(LinkedInUrl);

    [RelayCommand]
    private void OpenGitHub() => OpenBrowser(DeveloperGitHubUrl);

    [RelayCommand]
    private void OpenRepository() => OpenBrowser(RepositoryUrl);

    [RelayCommand]
    private void OpenBuyMeACoffee() => OpenBrowser(BuyMeACoffeeUrl);

    private static void OpenBrowser(string url)
    {
        try
        {
            if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http")
                Process.Start(new ProcessStartInfo { FileName = uri.AbsoluteUri, UseShellExecute = true });
        }
        catch { }
    }
}
