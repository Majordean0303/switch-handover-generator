using System.IO.Compression;
using SwitchHandover.Core.Services;
using VisioCreator.Export.Configuration;
using VisioCreator.Export.OpenXml;

namespace SwitchHandover.Tests;

public class HalvoniaParityTests
{
    private static string Fixture => Path.Combine(AppContext.BaseDirectory, "Fixtures", "access.txt");

    [Fact]
    public void SecretRedactor_redacts_cisco_secrets_communities_keys_and_pem_blocks()
    {
        var raw = """
            enable secret 5 $1$abcd$xyz123456
            username admin secret 9 $9$abcdef$ghijk
            username noc password 7 0822455D0A16
            snmp-server community MyProdCommunity RO
            tacacs-server key 7 121A0C041104
            crypto isakmp key SuperSecretPsk address 10.0.0.1
            -----BEGIN PRIVATE KEY-----
            MIIEvQIBADANBgkqhkiG9w0BAQEFAASC
            -----END PRIVATE KEY-----
            """;

        var redacted = SecretRedactor.Redact(raw);
        Assert.DoesNotContain("$1$abcd$xyz123456", redacted);
        Assert.DoesNotContain("$9$abcdef$ghijk", redacted);
        Assert.DoesNotContain("0822455D0A16", redacted);
        Assert.DoesNotContain("MyProdCommunity", redacted);
        Assert.DoesNotContain("SuperSecretPsk", redacted);
        Assert.DoesNotContain("MIIEvQIBADANBgkqhkiG9w0BAQEFAASC", redacted);
        Assert.Contains("[REDACTED", redacted);
    }

    [Theory]
    [InlineData("10.10.20.5", true)]
    [InlineData("192.168.1.254", true)]
    [InlineData("0.0.0.0", false)]
    [InlineData("127.0.0.1", false)]
    [InlineData("169.254.10.2", false)]
    [InlineData("224.0.0.5", false)]
    [InlineData("fe80::1", false)]
    [InlineData("not-an-ip", false)]
    public void BoundedLiveCapture_validates_discovery_addresses(string address, bool expected)
    {
        Assert.Equal(expected, BoundedLiveCapture.IsUsableDiscoveryAddress(address));
    }

    [Fact]
    public void BoundedLiveCapture_parses_cdp_and_lldp_and_excludes_phones()
    {
        var captureText = """
            -------------------------
            Device ID: SW-DIST-01
            Entry address(es):
              IP address: 10.20.1.2
            Platform: cisco WS-C3850-48P,  Capabilities: Switch IGMP
            -------------------------
            Device ID: SEP001122334455
            Entry address(es):
              IP address: 10.20.50.101
            Platform: Cisco IP Phone 8841,  Capabilities: Host Phone Two-Port Mac Relay
            ------------------------------------------------
            System Name: AP-FL2-01
            System Description: Cisco Access Point CW9166I-ROW
            Management Addresses:
                IP: 10.20.30.15
            Capabilities: Bridge, WLAN Access Point
            ------------------------------------------------
            System Name: Yealink-Desk-02
            System Description: Yealink SIP-T46S IP Phone
            Management Addresses:
                IP: 10.20.50.102
            ------------------------------------------------
            System Name: LOOPBACK-IGNORE
            Management Addresses:
                IP: 127.0.0.1
            """;

        var peers = BoundedLiveCapture.ParsePeers(captureText).ToList();
        Assert.Contains(("10.20.1.2", false), peers);
        Assert.Contains(("10.20.30.15", true), peers);
        Assert.DoesNotContain(peers, p => p.Ip == "10.20.50.101");
        Assert.DoesNotContain(peers, p => p.Ip == "10.20.50.102");
        Assert.DoesNotContain(peers, p => p.Ip == "127.0.0.1");
    }

