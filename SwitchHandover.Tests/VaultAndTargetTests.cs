using SwitchHandover.Core.Services;

namespace SwitchHandover.Tests;

public class VaultAndTargetTests
{
    [Fact]
    public void IpTargetParser_expands_cidr_and_ranges_and_skips_comments()
    {
        var input = """
            # core switches
            10.10.1.1
            192.168.1.10-12
            10.20.30.0/30
            """;
        var targets = IpTargetParser.ExpandTargets(input);
        Assert.Equal(["10.10.1.1", "192.168.1.10", "192.168.1.11", "192.168.1.12", "10.20.30.1", "10.20.30.2"], targets);
    }

    [Fact]
    public void CredentialVault_roundtrips_and_resets_cleanly()
    {
        var dir = Path.Combine(Path.GetTempPath(), "shg_vault_" + Guid.NewGuid().ToString("N"));
        try
        {
            using var vault = new CredentialVault(dir);
            Assert.False(vault.Exists);
            vault.Create("MasterPassword!2026");
            vault.SaveCredential("Campus Core", "netadmin", "s3cr3tPass!", "en4ble!");
            vault.Lock();
            Assert.Empty(vault.LoadAllCredentials());

            vault.Unlock("MasterPassword!2026");
            var creds = vault.LoadAllCredentials();
            var profile = Assert.Single(creds);
            Assert.Equal("Campus Core", profile.Name);
            Assert.Equal("netadmin", profile.Username);
            Assert.Equal("s3cr3tPass!", profile.Password);
            Assert.Equal("en4ble!", profile.Secret);

            vault.ResetVault();
            Assert.False(vault.Exists);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }
}
