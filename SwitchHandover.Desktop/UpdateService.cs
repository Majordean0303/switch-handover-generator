using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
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

public sealed class UpdateService
{
    public const string GitHubRepo = "LazyAutomatar/switch-handover-generator";
    public const string ManifestUrl = "https://github.com/" + GitHubRepo + "/releases/latest/download/update_manifest.json";
    private const string TrustedDownloadHost = "github.com";
    private const string TrustedDownloadPath = "/" + GitHubRepo + "/releases/download/";

    private static readonly Regex VersionPattern = new(@"^\d+\.\d+\.\d+(-[0-9A-Za-z.]+)?$", RegexOptions.Compiled);
    private static readonly Regex Sha256Pattern = new(@"^[0-9a-fA-F]{64}$", RegexOptions.Compiled);

    public static string CurrentVersion { get; } = ResolveCurrentVersion();

    private static readonly HttpClient ManifestHttpClient = CreateHttpClient(TimeSpan.FromSeconds(45));
    private static readonly HttpClient DownloadHttpClient = CreateHttpClient(TimeSpan.FromMinutes(10));

    private static string ResolveCurrentVersion()
    {
        var asm = typeof(UpdateService).Assembly;
        string? version = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (string.IsNullOrWhiteSpace(version))
            version = asm.GetName().Version?.ToString(3);
        return (version ?? "2.0.0").Split('+')[0].Trim();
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

    public async Task<UpdateInfo> CheckForUpdatesAsync(CancellationToken ct = default)
    {
        string currentVer = CurrentVersion;
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, ManifestUrl);
            req.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
            using var resp = await ManifestHttpClient.SendAsync(req, ct);

            if (resp.StatusCode == HttpStatusCode.NotFound)
                return new UpdateInfo { CurrentVersion = currentVer, LatestVersion = currentVer };

            resp.EnsureSuccessStatusCode();
            string json = await resp.Content.ReadAsStringAsync(ct);
            var manifest = JsonSerializer.Deserialize<UpdateManifestDto>(json)
                ?? throw new InvalidOperationException("Invalid update manifest format.");

            return EvaluateManifest(manifest, currentVer);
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

    public static UpdateInfo EvaluateManifest(UpdateManifestDto manifest, string currentVer)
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
            string? problem = ValidateDownload(downloadUrl, sha256);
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
            FromOfficialSource = true
        };
    }

    private static UpdateInfo Failure(string currentVer, string message) => new()
    {
        CurrentVersion = currentVer,
        LatestVersion = currentVer,
        IsUpdateAvailable = false,
        ErrorMessage = message
    };

    private static string? ValidateDownload(string? downloadUrl, string? sha256)
    {
        if (string.IsNullOrWhiteSpace(downloadUrl))
            return "the manifest has no download URL.";

        if (!Uri.TryCreate(downloadUrl.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return "the download URL must be an HTTPS address.";

        bool trusted = uri.Host.Equals(TrustedDownloadHost, StringComparison.OrdinalIgnoreCase)
            && uri.IsDefaultPort
            && string.IsNullOrEmpty(uri.UserInfo)
            && uri.AbsolutePath.StartsWith(TrustedDownloadPath, StringComparison.OrdinalIgnoreCase);

        if (!trusted)
            return $"the download URL is not a release asset of {GitHubRepo}.";

        if (string.IsNullOrWhiteSpace(sha256) || !Sha256Pattern.IsMatch(sha256.Trim()))
            return "the manifest has no valid SHA-256 checksum.";

        return null;
    }

    public async Task DownloadAndInstallAsync(UpdateInfo info, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        if (!info.IsUpdateAvailable || string.IsNullOrWhiteSpace(info.DownloadUrl))
            throw new InvalidOperationException("No valid update package is available.");

        string? problem = ValidateDownload(info.DownloadUrl, info.Sha256);
        if (problem != null)
            throw new InvalidOperationException($"Update rejected: {problem}");

        string tempDir = Path.Combine(Path.GetTempPath(), "SwitchHandover_Update");
        Directory.CreateDirectory(tempDir);
        string installerPath = Path.Combine(tempDir, $"SwitchHandoverGenerator_UserSetup_v{info.LatestVersion}.exe");

        using var resp = await DownloadHttpClient.GetAsync(info.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();

        long total = resp.Content.Headers.ContentLength ?? info.FileSizeBytes;
        await using (var src = await resp.Content.ReadAsStreamAsync(ct))
        await using (var dst = new FileStream(installerPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
        {
            var buffer = new byte[81920];
            long readTotal = 0;
            int read;
            while ((read = await src.ReadAsync(buffer, ct)) > 0)
            {
                await dst.WriteAsync(buffer.AsMemory(0, read), ct);
                readTotal += read;
                if (total > 0) progress?.Report((double)readTotal / total);
            }
        }

        string actualHash;
        await using (var fs = File.OpenRead(installerPath))
            actualHash = Convert.ToHexString(await SHA256.HashDataAsync(fs, ct));

        if (!actualHash.Equals(info.Sha256!.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(installerPath);
            throw new InvalidOperationException("Downloaded installer failed SHA-256 verification.");
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = installerPath,
            Arguments = "/SILENT /CLOSEAPPLICATIONS",
            UseShellExecute = true
        });

        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown();
    }

    public static int CompareVersions(string a, string b)
    {
        var pa = a.Split('-')[0].Split('.').Select(s => int.TryParse(s, out int n) ? n : 0).ToArray();
        var pb = b.Split('-')[0].Split('.').Select(s => int.TryParse(s, out int n) ? n : 0).ToArray();
        for (int i = 0; i < Math.Max(pa.Length, pb.Length); i++)
        {
            int va = i < pa.Length ? pa[i] : 0;
            int vb = i < pb.Length ? pb[i] : 0;
            if (va != vb) return va.CompareTo(vb);
        }
        return 0;
    }
}
