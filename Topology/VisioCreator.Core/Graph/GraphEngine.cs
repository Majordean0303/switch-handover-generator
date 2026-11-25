// NetHealth.Core/Topology/GraphEngine.cs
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

        // Add nodes
        foreach (var d in devices)
        {
            token.ThrowIfCancellationRequested();
            RegisterGraphNode(d);
        }

        // Dedupe links A->B and B->A
        var linkPairs = new Dictionary<(string A, string B), List<PairLinkEntry>>();

        foreach (var link in rawLinks)
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(link.Source) || string.IsNullOrWhiteSpace(link.Destination)) { graph.Warnings.Add("Link omitted: missing endpoint hostname."); continue; }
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

            // Normalize pair key
            var srcUpper = srcNorm.ToUpperInvariant();
            var dstUpper = dstNorm.ToUpperInvariant();
            var pairId = string.CompareOrdinal(srcUpper, dstUpper) < 0
                ? (srcUpper, dstUpper)
                : (dstUpper, srcUpper);

            if (!linkPairs.TryGetValue(pairId, out var pairEntries))
                linkPairs[pairId] = pairEntries = new List<PairLinkEntry>();

            var srcKey = HostKey.Of(srcNorm);
            var dstKey = HostKey.Of(dstNorm);
            var linkSrcPortNorm = PortKey.Normalize(link.SourceInterface);
            var linkDstPortNorm = PortKey.Normalize(link.DestinationInterface);

            // Before adding, check if it's an exact physical duplicate (e.g. from both sides of CDP)
            bool isDuplicate = false;
            bool? isPhoneLink = null;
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

                // IP Phone / leaf endpoint deduplication:
                // If one of the endpoints is an IP phone, only a single physical link can exist from that switch port.
                isPhoneLink ??= srcNorm.StartsWith("SEP", StringComparison.OrdinalIgnoreCase) ||
                                dstNorm.StartsWith("SEP", StringComparison.OrdinalIgnoreCase) ||
                                (graph.Nodes.TryGetValue(srcNorm, out var sn) && sn.IsPhoneDevice) ||
                                (graph.Nodes.TryGetValue(dstNorm, out var dn) && dn.IsPhoneDevice);
                if (isPhoneLink.Value)
                {
                    bool sameSwitchPort = (srcKey.Length > 0 && entry.SrcKey == srcKey && PortKey.SameNormalized(entry.SrcPortNorm, linkSrcPortNorm)) ||
                                          (dstKey.Length > 0 && entry.DstKey == dstKey && PortKey.SameNormalized(entry.DstPortNorm, linkDstPortNorm)) ||
                                          (dstKey.Length > 0 && entry.SrcKey == dstKey && PortKey.SameNormalized(entry.SrcPortNorm, linkDstPortNorm)) ||
                                          (srcKey.Length > 0 && entry.DstKey == srcKey && PortKey.SameNormalized(entry.DstPortNorm, linkSrcPortNorm));
                    if (sameSwitchPort)
                    {
                        isDuplicate = true;
                        if (existing.DestinationInterface == "1" || PortKey.SameNormalized(linkDstPortNorm, "Port 1"))
                        {
                            existing.DestinationInterface = "Port 1";
                            entry.DstPortNorm = "Port 1";
                        }
                        if (existing.SourceInterface == "1" || PortKey.SameNormalized(linkSrcPortNorm, "Port 1"))
                        {
                            existing.SourceInterface = "Port 1";
                            entry.SrcPortNorm = "Port 1";
                        }
                        break;
                    }
                }
            }

            if (!isDuplicate)
            {
                // Assign correct names and normalized interfaces
                link.Source = srcNorm;
                link.Destination = dstNorm;
                link.SourceInterface = linkSrcPortNorm;
                link.DestinationInterface = linkDstPortNorm;

                // Ensure IP Phone endpoint interface is canonical "Port 1"
                if (dstNorm.StartsWith("SEP", StringComparison.OrdinalIgnoreCase) &&
                    (link.DestinationInterface == "1" || link.DestinationInterface.StartsWith("P1", StringComparison.OrdinalIgnoreCase)))
                {
                    link.DestinationInterface = "Port 1";
                }
                if (srcNorm.StartsWith("SEP", StringComparison.OrdinalIgnoreCase) &&
                    (link.SourceInterface == "1" || link.SourceInterface.StartsWith("P1", StringComparison.OrdinalIgnoreCase)))
                {
                    link.SourceInterface = "Port 1";
                }

                pairEntries.Add(new PairLinkEntry
                {
                    Link = link,
                    SrcKey = srcKey,
                    DstKey = dstKey,
                    SrcPortNorm = link.SourceInterface,
                    DstPortNorm = link.DestinationInterface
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

    private string NormalizeName(string name)
    {
        var lower = HostKey.Of(name).ToLowerInvariant();
        if (lower.EndsWith(".jsw.in"))
            lower = lower.Substring(0, lower.Length - 7);
        if (lower.EndsWith(".corp.local"))
            lower = lower.Substring(0, lower.Length - 11);
        return lower.Replace("-", "_");
    }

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

    private LinkType DetermineLinkType(Device a, Device b, LogicalLink link)
    {
        if (a.Role == "AP" || b.Role == "AP" || a.Role == "Campus AP" || b.Role == "Campus AP" ||
            a.Role == "Access Point" || b.Role == "Access Point" ||
            a.IsApDevice || b.IsApDevice || a.IsAp || b.IsAp || a.StencilKey == "ap" || b.StencilKey == "ap")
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
