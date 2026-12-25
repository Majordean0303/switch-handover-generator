using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;

namespace SwitchHandover.Desktop;

public sealed record UpdateInfo
{
    public string CurrentVersion { get; init; } = UpdateService.CurrentVersion;
    public string LatestVersion { get; init; } = UpdateService.CurrentVersion;
    public bool IsUpdateAvailable { get; init; }
    public string Title { get; init; } = string.Empty;
    public string ReleaseNotes { get; init; } = string.Empty;
    public string? DownloadUrl { get; init; }
    public DateTime? PublishedAt { get; init; }
    public long FileSizeBytes { get; init; }
    public string? Sha256 { get; init; }
    public string? ErrorMessage { get; init; }
    public bool FromOfficialSource { get; init; }
}

public sealed class UpdatePackageDto
{
    [JsonPropertyName("platform")]
    public string Platform { get; set; } = string.Empty;

    [JsonPropertyName("packageType")]
    public string PackageType { get; set; } = string.Empty;

    [JsonPropertyName("filename")]
    public string Filename { get; set; } = string.Empty;

    [JsonPropertyName("sha256")]
    public string? Sha256 { get; set; }

    [JsonPropertyName("bytes")]
    public long Bytes { get; set; }
}

public sealed class UpdateManifestDto
{
    [JsonPropertyName("version")]
    public string Version { get; set; } = string.Empty;

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("releaseNotes")]
    public string ReleaseNotes { get; set; } = string.Empty;

    [JsonPropertyName("publishedAt")]
    public DateTime? PublishedAt { get; set; }

    [JsonPropertyName("downloadUrl")]
    public string DownloadUrl { get; set; } = string.Empty;

    [JsonPropertyName("sha256")]
    public string? Sha256 { get; set; }

    [JsonPropertyName("fileSizeBytes")]
    public long FileSizeBytes { get; set; }

    [JsonPropertyName("packages")]
    public List<UpdatePackageDto>? Packages { get; set; }
}

public interface IUpdateService
{
    bool SupportsInstallation { get; }
    Task<UpdateInfo> CheckForUpdatesAsync(string? customManifestUrlOrPath = null, CancellationToken ct = default);
    Task<string> DownloadUpdateAsync(UpdateInfo info, IProgress<double>? progress = null, CancellationToken ct = default);
    void LaunchInstallerAndExit(string installerPath);
}

public sealed class UpdateService : IUpdateService
{
    public const string GitHubRepo = "LazyAutomatar/Switch-Handover-Generator";
    public const string ManifestUrl = "https://github.com/" + GitHubRepo + "/releases/latest/download/update_manifest.json";
    public const string ReleasesBaseUrl = "https://github.com/" + GitHubRepo + "/releases";
    private const string TrustedDownloadHost = "github.com";
    private const string TrustedDownloadPath = "/" + GitHubRepo + "/releases/download/";

    private static readonly Regex VersionPattern = new(@"^\d+\.\d+\.\d+(-[0-9A-Za-z.]+)?$", RegexOptions.Compiled);
    private static readonly Regex Sha256Pattern = new(@"^[0-9a-fA-F]{64}$", RegexOptions.Compiled);

    public static string CurrentVersion { get; } = ResolveCurrentVersion();

    public bool SupportsInstallation => OperatingSystem.IsWindows();

    private static readonly HttpClient ManifestHttpClient = CreateHttpClient(TimeSpan.FromSeconds(45));
    private static readonly HttpClient DownloadHttpClient = CreateHttpClient(TimeSpan.FromMinutes(15));

    private static string ResolveCurrentVersion()
    {
        var asm = typeof(UpdateService).Assembly;
        string? version = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (string.IsNullOrWhiteSpace(version))
            version = asm.GetName().Version?.ToString(3);
        return (version ?? "2.3.0").Split('+')[0].Trim();
    }

