// VisioCreator.Core/Graph/GraphEngine.cs
using System;
using System.Collections.Generic;
using System.Linq;

using System.Text.RegularExpressions;
using VisioCreator.Core.Models;
namespace VisioCreator.Core.Graph;

public class TopologyGraph
{
    public Dictionary<string, Device> Nodes { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<LogicalLink> Edges { get; } = new();
    public List<string> Warnings { get; } = new();

    public void AddNode(Device device)
    {
        if (!string.IsNullOrWhiteSpace(device.Hostname))
            Nodes[device.Hostname] = device;
    }

    public void AddEdge(LogicalLink link)
    {
        Edges.Add(link);
    }
}

public partial class GraphEngine
{
    [GeneratedRegex(@"^(?:Port[-_ ]?channel|Po|PC)\s*(\d+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PoIdRegex();

    private sealed class PairLinkEntry
    {
        public required Link Link { get; init; }
        public required string SrcKey { get; init; }
        public required string DstKey { get; init; }
        public required string SrcPortNorm { get; set; }
        public required string DstPortNorm { get; set; }
    }

    public TopologyGraph BuildGraph(IEnumerable<Device> devices, IEnumerable<Link> rawLinks) =>
        BuildGraph(devices, rawLinks, CancellationToken.None);

    public TopologyGraph BuildGraph(IEnumerable<Device> devices, IEnumerable<Link> rawLinks, CancellationToken token)
    {
        var graph = new TopologyGraph();
        var normToHost = new Dictionary<string, string>(StringComparer.Ordinal);
        var hostNorms = new List<(string Host, string Norm)>();
        var knownHostKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void RegisterGraphNode(Device device)
        {
            graph.AddNode(device);
            if (!string.IsNullOrWhiteSpace(device.Hostname) && knownHostKeys.Add(device.Hostname))
            {
                var hNorm = NormalizeName(device.Hostname);
                normToHost.TryAdd(hNorm, device.Hostname);
                hostNorms.Add((device.Hostname, hNorm));
            }
        }

        bool IsPhoneEndpoint(string hostname) =>
            hostname.StartsWith("SEP", StringComparison.OrdinalIgnoreCase) ||
            (graph.Nodes.TryGetValue(hostname, out var node) && node.IsPhoneDevice);

        // Add nodes
        foreach (var d in devices)
        {
            token.ThrowIfCancellationRequested();
            if (HostKey.IsChassisMac(d.Hostname))
            {
                graph.Warnings.Add($"Device omitted: chassis MAC identifier {d.Hostname}.");
                continue;
            }
            RegisterGraphNode(d);
        }

        // Dedupe links A->B and B->A
        var linkPairs = new Dictionary<(string A, string B), List<PairLinkEntry>>();

        foreach (var link in rawLinks)
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(link.Source) || string.IsNullOrWhiteSpace(link.Destination)) { graph.Warnings.Add("Link omitted: missing endpoint hostname."); continue; }
            if (HostKey.IsChassisMac(link.Source) || HostKey.IsChassisMac(link.Destination)) { graph.Warnings.Add($"Link omitted: chassis MAC endpoint {link.Source} → {link.Destination}."); continue; }
            var srcNorm = ResolveNeighborName(link.Source, normToHost, hostNorms);
            var dstNorm = ResolveNeighborName(link.Destination, normToHost, hostNorms);

            // Invalid endpoints must not create phantom devices or reach dictionary indexing.
            if (string.IsNullOrWhiteSpace(srcNorm) || string.IsNullOrWhiteSpace(dstNorm) ||
                srcNorm.Equals("N/A", StringComparison.OrdinalIgnoreCase) || dstNorm.Equals("N/A", StringComparison.OrdinalIgnoreCase) ||
                HostKey.Same(srcNorm, dstNorm)) { graph.Warnings.Add($"Link omitted: invalid/self endpoints {link.Source} → {link.Destination}."); continue; }

            // If the neighbor is unresolved, create an external node for it
            if (!graph.Nodes.ContainsKey(srcNorm) && !srcNorm.Equals("N/A", StringComparison.OrdinalIgnoreCase))
            {
                var extNode = new Device { Hostname = srcNorm, Role = "External", IsExternal = true, Tier = 5 };
                RegisterGraphNode(extNode);
            }
            if (!graph.Nodes.ContainsKey(dstNorm) && !dstNorm.Equals("N/A", StringComparison.OrdinalIgnoreCase))
            {
                var extNode = new Device { Hostname = dstNorm, Role = "External", IsExternal = true, Tier = 5 };
                RegisterGraphNode(extNode);
            }

            // Keep the two identities separate (a tuple, not a joined string) because
            // underscores and dashes can both appear in real hostnames.
            var srcKey = HostKey.Of(srcNorm);
            var dstKey = HostKey.Of(dstNorm);
            var pairId = string.CompareOrdinal(srcKey, dstKey) < 0
                ? (srcKey, dstKey)
                : (dstKey, srcKey);

            if (!linkPairs.TryGetValue(pairId, out var pairEntries))
                linkPairs[pairId] = pairEntries = new List<PairLinkEntry>();

            var linkSrcPortNorm = PortKey.Normalize(link.SourceInterface);
            var linkDstPortNorm = PortKey.Normalize(link.DestinationInterface);

            // Before adding, check if it's an exact physical duplicate (e.g. from both sides of CDP)
            bool isDuplicate = false;
            bool sourceIsPhone = IsPhoneEndpoint(srcNorm);
            bool destinationIsPhone = IsPhoneEndpoint(dstNorm);
            foreach (var entry in pairEntries)
            {
                var existing = entry.Link;
                bool sameDir = srcKey.Length > 0 && entry.SrcKey == srcKey && entry.DstKey == dstKey &&
                               PortKey.SameNormalized(entry.SrcPortNorm, linkSrcPortNorm) &&
                               PortKey.SameNormalized(entry.DstPortNorm, linkDstPortNorm);

                bool revDir = !sameDir && srcKey.Length > 0 && entry.SrcKey == dstKey && entry.DstKey == srcKey &&
                              PortKey.SameNormalized(entry.SrcPortNorm, linkDstPortNorm) &&
                              PortKey.SameNormalized(entry.DstPortNorm, linkSrcPortNorm);

                if (sameDir || revDir)
                {
                    isDuplicate = true;
                    // Prefer "Port 1" over "1"
                    if (sameDir && existing.DestinationInterface == "1" && PortKey.SameNormalized(linkDstPortNorm, "Port 1"))
                    {
                        existing.DestinationInterface = "Port 1";
                        entry.DstPortNorm = "Port 1";
                    }
                    else if (revDir && existing.SourceInterface == "1" && PortKey.SameNormalized(linkDstPortNorm, "Port 1"))
                    {
                        existing.SourceInterface = "Port 1";
                        entry.SrcPortNorm = "Port 1";
                    }
                    break;
                }

                // IP Phone / leaf endpoint deduplication (switch <-> phone only):
                // one switch port feeds one phone, so CDP table, CDP detail and LLDP reports of the
                // same switch port collapse into one wire. Different switch ports, or different
                // known phone ports, stay separate.
                if (sourceIsPhone != destinationIsPhone)
                {
                    var switchKey = sourceIsPhone ? dstKey : srcKey;
                    var switchPort = sourceIsPhone ? linkDstPortNorm : linkSrcPortNorm;
                    bool existingStartsAtSwitch = entry.SrcKey == switchKey;
                    var existingSwitchPort = existingStartsAtSwitch ? entry.SrcPortNorm : entry.DstPortNorm;
                    if (!PortKey.SameNormalized(existingSwitchPort, switchPort)) continue;

                    var phonePort = sourceIsPhone ? linkSrcPortNorm : linkDstPortNorm;
                    var existingPhonePort = existingStartsAtSwitch ? entry.DstPortNorm : entry.SrcPortNorm;
                    if (phonePort.Length > 0 && existingPhonePort.Length > 0 && !PortKey.SameNormalized(existingPhonePort, phonePort)) continue;

                    // Fill a missing phone port, and prefer the canonical "Port 1" over a bare "1".
                    if (existingPhonePort.Length == 0 || (existingPhonePort == "1" && phonePort == "Port 1"))
                    {
                        if (existingStartsAtSwitch) { existing.DestinationInterface = phonePort; entry.DstPortNorm = phonePort; }
                        else { existing.SourceInterface = phonePort; entry.SrcPortNorm = phonePort; }
                    }
                    isDuplicate = true;
                    break;
                }
            }

            if (!isDuplicate)
            {
                // Work on a copy: the caller's records stay as captured.
                var wire = link with
                {
                    Source = srcNorm,
                    Destination = dstNorm,
                    SourceInterface = linkSrcPortNorm,
                    DestinationInterface = linkDstPortNorm
                };

                // Ensure IP Phone endpoint interface is canonical "Port 1"
                if (dstNorm.StartsWith("SEP", StringComparison.OrdinalIgnoreCase) &&
                    (wire.DestinationInterface == "1" || wire.DestinationInterface.StartsWith("P1", StringComparison.OrdinalIgnoreCase)))
                {
                    wire.DestinationInterface = "Port 1";
                }
                if (srcNorm.StartsWith("SEP", StringComparison.OrdinalIgnoreCase) &&
                    (wire.SourceInterface == "1" || wire.SourceInterface.StartsWith("P1", StringComparison.OrdinalIgnoreCase)))
                {
                    wire.SourceInterface = "Port 1";
                }

                pairEntries.Add(new PairLinkEntry
                {
                    Link = wire,
                    SrcKey = srcKey,
                    DstKey = dstKey,
                    SrcPortNorm = wire.SourceInterface,
                    DstPortNorm = wire.DestinationInterface
                });
            }
        }

        // Now build LogicalLinks from the deduped physical wires
        foreach (var kvp in linkPairs)
        {
            token.ThrowIfCancellationRequested();
            var entries = kvp.Value;
            var wires = entries.Select(e => e.Link).ToList();
            var src = wires[0].Source;
            var dst = wires[0].Destination;
            // Logical edges have one direction. Orient every member before assigning ports to its ends.
            for (int i = 1; i < wires.Count; i++)
            {
                var member = wires[i];
                if (HostKey.Same(member.Source, dst))
                    wires[i] = member with { Source = src, Destination = dst,
                        SourceInterface = member.DestinationInterface, DestinationInterface = member.SourceInterface };
            }

            var srcDevice = graph.Nodes[src];
            var dstDevice = graph.Nodes[dst];

            var logicalLinks = MergeIntoLogicalLinks(srcDevice, dstDevice, wires);
            foreach (var ll in logicalLinks)
            {
                // Classify Link Type
                ll.Type = DetermineLinkType(srcDevice, dstDevice, ll);
                graph.AddEdge(ll);
            }
        }

        return graph;
    }

