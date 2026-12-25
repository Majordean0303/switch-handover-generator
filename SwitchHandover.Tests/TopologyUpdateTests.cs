using System.Text;
using System.Xml.Linq;
using SwitchHandover.Core.Services;
using VisioCreator.Core.Graph;
using VisioCreator.Core.Models;
using VisioCreator.Core.Parsing;
using VisioCreator.Core.Reconciliation;

namespace SwitchHandover.Tests;

/// <summary>What the 2.3.0 topology update brought over from Visio Creator 1.1.0.</summary>
public class TopologyUpdateTests
{
    const string Capture = """
        LAB-SW-01#show running-config
        hostname LAB-SW-01
        interface Vlan99
         ip address 192.0.2.10 255.255.255.0
        LAB-SW-01#show interfaces status
        Port      Name               Status       Vlan       Duplex  Speed Type
        Te1/1/1   Uplink             connected    trunk        full    10G SFP-10GBase-SR
        LAB-SW-01#show cdp neighbors detail
        -------------------------
        Device ID: LAB-CORE-01(FOC0000TEST)
        Entry address(es):
          IP address: 192.0.2.1
        Platform: cisco C9500-48Y4C,  Capabilities: Router Switch IGMP
        Interface: TenGigabitEthernet1/1/1,  Port ID (outgoing port): TenGigabitEthernet1/0/1
        Holdtime : 150 sec
        """;

