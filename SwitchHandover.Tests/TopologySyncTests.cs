using System.IO.Compression;
using System.Xml.Linq;
using VisioCreator.Core.Graph;
using VisioCreator.Core.Layout;
using VisioCreator.Core.Models;
using VisioCreator.Export.DrawIo;
using VisioCreator.Export.OpenXml;

namespace SwitchHandover.Tests;

// Ported from Network Health Reporter NetHealth.Tests/TopologyEngineTests.cs after the 2026-12-11 topology sync.
public class TopologySyncTests
{
    [Theory]
    [InlineData("ACCESS_01", "ACCESS_01")]
    [InlineData("access_01.example.net", "ACCESS_01")]
    [InlineData("ACCESS_01(FOC1234)", "ACCESS_01")]
    public void CdpIdentity_keeps_hyphen_and_underscore_devices_distinct_through_visio_export(string neighbor, string expected)
    {
        var graph = new GraphEngine().BuildGraph(new[]
        {
            new Device { Hostname = "CORE", Role = "Core" },
            new Device { Hostname = "ACCESS-01", Role = "Access" },
            new Device { Hostname = "ACCESS_01", Role = "Access" }
        }, new[]
        {
            new Link { Source = "CORE", Destination = "ACCESS-01", SourceInterface = "Gi1/0/1", DestinationInterface = "Gi1/0/48" },
            new Link { Source = "CORE", Destination = neighbor, SourceInterface = "Gi1/0/2", DestinationInterface = "Gi1/0/48" }
        });
        Assert.Equal(3, graph.Nodes.Count);
        Assert.Contains(graph.Edges, e => e.Destination == expected);
        Assert.Equal(2, graph.Edges.Select(e => e.Destination).Distinct().Count());

        var layout = DiagramLayoutEngine.Build(
            graph.Nodes.Values.Select(n => new DiagramNode(n.Hostname, n.Role, null)),
            graph.Edges.Select((e, i) => new DiagramLink($"L{i}", e.Source, e.Destination, "Gi1/0/1", "Gi1/0/48", "Uplink")));
        Assert.Empty(layout.SkippedLinks);
        Assert.Equal(2, layout.Links.Count);

        string path = Path.Combine(Path.GetTempPath(), $"SHG_Identity_{Guid.NewGuid():N}.vsdx");
        try
        {
            new OpenXmlVisioExporter().Export(graph, layout, path);
            using var archive = ZipFile.OpenRead(path);
            using var stream = archive.GetEntry("visio/pages/page1.xml")!.Open();
            var page = XDocument.Load(stream);
            XNamespace ns = page.Root!.Name.Namespace;
            var connections = page.Descendants(ns + "Connect").ToList();
            Assert.Equal(4, connections.Count);
            var destinations = connections.Where(c => (string?)c.Attribute("FromCell") == "EndX")
                .Select(c => (string?)c.Attribute("ToSheet")).ToList();
            Assert.Equal(2, destinations.Distinct().Count());
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void Port_channel_numbers_belong_to_their_respective_ends()
    {
        var graph = new GraphEngine().BuildGraph([new Device { Hostname = "A" }, new Device { Hostname = "B" }],
            [new Link { Source = "A", Destination = "B", SourceInterface = "Po2", DestinationInterface = "Po7" }]);
        var edge = Assert.Single(graph.Edges);
        Assert.Equal("2", edge.SourcePortChannelId);
        Assert.Equal("7", edge.DestinationPortChannelId);
    }

    [Fact]
    public void Reverse_direction_phone_observations_keep_distinct_switch_ports()
    {
        var devices = new[] { new Device { Hostname = "SW" }, new Device { Hostname = "SEP001122334455", IsPhone = true } };
        var graph = new GraphEngine().BuildGraph(devices, new[]
        {
            new Link { Source = "SW", Destination = "SEP001122334455", SourceInterface = "Gi1/0/2", DestinationInterface = "Port 1" },
            new Link { Source = "SEP001122334455", Destination = "SW", SourceInterface = "Port 1", DestinationInterface = "Gi1/0/7" }
        });
        Assert.Equal(new[] { "GigabitEthernet1/0/2", "GigabitEthernet1/0/7" },
            graph.Edges.SelectMany(e => e.MemberLinks).Select(w => w.SourceInterface).OrderBy(p => p));
        Assert.All(graph.Edges.SelectMany(e => e.MemberLinks), w => Assert.Equal("Port 1", w.DestinationInterface));
    }

    [Fact]
    public void Ambiguous_cdp_prefix_stays_external_and_chassis_ids_never_become_nodes()
    {
        var graph = new GraphEngine().BuildGraph(new[]
        {
            new Device { Hostname = "CORE", Role = "Core" },
            new Device { Hostname = "ACCESS-01", Role = "Access" },
            new Device { Hostname = "ACCESS-02", Role = "Access" },
            new Device { Hostname = "0011.2233.4455" }
        }, new[]
        {
            new Link { Source = "CORE", Destination = "ACCESS-", SourceInterface = "Gi1/0/1", DestinationInterface = "Gi1/0/48" },
            new Link { Source = "CORE", Destination = "00:11:22:33:44:66", SourceInterface = "Gi1/0/9", DestinationInterface = "Gi0/1" }
        });
        Assert.Equal("ACCESS-", Assert.Single(graph.Edges).Destination);
        Assert.True(graph.Nodes["ACCESS-"].IsExternal);
        Assert.DoesNotContain("0011.2233.4455", graph.Nodes.Keys);
        Assert.Contains(graph.Warnings, w => w.Contains("chassis", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void DrawIo_collapses_port_channel_members_into_one_violet_connector_like_reporter()
    {
        var a = new Device { Hostname = "CORE", Role = "Core" };
        var b = new Device { Hostname = "ACCESS-01", Role = "Access" };
        a.PortChannels.Add(new PortChannel { Id = "1", MemberPorts = ["Gi1/0/1", "Gi1/0/2"] });
        b.PortChannels.Add(new PortChannel { Id = "5", MemberPorts = ["Gi1/0/47", "Gi1/0/48"] });
        var graph = new GraphEngine().BuildGraph([a, b],
        [
            new Link { Source = "CORE", Destination = "ACCESS-01", SourceInterface = "Gi1/0/1", DestinationInterface = "Gi1/0/47" },
            new Link { Source = "CORE", Destination = "ACCESS-01", SourceInterface = "Gi1/0/2", DestinationInterface = "Gi1/0/48" }
        ]);
        var edge = Assert.Single(graph.Edges);
        Assert.Equal(LinkType.PortChannel, edge.Type);

        var links = edge.MemberLinks.Select((w, i) => new DiagramLink($"L{i}", HostKey.Of(edge.Source), HostKey.Of(edge.Destination),
            PortKey.FormatShort(w.SourceInterface), PortKey.FormatShort(w.DestinationInterface), edge.Type.ToString(), edge.SourcePortChannelId)
        {
            BundleIndex = 0,
            SourceWire = w,
            AChannelLabel = PortKey.FormatChannel(edge.SourcePortChannelId),
            BChannelLabel = PortKey.FormatChannel(edge.DestinationPortChannelId)
        }).ToList();
        var layout = DiagramLayoutEngine.Build(graph.Nodes.Values.Select(n => new DiagramNode(HostKey.Of(n.Hostname), n.Role, null)), links);
        Assert.Equal(2, layout.Links.Count);

        string path = Path.Combine(Path.GetTempPath(), $"SHG_Bundle_{Guid.NewGuid():N}.drawio");
        try
        {
            new DrawIoExporter().Export(graph, layout.CreateSnapshot(), path, bundlePortChannels: true);
            var doc = XDocument.Load(path);
            var edges = doc.Descendants("mxCell").Where(c => (string?)c.Attribute("edge") == "1").ToList();
            var bundle = Assert.Single(edges);
            Assert.Contains("strokeColor=#8B5CF6", (string?)bundle.Attribute("style"));
            var userObject = Assert.Single(doc.Descendants("UserObject"));
            Assert.Equal("Po1", (string?)userObject.Attribute("vcSourceChannel"));
            Assert.Equal("Po5", (string?)userObject.Attribute("vcTargetChannel"));
            Assert.Contains(doc.Descendants("mxCell"), c => (string?)c.Attribute("value") == "Po1");

            new DrawIoExporter().Export(graph, layout.CreateSnapshot(), path, bundlePortChannels: false);
            var unbundled = XDocument.Load(path).Descendants("mxCell").Count(c => (string?)c.Attribute("edge") == "1");
            Assert.Equal(2, unbundled);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