    private static HttpClient CreateHttpClient(TimeSpan timeout)
    {
        var handler = new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            UseProxy = true,
            DefaultProxyCredentials = CredentialCache.DefaultCredentials
        };
        var client = new HttpClient(handler) { Timeout = timeout };
        client.DefaultRequestHeaders.UserAgent.TryParseAdd($"SwitchHandoverGenerator/{CurrentVersion}");
        return client;
    }

    public Task<UpdateInfo> CheckForUpdatesAsync(CancellationToken ct) => CheckForUpdatesAsync(null, ct);

    public async Task<UpdateInfo> CheckForUpdatesAsync(string? customManifestUrlOrPath = null, CancellationToken ct = default)
    {
        string currentVer = CurrentVersion;
        bool custom = !string.IsNullOrWhiteSpace(customManifestUrlOrPath);
        // A local beta must never offer to "update" itself to the public stable release.
        if (BuildChannel.IsLocalBeta && !custom)
            return new UpdateInfo { CurrentVersion = currentVer, LatestVersion = currentVer, FromOfficialSource = true };
        try
        {
            string? json = await ReadManifestJsonAsync(custom ? customManifestUrlOrPath!.Trim() : ManifestUrl, custom, ct);
            if (json == null)
                return new UpdateInfo { CurrentVersion = currentVer, LatestVersion = currentVer, FromOfficialSource = !custom };

            var manifest = JsonSerializer.Deserialize<UpdateManifestDto>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            }) ?? throw new InvalidOperationException("Invalid update manifest format.");

            return EvaluateManifest(manifest, currentVer, enforceOfficialSource: !custom);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return Failure(currentVer, $"Update check failed: {ex.Message}");
        }
    }

    private static async Task<string?> ReadManifestJsonAsync(string urlOrPath, bool custom, CancellationToken ct)
    {
        if (urlOrPath.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Manifest URLs must use HTTPS.");

        if (urlOrPath.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, urlOrPath);
            req.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
            using var resp = await ManifestHttpClient.SendAsync(req, ct);

            if (!custom && resp.StatusCode == HttpStatusCode.NotFound)
                return null;

            resp.EnsureSuccessStatusCode();
            return await resp.Content.ReadAsStringAsync(ct);
        }

        return await File.ReadAllTextAsync(urlOrPath, ct);
    }

    public static UpdateInfo EvaluateManifest(UpdateManifestDto manifest, string currentVer, bool enforceOfficialSource = true)
    {
        string latest = (manifest.Version ?? string.Empty).Trim().TrimStart('v', 'V');
        if (!VersionPattern.IsMatch(latest))
            return Failure(currentVer, $"The update manifest has an invalid version ('{manifest.Version}').");

        string downloadUrl = manifest.DownloadUrl;
        string? sha256 = manifest.Sha256;
        long size = manifest.FileSizeBytes;

        if (string.IsNullOrWhiteSpace(downloadUrl) && manifest.Packages is { Count: > 0 } pkgs)
        {
            var installer = pkgs.FirstOrDefault(p => p.PackageType.Equals("installer", StringComparison.OrdinalIgnoreCase)) ?? pkgs[0];
            downloadUrl = $"https://github.com/{GitHubRepo}/releases/download/v{latest}/{installer.Filename}";
            sha256 ??= installer.Sha256;
            if (size <= 0) size = installer.Bytes;
        }

        bool isNewer = CompareVersions(latest, currentVer) > 0;
        if (isNewer)
        {
            string? problem = ValidateDownload(downloadUrl, sha256, enforceOfficialSource);
            if (problem != null)
                return Failure(currentVer, $"Update v{latest} was rejected: {problem}");
        }

        return new UpdateInfo
        {
            CurrentVersion = currentVer,
            LatestVersion = latest,
            IsUpdateAvailable = isNewer,
            Title = manifest.Title,
            ReleaseNotes = manifest.ReleaseNotes,
            DownloadUrl = downloadUrl,
            PublishedAt = manifest.PublishedAt,
            FileSizeBytes = size,
            Sha256 = sha256,
            FromOfficialSource = enforceOfficialSource
        };
    }

    private static UpdateInfo Failure(string currentVer, string message) => new()
    {
        CurrentVersion = currentVer,
        LatestVersion = currentVer,
        IsUpdateAvailable = false,
        ErrorMessage = message
    };

    private static string? ValidateDownload(string? downloadUrl, string? sha256, bool enforceOfficialSource)
    {
        if (string.IsNullOrWhiteSpace(downloadUrl))
            return "the manifest has no download URL.";

        if (!Uri.TryCreate(downloadUrl.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return "the download URL must be an HTTPS address.";

        if (enforceOfficialSource)
        {
            bool trusted = uri.Host.Equals(TrustedDownloadHost, StringComparison.OrdinalIgnoreCase)
                && uri.IsDefaultPort
                && string.IsNullOrEmpty(uri.UserInfo)
                && uri.AbsolutePath.StartsWith(TrustedDownloadPath, StringComparison.OrdinalIgnoreCase);

            if (!trusted)
                return $"the download URL is not a release asset of {GitHubRepo}.";
        }

        if (string.IsNullOrWhiteSpace(sha256) || !Sha256Pattern.IsMatch(sha256.Trim()))
            return "the manifest has no valid SHA-256 checksum.";

        return null;
    }

    public async Task<string> DownloadUpdateAsync(UpdateInfo info, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        if (!info.IsUpdateAvailable || string.IsNullOrWhiteSpace(info.DownloadUrl))
            throw new InvalidOperationException("No valid update package is available.");

        string? problem = ValidateDownload(info.DownloadUrl, info.Sha256, info.FromOfficialSource);
        if (problem != null)
            throw new InvalidOperationException($"Update rejected: {problem}");

        string safeVersion = Regex.Replace(info.LatestVersion, @"[^0-9A-Za-z.\-]", "_");
        string tempDir = Path.Combine(Path.GetTempPath(), "SwitchHandover_Update");
        Directory.CreateDirectory(tempDir);
        string installerPath = Path.Combine(tempDir, $"SwitchHandoverGenerator_Setup_v{safeVersion}.exe");
        string partialPath = installerPath + ".part";

        try
        {
            using var resp = await DownloadHttpClient.GetAsync(info.DownloadUrl.Trim(), HttpCompletionOption.ResponseHeadersRead, ct);
            resp.EnsureSuccessStatusCode();

            long? total = resp.Content.Headers.ContentLength ?? (info.FileSizeBytes > 0 ? info.FileSizeBytes : null);
            await using (var src = await resp.Content.ReadAsStreamAsync(ct))
            await using (var dst = new FileStream(partialPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
            {
                var buffer = new byte[81920];
                long readTotal = 0;
                int read;
                while ((read = await src.ReadAsync(buffer, ct)) > 0)
                {
                    await dst.WriteAsync(buffer.AsMemory(0, read), ct);
                    readTotal += read;
                    if (total is > 0) progress?.Report((double)readTotal / total.Value);
                }
                await dst.FlushAsync(ct);
            }

            await ValidateDownloadedBinaryAsync(partialPath, info.Sha256!, ct);
            File.Move(partialPath, installerPath, overwrite: true);
        }
        catch
        {
            try { if (File.Exists(partialPath)) File.Delete(partialPath); } catch { }
            throw;
        }

        progress?.Report(1.0);
        return installerPath;
    }

    public static async Task ValidateDownloadedBinaryAsync(string filePath, string expectedSha256, CancellationToken ct = default)
    {
        await using var fs = File.OpenRead(filePath);
        var header = new byte[2];
        if (await fs.ReadAsync(header.AsMemory(0, 2), ct) < 2 || header[0] != 0x4D || header[1] != 0x5A)
            throw new SecurityException("Downloaded file failed binary integrity verification (invalid PE header).");

        fs.Position = 0;
        string actualHash = Convert.ToHexString(await SHA256.HashDataAsync(fs, ct));
        if (!actualHash.Equals(expectedSha256.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new SecurityException($"Downloaded installer failed SHA-256 verification (expected {expectedSha256}, got {actualHash}).");
    }

    public void LaunchInstallerAndExit(string installerPath)
    {
        if (!File.Exists(installerPath))
            throw new FileNotFoundException("Installer executable was not found.", installerPath);

        using (var fs = File.OpenRead(installerPath))
        {
            var header = new byte[2];
            if (fs.Read(header, 0, 2) < 2 || header[0] != 0x4D || header[1] != 0x5A)
            {
                try { fs.Close(); File.Delete(installerPath); } catch { }
                throw new SecurityException("Downloaded file failed binary integrity verification (invalid PE header).");
            }
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = installerPath,
            Arguments = "/VERYSILENT /SP- /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /NORESTARTAPPLICATIONS /RELAUNCH",
            UseShellExecute = true
        });

        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown();
    }

    public async Task DownloadAndInstallAsync(UpdateInfo info, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        var installerPath = await DownloadUpdateAsync(info, progress, ct);
        LaunchInstallerAndExit(installerPath);
    }

    public static int CompareVersions(string v1, string v2)
    {
        string clean1 = v1.Split(' ')[0].Trim();
        string clean2 = v2.Split(' ')[0].Trim();

        if (TryParseSemVer(clean1, out var numeric1, out var pre1) && TryParseSemVer(clean2, out var numeric2, out var pre2))
        {
            int cmp = numeric1.CompareTo(numeric2);
            if (cmp != 0) return cmp;

            if (pre1.Length == 0 && pre2.Length == 0) return 0;
            if (pre1.Length == 0) return 1;
            if (pre2.Length == 0) return -1;

            return ComparePreRelease(pre1, pre2);
        }

        return string.Compare(clean1, clean2, StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryParseSemVer(string raw, out Version numeric, out string preRelease)
    {
        string s = raw.TrimStart('v', 'V');
        int plus = s.IndexOf('+');
        if (plus >= 0) s = s[..plus];

        preRelease = string.Empty;
        int dash = s.IndexOf('-');
        if (dash >= 0)
        {
            preRelease = s[(dash + 1)..];
            s = s[..dash];
        }

        if (Version.TryParse(s, out var parsed))
        {
            numeric = parsed;
            return true;
        }

        numeric = new Version(0, 0);
        return false;
    }

    private static int ComparePreRelease(string a, string b)
    {
        var partsA = a.Split('.');
        var partsB = b.Split('.');

        for (int i = 0; i < Math.Min(partsA.Length, partsB.Length); i++)
        {
            bool numA = long.TryParse(partsA[i], out long valA);
            bool numB = long.TryParse(partsB[i], out long valB);

            int cmp = numA && numB ? valA.CompareTo(valB)
                    : numA ? -1
                    : numB ? 1
                    : string.Compare(partsA[i], partsB[i], StringComparison.OrdinalIgnoreCase);

            if (cmp != 0) return cmp;
        }

        return partsA.Length.CompareTo(partsB.Length);
    }
}