    static HandoverAnalysis Analyze(byte[] content)
    {
        var folder = Directory.CreateTempSubdirectory("shg-topology-");
        try
        {
            var file = Path.Combine(folder.FullName, "capture.txt");
            File.WriteAllBytes(file, content);
            return HandoverAnalysis.FromFiles([file], new AnalysisOptions("Lab"));
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void Utf16_captures_without_a_byte_order_mark_are_read()
    {
        var plain = Analyze(Encoding.UTF8.GetBytes(Capture));
        Assert.Equal("LAB-SW-01", Assert.Single(plain.Switches).Hostname);
        Assert.Contains(plain.Graph.Nodes.Values, d => d.Hostname == "LAB-CORE-01");
        foreach (var encoding in new Encoding[] { new UnicodeEncoding(false, false), new UnicodeEncoding(true, false), new UnicodeEncoding(false, true) })
        {
            var read = Analyze([.. encoding.GetPreamble(), .. encoding.GetBytes(Capture)]);
            Assert.Equal("LAB-SW-01", Assert.Single(read.Switches).Hostname);
            Assert.Equal(plain.Graph.Nodes.Keys.Order(), read.Graph.Nodes.Keys.Order());
        }
    }

    [Fact]
    public void Terminal_leftovers_do_not_reach_the_drawing()
    {
        var noisy = Capture.Replace("LAB-SW-01#show cdp", "\u0007--More-- \b\b\b\b\b\b\b\b\b         \b\b\b\b\b\b\b\b\bLAB-SW-01#show cdp")
            .Replace("hostname LAB-SW-01", "hostname LAB-SX\bW-01");
        var read = Analyze(Encoding.UTF8.GetBytes(noisy));
        Assert.Equal("LAB-SW-01", Assert.Single(read.Switches).Hostname);
        Assert.Contains(read.Graph.Nodes.Values, d => d.Hostname == "LAB-CORE-01");
    }

    [Fact]
    public void Drawio_file_stays_valid_when_a_name_holds_a_control_character()
    {
        var analysis = Analyze(Encoding.UTF8.GetBytes(Capture));
        analysis.Graph.Nodes["LAB-SW-01"].Model = "C9300\u0007-48P\u001b & <x>";
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".drawio");
        try
        {
            analysis.ExportDrawIo(path);
            var xml = XDocument.Load(path);
            Assert.Contains(xml.Descendants("mxCell"), c => (string?)c.Attribute("vcModel") == "C9300-48P & <x>");
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Different_channels_between_two_switches_stay_separate_cables()
    {
        Device a = new() { Hostname = "A" }, b = new() { Hostname = "B" };
        a.PortChannels.Add(new() { Id = "1", MemberPorts = ["Gi1/0/1", "Gi1/0/2", "Gi1/0/3"] });
        b.PortChannels.Add(new() { Id = "5", MemberPorts = ["Gi1/0/1", "Gi1/0/2"] });
        b.PortChannels.Add(new() { Id = "6", MemberPorts = ["Gi1/0/3"] });
        var input = Enumerable.Range(1, 3).Select(i => new Link { Source = "A", Destination = "B", SourceInterface = $"Gi1/0/{i}", DestinationInterface = $"Gi1/0/{i}" }).ToArray();
        var edges = new GraphEngine().BuildGraph([a, b], input).Edges;
        Assert.Equal(["5:2", "6:1"], edges.Select(e => $"{e.DestinationPortChannelId}:{e.MemberLinks.Count}").Order());
        // The captured records are left as they were.
        Assert.All(input, l => Assert.StartsWith("Gi", l.SourceInterface));
    }

    [Fact]
    public void A_wireless_controller_is_not_linked_like_an_access_point()
    {
        var graph = new GraphEngine().BuildGraph(
            [new Device { Hostname = "CORE", Role = "Core" }, new Device { Hostname = "WLC-01", Role = "WLC", Model = "AIR-CT5520-K9" }, new Device { Hostname = "ROOF", Model = "AIR-AP1562I" }],
            [new Link { Source = "CORE", Destination = "WLC-01", SourceInterface = "Te1/0/1" }, new Link { Source = "CORE", Destination = "ROOF", SourceInterface = "Te1/0/2" }]);
        Assert.Equal(LinkType.Uplink, graph.Edges.Single(e => e.Destination == "WLC-01").Type);
        Assert.Equal(LinkType.AP, graph.Edges.Single(e => e.Destination == "ROOF").Type);
    }

    [Theory]
    [InlineData("LAB-CORE-01", "AIR-CT5520-K9", LinkType.Uplink)]
    [InlineData("WLC-01", "AIR-CT5520-K9", LinkType.Uplink)]
    [InlineData("LAB-WIFI", "AIR-WLC4402-25-K9", LinkType.Uplink)]
    [InlineData("LAB-WIFI", "C9800-L-F-K9", LinkType.Uplink)]
    [InlineData("LAB-ROOF", "AIR-AP1562I-D-K9", LinkType.AP)]
    [InlineData("LAB-ROOF", "AIR-CAP3702I-A-K9", LinkType.AP)]
    public void Controller_and_access_point_in_a_capture_get_their_own_cable(string name, string platform, LinkType cable)
    {
        var read = Analyze(Encoding.UTF8.GetBytes(Capture.Replace("LAB-CORE-01", name).Replace("C9500-48Y4C", platform).Replace("Router Switch IGMP", "Host")));
        Assert.Equal(cable, Assert.Single(read.Graph.Edges).Type);
        Assert.Equal(cable == LinkType.AP, read.Graph.Nodes.Values.Single(d => d.Hostname == name).Role == "AP");
        Assert.Equal(cable == LinkType.AP, Assert.Single(read.Layout.Links).Kind is "AP" or "Campus AP");
    }

    [Fact]
    public void Drawio_uses_the_new_cable_colours_and_a_wider_card_for_a_long_name()
    {
        string Export(string capture, out double width)
        {
            var read = Analyze(Encoding.UTF8.GetBytes(capture));
            width = read.Layout.Nodes.Values.Max(n => n.W);
            var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".drawio");
            try { read.ExportDrawIo(path); return File.ReadAllText(path); }
            finally { File.Delete(path); }
        }
        Assert.Contains("#D97706", Export(Capture, out var normal));
        Assert.Contains("#334155", Export(Capture.Replace("10G SFP-10GBase-SR", "1000 10/100/1000BaseTX").Replace("TenGig", "Gig").Replace("Te1/1/1", "Gi1/1/1"), out _));
        Export(Capture.Replace("LAB-CORE-01", "LAB-CORE-01-WITH-A-VERY-LONG-NAME-FOR-A-CARD"), out var wide);
        Assert.True(wide > normal);
    }

    [Theory]
    [InlineData("APACC3.E551.8FA0", "APACC3.E551.8FA0")]
    [InlineData("APACC3.E551.8FA0.lab.example", "APACC3.E551.8FA0")]
    [InlineData("AP-ROOF.lab.example", "AP-ROOF")]
    [InlineData("sw1.example.co.uk", "SW1")]
    public void Factory_access_point_names_keep_their_dots(string name, string key) => Assert.Equal(key, HostKey.Of(name));

    [Fact]
    public void Ports_of_other_makers_and_serial_suffixes_are_read_as_written()
    {
        var backup = new ConfigParser().ParseText(Capture.Replace("TenGigabitEthernet1/0/1", "ge-0/0/1"), "lab");
        var neighbor = Assert.Single(backup.Neighbors);
        Assert.Equal("LAB-CORE-01", neighbor.RemoteHostname);
        Assert.Equal("ge-0/0/1", neighbor.RemotePort);
    }

    [Fact]
    public void Two_switches_with_one_name_are_kept_apart_and_reported()
    {
        var result = new DataReconciler().Reconcile([], [], [
            new ParsedBackup { Hostname = "LAB-SW", ManagementIp = "192.0.2.10", SerialNumber = "TEST0001" },
            new ParsedBackup { Hostname = "LAB-SW", ManagementIp = "198.51.100.10", SerialNumber = "TEST0002" }], default);
        Assert.Equal(2, result.Devices.Select(d => d.Hostname).Distinct().Count());
        Assert.Contains(result.Errors, e => e.Category == "Duplicate hostname");
    }

    [Theory]
    [InlineData("MNGR-SW1", "")]
    [InlineData("BLR-SW1", "Bangalore")]
    public void A_site_is_only_guessed_from_a_whole_code(string host, string site) => Assert.Equal(site, SiteHints.GuessSite(host));
}