    [Fact]
    public void OpenXmlVisioExporter_writes_valid_vsdx_with_facenames_and_character_sections()
    {
        var analysis = HandoverAnalysis.FromFiles([Fixture], new("Lab"));
        var vsdxPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".vsdx");
        try
        {
            new OpenXmlVisioExporter().Export(
                analysis.Graph,
                analysis.Layout.CreateSnapshot(),
                vsdxPath,
                new VisioExportOptions { PagePerSite = false, CanvasCardStyle = true });

            Assert.True(File.Exists(vsdxPath));
            using var zip = ZipFile.OpenRead(vsdxPath);

            var docEntry = zip.GetEntry("visio/document.xml");
            Assert.NotNull(docEntry);
            using var docReader = new StreamReader(docEntry!.Open());
            var docXml = docReader.ReadToEnd();
            Assert.Contains("<FaceNames>", docXml);
            Assert.Contains("Calibri", docXml);

            var pageEntry = zip.GetEntry("visio/pages/page1.xml");
            Assert.NotNull(pageEntry);
            using var pageReader = new StreamReader(pageEntry!.Open());
            var pageXml = pageReader.ReadToEnd();
            Assert.Contains("<Section N='Character'>", pageXml);
            Assert.Contains("ACCESS-01", pageXml);
        }
        finally
        {
            if (File.Exists(vsdxPath))
                File.Delete(vsdxPath);
        }
    }

    [Fact]
    public void NeighborDiscovery_uses_lldp_enabled_capabilities_like_bulk_backup()
    {
        var lldp = """
            ------------------------------------------------
            Local Intf: Gi1/0/48
            Chassis id: 00aa.bb11.2233
            Port id: Te1/1/1
            System Name: CORE-01.corp.local
            System Description:
            Cisco IOS Software [Cupertino], Catalyst L3 Switch Software (CAT9K_IOSXE)
            System Capabilities: B,R
            Enabled Capabilities: B,R
            Management Addresses:
                IP: 10.0.0.1
            ------------------------------------------------
            Local Intf: Gi1/0/12
            Chassis id: 0050.5611.2233
            Port id: eth0
            System Name: build-server
            System Description: Linux 6.1 x86_64
            System Capabilities: B,R,S
            Enabled Capabilities: S
            Management Addresses:
                IP: 10.0.5.20
            """;

        var neighbors = NeighborDiscovery.ParseLldpDetail(lldp);
        Assert.Equal(2, neighbors.Count);
        var core = Assert.Single(neighbors, n => n.DeviceName.StartsWith("CORE-01"));
        Assert.True(core.IsNetworkDevice);
        Assert.False(core.IsAp);
        Assert.Equal("Gi1/0/48", core.LocalPort);
        var server = Assert.Single(neighbors, n => n.DeviceName == "build-server");
        Assert.True(server.IsEndpoint);

        var peers = BoundedLiveCapture.ParsePeers("", lldp).ToList();
        Assert.Equal([("10.0.0.1", false)], peers);
    }

    [Fact]
    public void NeighborDiscovery_merges_cdp_and_lldp_observations_of_the_same_switch()
    {
        var cdp = """
            -------------------------
            Device ID: CORE-01(FOC1234X0AB)
            Entry address(es):
              IP address: 10.0.0.1
            Platform: cisco C9500-24Y4C,  Capabilities: Router Switch IGMP
            Interface: GigabitEthernet1/0/48,  Port ID (outgoing port): TenGigabitEthernet1/1/1
            """;
        var lldp = """
            Local Intf: Gi1/0/48
            Chassis id: 00aa.bb11.2233
            Port id: Te1/1/1
            System Name: CORE-01
            Enabled Capabilities: B,R
            Management Addresses:
                IP: 10.0.0.1
            """;
        var merged = NeighborDiscovery.Parse(cdp, lldp);
        var core = Assert.Single(merged);
        Assert.Equal("10.0.0.1", core.IpAddress);
        Assert.True(core.IsNetworkDevice);
    }

    [Theory]
    [InlineData("configure terminal", true)]
    [InlineData("conf t", true)]
    [InlineData("write memory", true)]
    [InlineData("copy running-config startup-config", true)]
    [InlineData("reload", true)]
    [InlineData("clear counters", true)]
    [InlineData("config paging disable", false)]
    [InlineData("show running-config", false)]
    [InlineData("terminal length 0", false)]
    public void ReadOnlyCommandPolicy_matches_bulk_backup_guard(string command, bool blocked) =>
        Assert.Equal(blocked, ReadOnlyCommandPolicy.IsConfigurationPushCommand(command));

    [Fact]
    public void SecretRedactor_covers_generic_keys_but_keeps_prose_readable()
    {
        var raw = """
            radius server ISE
             key 7 0822455D0A16
            wpa-psk ascii 0 HomeWifiPass
            snmp-server user ops grp v3 auth sha AuthPass123 priv aes 128 PrivPass456
            api-key=abc123token
            Vault password incorrect for preset Core
            """;
        var redacted = SecretRedactor.Redact(raw);
        Assert.DoesNotContain("0822455D0A16", redacted);
        Assert.DoesNotContain("HomeWifiPass", redacted);
        Assert.DoesNotContain("AuthPass123", redacted);
        Assert.DoesNotContain("PrivPass456", redacted);
        Assert.DoesNotContain("abc123token", redacted);
        Assert.Contains("Vault password incorrect for preset Core", redacted);
    }
}