    private string ResolveNeighborName(string name, Dictionary<string, string> normToHost, List<(string Host, string Norm)> hostNorms)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "Unknown";

        var nameNorm = NormalizeName(name);

        // Exact match O(1)
        if (normToHost.TryGetValue(nameNorm, out var exact))
            return exact;

        // Truncated match (CDP often truncates long hostnames to ~20 chars)
        string? singleMatch = null;
        int matchCount = 0;
        foreach (var (host, hNorm) in hostNorms)
        {
            if (hNorm.StartsWith(nameNorm, StringComparison.OrdinalIgnoreCase) ||
                nameNorm.StartsWith(hNorm, StringComparison.OrdinalIgnoreCase))
            {
                singleMatch = host;
                if (++matchCount > 1)
                    return name; // Ambiguous abbreviated names must remain unresolved
            }
        }

        if (matchCount == 1 && singleMatch != null)
            return singleMatch;

        return name;
    }

    // Keep significant punctuation: SW-01 and SW_01 can be distinct devices.
    // HostKey shares the CDP serial suffix and FQDN handling with the reconciler and exporters.
    private static string NormalizeName(string name) => HostKey.Of(name);

    private List<LogicalLink> MergeIntoLogicalLinks(Device srcDevice, Device dstDevice, List<Link> physicalWires)
    {
        var wires = physicalWires.Select(wire =>
        {
            bool forward = HostKey.Same(wire.Source, srcDevice.Hostname);
            var sourcePort = forward ? wire.SourceInterface : wire.DestinationInterface;
            var destinationPort = forward ? wire.DestinationInterface : wire.SourceInterface;
            return (Wire: wire, Source: FindChannel(srcDevice, sourcePort),
                Destination: FindChannel(dstDevice, destinationPort));
        });

        // Only group wires that share endpoint-specific channel evidence. A typed
        // port-channel link without an ID stays separate from other unknown links.
        var result = new List<LogicalLink>();
        foreach (var group in wires.GroupBy(w => (PortKey.FormatChannel(w.Source.Id), PortKey.FormatChannel(w.Destination.Id))))
        {
            var (_, source, destination) = group.First();
            var memberGroups = group.Key == ("", "")
                ? group.Select(w => new[] { w.Wire }.ToList())
                : new[] { group.Select(w => w.Wire).ToList() };

            foreach (var members in memberGroups)
            {
                result.Add(new LogicalLink
                {
                    Source = srcDevice.Hostname,
                    Destination = dstDevice.Hostname,
                    SourcePortChannelId = source.Id,
                    DestinationPortChannelId = destination.Id,
                    Mode = source.Mode ?? destination.Mode,
                    MemberLinks = members,
                    IsFiber = members.Any(w => w.IsFiber),
                    MediaType = members.FirstOrDefault(w => !string.IsNullOrEmpty(w.MediaType))?.MediaType
                });
            }
        }
        return result;
    }

