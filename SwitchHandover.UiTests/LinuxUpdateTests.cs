using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Security;
using System.Security.Cryptography;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using SwitchHandover.Desktop;
using SwitchHandover.Desktop.Views;
using Xunit;

namespace SwitchHandover.UiTests;

/// <summary>Updating inside the app on Linux: the right package, the same checks as on Windows, and never a broken installation.</summary>
public sealed class LinuxUpdateTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("shg-update-").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    static string Sources([CallerFilePath] string file = "") => Path.Combine(Path.GetDirectoryName(file)!, "..", "SwitchHandover.Desktop", "Assets");

    static UpdateManifestDto Manifest(string platform = "linux-x64", string name = "App-linux-x64.tar.gz", string? sha = null) => new()
    {
        Version = "9.0.0", DownloadUrl = "https://github.com/LazyAutomatar/Switch-Handover-Generator/releases/download/v9.0.0/Setup.exe", Sha256 = new string('a', 64),
        Packages = [new() { Platform = "win-x64", PackageType = "installer", Filename = "Setup.exe", Sha256 = new string('a', 64) },
            new() { Platform = platform, PackageType = "tar.gz", Filename = name, Sha256 = sha ?? new string('b', 64), Bytes = 7 }]
    };

    [Fact]
    public void Linux_gets_its_own_package_and_windows_still_the_installer()
    {
        var linux = UpdateService.EvaluateManifest(Manifest(), "2.3.1", linuxPlatform: "linux-x64");
        Assert.True(linux.IsUpdateAvailable, linux.ErrorMessage);
        Assert.Equal("https://github.com/LazyAutomatar/Switch-Handover-Generator/releases/download/v9.0.0/App-linux-x64.tar.gz", linux.DownloadUrl);
        Assert.Equal((new string('b', 64), 7L), (linux.Sha256, linux.FileSizeBytes));
        Assert.EndsWith("/Setup.exe", UpdateService.EvaluateManifest(Manifest(), "2.3.1").DownloadUrl);
        Assert.False(UpdateService.EvaluateManifest(Manifest(), "9.0.0", linuxPlatform: "linux-x64").IsUpdateAvailable);
    }

    [Theory]
    [InlineData("linux-arm64", "App.tar.gz", null)]
    [InlineData("linux-x64", "../../../other/repo/App.tar.gz", null)]
    [InlineData("linux-x64", "App.exe", null)]
    [InlineData("linux-x64", "App.tar.gz", "")]
    [InlineData("linux-x64", "App.tar.gz", "1234")]
    public void A_package_that_does_not_fit_is_refused(string platform, string name, string? sha)
    {
        var info = UpdateService.EvaluateManifest(Manifest(platform, name, sha), "2.3.1", linuxPlatform: "linux-x64");
        Assert.False(info.IsUpdateAvailable);
        Assert.Contains("rejected", info.ErrorMessage);
    }

    [Fact]
    public async Task Archive_with_another_checksum_or_type_is_refused()
    {
        var file = Path.Combine(_dir, "a.tar.gz");
        File.WriteAllBytes(file, [0x1F, 0x8B, 1, 2]);
        var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)));
        await UpdateService.ValidateDownloadedBinaryAsync(file, hash, archive: true);
        await Assert.ThrowsAsync<SecurityException>(() => UpdateService.ValidateDownloadedBinaryAsync(file, hash));
        await Assert.ThrowsAsync<SecurityException>(() => UpdateService.ValidateDownloadedBinaryAsync(file, new string('0', 64), archive: true));
    }

    /// <summary>A package as it is released, with the real install.sh and a small text file as the program.</summary>
    string Package(string program, string? unreadable = null, bool failingSwap = false)
    {
        var root = Directory.CreateDirectory(Path.Combine(_dir, Guid.NewGuid().ToString("N"))).FullName;
        var tree = Directory.CreateDirectory(Path.Combine(root, "SwitchHandoverGenerator-linux-x64")).FullName;
        File.WriteAllText(Path.Combine(tree, "SwitchHandover.Desktop"), program);
        var script = File.ReadAllText(Path.Combine(Sources(), "install.sh")).Replace("\r\n", "\n");
        // Stands in for a full disk: copying fails half way.
        if (unreadable is not null) script = script.Replace("cp -a \"$SCRIPT_DIR/.\" \"$NEW_DIR/\"", $"cp -a \"$SCRIPT_DIR/SwitchHandover.Desktop\" \"$NEW_DIR/\"; echo '{unreadable}' >&2; exit 1");
        if (failingSwap)
        {
            const string swap = "mv \"$NEW_DIR\" \"$INSTALL_DIR\";";
            Assert.Contains(swap, script);
            script = script.Replace(swap, "false;");
        }
        File.WriteAllText(Path.Combine(tree, "install.sh"), script);
        var archive = Path.Combine(root, "package.tar.gz");
        using var tar = Process.Start("tar", ["-czf", archive, "-C", root, "SwitchHandoverGenerator-linux-x64"]);
        tar.WaitForExit();
        Assert.Equal(0, tar.ExitCode);
        return archive;
    }

    [AvaloniaFact]
    public void Long_update_message_wraps_inside_the_window()
    {
        var model = new AboutViewModel { HasUpdateMessage = true, UpdateStatusText = "Update failed: Downloaded installer failed SHA-256 verification (expected " + new string('a', 64) + ", got " + new string('b', 64) + ")." };
        var window = new Window { Width = 900, Height = 700, Content = new AboutView { DataContext = model } };
        window.Show();
        window.UpdateLayout();
        var text = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == model.UpdateStatusText);
        Assert.True(text.Bounds.Height > 30, "one line only");
        Assert.True(text.TranslatePoint(new Point(text.Bounds.Width, 0), window)!.Value.X < 900, "runs off the window");
        window.Close();
    }

    [Fact]
    public async Task Package_replaces_the_installed_copy_and_a_failed_one_leaves_it_alone()
    {
        if (!OperatingSystem.IsLinux()) return;
        var home = Directory.CreateDirectory(Path.Combine(_dir, "my home")).FullName;
        var installed = Path.Combine(home, ".local/share/switch-handover-generator");
        await UpdateService.InstallPackageAsync(Package("old"), home);
        File.WriteAllText(Path.Combine(installed, "left-over.txt"), "");
        await UpdateService.InstallPackageAsync(Package("new"), home);
        Assert.Equal("new", File.ReadAllText(Path.Combine(installed, "SwitchHandover.Desktop")));
        Assert.False(File.Exists(Path.Combine(installed, "left-over.txt")));

        var error = await Assert.ThrowsAsync<IOException>(() => UpdateService.InstallPackageAsync(Package("broken", "No space left on device"), home));
        Assert.Contains("No space left on device", error.Message);
        Assert.Equal("new", File.ReadAllText(Path.Combine(installed, "SwitchHandover.Desktop")));
        Assert.False(Directory.Exists(installed + ".new"));

        await Assert.ThrowsAsync<IOException>(() => UpdateService.InstallPackageAsync(Package("broken", failingSwap: true), home));
        Assert.Equal("new", File.ReadAllText(Path.Combine(installed, "SwitchHandover.Desktop")));
        await UpdateService.InstallPackageAsync(Package("newer"), home);
        Assert.Equal("newer", File.ReadAllText(Path.Combine(installed, "SwitchHandover.Desktop")));
    }
}
