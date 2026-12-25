using System.Text.Json;

namespace SwitchHandover.Desktop.Services;

/// <summary>Preferences kept between launches. Credentials and captured data are never stored here.</summary>
public sealed class AppSettings
{
    public int ThemeIndex { get; set; } = 1;
    public int UiScaleIndex { get; set; }
    public double Zoom { get; set; } = 1.0;
    public string LocationType { get; set; } = "Branch";
    public bool IncludeSfps { get; set; } = true;
    public bool IncludeAllPorts { get; set; } = true;
    public bool UseVaultAsFallback { get; set; } = true;
    public bool RedactSecretsInLogs { get; set; } = true;
    public bool Traverse { get; set; } = true;
    public bool IncludeAps { get; set; } = true;
    public int Workers { get; set; } = 5;
    public int MaxHops { get; set; } = 8;
    public string ReportOrganization { get; set; } = "";
    public string ReportEngineer { get; set; } = "";
    /// <summary>A small PNG as Base64 text, kept here so the logo survives when the original file is moved.</summary>
    public string? ReportLogo { get; set; }
}

/// <summary>Reads and writes <see cref="AppSettings"/> as JSON. A damaged file falls back to defaults.</summary>
public sealed class SettingsStore(string path)
{
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SwitchHandover", "settings.json");

    public string FilePath { get; } = path;

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Json) ?? new();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        return new();
    }

    public void Save(AppSettings settings)
    {
        try
        {
            // Synchronous on purpose: this runs on the UI thread, where blocking on an async write
            // would deadlock (its continuation waits for the same thread). The file is tiny.
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var temporary = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, JsonSerializer.Serialize(settings, Json));
                File.Move(temporary, FilePath, true);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