    private static (string? Id, string? Mode) FindChannel(Device device, string port)
    {
        if (device.PortChannels.Count > 0)
        {
            var portNorm = PortKey.Normalize(port);
            var configured = device.PortChannels.FirstOrDefault(channel =>
                !string.IsNullOrWhiteSpace(channel.Id) && channel.MemberPorts.Any(member => PortKey.SameNormalized(PortKey.Normalize(member), portNorm)));
            if (configured is not null)
                return (configured.Id, configured.Mode);
        }
        return (ExtractPoId(port), null);
    }

    public static string? ExtractPoId(string? iface)
    {
        if (string.IsNullOrWhiteSpace(iface)) return null;
        var match = PoIdRegex().Match(iface.Trim());
        return match.Success ? match.Groups[1].Value : null;
    }

    // Controllers share the AIR- model prefix with access points; their links are uplinks.
    private static bool IsAccessPoint(Device d) =>
        d.Role is "AP" or "Campus AP" or "Access Point" || (d.IsApDevice && !d.IsWlcDevice);

    private LinkType DetermineLinkType(Device a, Device b, LogicalLink link)
    {
        if (IsAccessPoint(a) || IsAccessPoint(b))
        {
            link.IsFiber = false;
            return LinkType.AP;
        }
        if (a.Role == "Printer" || b.Role == "Printer")
        {
            link.IsFiber = false;
            return LinkType.Printer;
        }
        if (a.Role is "IP Phones" or "Phone" or "IP Phone" || b.Role is "IP Phones" or "Phone" or "IP Phone" || a.StencilKey == "ip_phone" || b.StencilKey == "ip_phone")
        {
            link.IsFiber = false;
            return LinkType.Phone;
        }
        if (link.SourcePortChannelId != null || link.DestinationPortChannelId != null ||
            link.MemberLinks.Any(w => w.LinkType == LinkType.PortChannel))
            return LinkType.PortChannel;
        if (a.Role == "Access" && b.Role == "External")
            return LinkType.Access;

        return LinkType.Uplink;
    }

    public IEnumerable<Device> GetDevicesByRole(TopologyGraph graph, string role)
    {
        return graph.Nodes.Values.Where(d => d.Role.Equals(role, StringComparison.OrdinalIgnoreCase));
    }

    public IEnumerable<Device> GetOrphanDevices(TopologyGraph graph)
    {
        var connected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var edge in graph.Edges)
        {
            connected.Add(edge.Source);
            connected.Add(edge.Destination);
        }

        return graph.Nodes.Values.Where(d => !connected.Contains(d.Hostname));
    }
}
