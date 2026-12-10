// VisioCreator.Core/Graph/GraphEngine.cs
// Synced with Network Health Reporter NetHealth.Core/Topology/GraphEngine.cs (2026-12-11).
using System;
using System.Collections.Generic;
using System.Linq;

using System.Threading;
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

public class GraphEngine
{
    public TopologyGraph BuildGraph(IEnumerable<Device> devices, IEnumerable<Link> rawLinks) =>
        BuildGraph(devices, rawLinks, CancellationToken.None);

    public TopologyGraph BuildGraph(IEnumerable<Device> devices, IEnumerable<Link> rawLinks, CancellationToken token)
    {
        var graph = new TopologyGraph();
        
        // Add nodes
        foreach (var d in devices)
        {
            token.ThrowIfCancellationRequested();
            if (!string.IsNullOrWhiteSpace(d.Hostname) && !HostKey.IsChassisMac(d.Hostname))
                graph.AddNode(d);
        }

        // Dedupe links A->B and B->A
        var linkPairs = new Dictionary<(string A, string B), List<Link>>();
        
        foreach (var link in rawLinks)
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(link.Source) || string.IsNullOrWhiteSpace(link.Destination) ||
                HostKey.IsChassisMac(link.Source) || HostKey.IsChassisMac(link.Destination))
            {
                graph.Warnings.Add("Link omitted: missing or chassis-ID endpoint hostname.");
                continue;
            }
            var srcNorm = ResolveNeighborName(link.Source, graph.Nodes.Keys);
            var dstNorm = ResolveNeighborName(link.Destination, graph.Nodes.Keys);

            // Invalid endpoints must not create phantom devices or reach dictionary indexing.
            if (string.IsNullOrWhiteSpace(srcNorm) || string.IsNullOrWhiteSpace(dstNorm) ||
                srcNorm.Equals("N/A", StringComparison.OrdinalIgnoreCase) || dstNorm.Equals("N/A", StringComparison.OrdinalIgnoreCase) ||
                HostKey.Same(srcNorm, dstNorm))
            {
                graph.Warnings.Add($"Link omitted: invalid/self endpoints {link.Source} → {link.Destination}.");
                continue;
            }

            // If the neighbor is unresolved, create an external node for it
            if (!graph.Nodes.ContainsKey(srcNorm) && !srcNorm.Equals("N/A", StringComparison.OrdinalIgnoreCase))
            {
                var extNode = new Device { Hostname = srcNorm, Role = "External", IsExternal = true, Tier = 5 };
                graph.AddNode(extNode);
            }
            if (!graph.Nodes.ContainsKey(dstNorm) && !dstNorm.Equals("N/A", StringComparison.OrdinalIgnoreCase))
            {
                var extNode = new Device { Hostname = dstNorm, Role = "External", IsExternal = true, Tier = 5 };
                graph.AddNode(extNode);
            }
            
            // Keep the two identities separate because underscores can appear in hostnames.
            var sourceKey = HostKey.Of(srcNorm);
            var destinationKey = HostKey.Of(dstNorm);
            var pairId = string.CompareOrdinal(sourceKey, destinationKey) < 0
                ? (sourceKey, destinationKey)
                : (destinationKey, sourceKey);

            if (!linkPairs.ContainsKey(pairId))
                linkPairs[pairId] = new List<Link>();

            // Before adding, check if it's an exact physical duplicate (e.g. from both sides of CDP)
            bool isDuplicate = false;
            foreach (var existing in linkPairs[pairId])
            {
                bool sameDir = HostKey.Same(existing.Source, srcNorm) && 
                               PortKey.Same(existing.SourceInterface, link.SourceInterface) &&
                               HostKey.Same(existing.Destination, dstNorm) &&
                               PortKey.Same(existing.DestinationInterface, link.DestinationInterface);
                               
                bool revDir = HostKey.Same(existing.Source, dstNorm) && 
                              PortKey.Same(existing.SourceInterface, link.DestinationInterface) &&
                              HostKey.Same(existing.Destination, srcNorm) &&
                              PortKey.Same(existing.DestinationInterface, link.SourceInterface);
                              
                if (sameDir || revDir)
                {
                    isDuplicate = true;
                    // Prefer "Port 1" over "1"
                    if (sameDir && existing.DestinationInterface == "1" && PortKey.Same(link.DestinationInterface, "Port 1"))
                        existing.DestinationInterface = "Port 1";
                    else if (revDir && existing.SourceInterface == "1" && PortKey.Same(link.DestinationInterface, "Port 1"))
                        existing.SourceInterface = "Port 1";
                    break;
                }

                // IP Phone / leaf endpoint deduplication:
                // If one of the endpoints is an IP phone, only a single physical link can exist from that switch port.
                bool sourceIsPhone = graph.Nodes[srcNorm].IsPhoneDevice;
                bool destinationIsPhone = graph.Nodes[dstNorm].IsPhoneDevice;
                if (sourceIsPhone != destinationIsPhone)
                {
                    var switchName = sourceIsPhone ? dstNorm : srcNorm;
                    var switchPort = sourceIsPhone ? link.DestinationInterface : link.SourceInterface;
                    bool existingStartsAtSwitch = HostKey.Same(existing.Source, switchName);
                    var existingSwitchPort = existingStartsAtSwitch ? existing.SourceInterface : existing.DestinationInterface;
                    if (!PortKey.Same(existingSwitchPort, switchPort)) continue;

                    var phonePort = PortKey.Normalize(sourceIsPhone ? link.SourceInterface : link.DestinationInterface);
                    var existingPhonePort = existingStartsAtSwitch ? existing.DestinationInterface : existing.SourceInterface;
                    if (phonePort.Length > 0 && existingPhonePort.Length > 0 && !PortKey.Same(existingPhonePort, phonePort)) continue;
                    if (existingPhonePort.Length == 0)
                    {
                        if (existingStartsAtSwitch) existing.DestinationInterface = phonePort;
                        else existing.SourceInterface = phonePort;
                    }
                    isDuplicate = true;
                    break;
                }
            }
            
            if (!isDuplicate)
            {
                var wire = link with
                {
                    Source = srcNorm,
                    Destination = dstNorm,
                    SourceInterface = PortKey.Normalize(link.SourceInterface),
                    DestinationInterface = PortKey.Normalize(link.DestinationInterface)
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

                linkPairs[pairId].Add(wire);
            }
        }

        // Now build LogicalLinks from the deduped physical wires
        foreach (var kvp in linkPairs)
        {
            token.ThrowIfCancellationRequested();
            var wires = kvp.Value;
            var src = wires.First().Source;
            var dst = wires.First().Destination;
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
    
    private string ResolveNeighborName(string name, IEnumerable<string> knownHosts)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Unknown";
        
        var nameNorm = NormalizeName(name);
        
        // Exact match
        var exact = knownHosts.FirstOrDefault(h => NormalizeName(h) == nameNorm);
        if (exact != null) return exact;

        // Truncated match (CDP often truncates long hostnames to ~20 chars)
        var candidates = knownHosts.Where(h => {
            var hNorm = NormalizeName(h);
            return hNorm.StartsWith(nameNorm, StringComparison.OrdinalIgnoreCase) || 
                   nameNorm.StartsWith(hNorm, StringComparison.OrdinalIgnoreCase);
        }).Take(2).ToList();
        
        if (candidates.Count == 1) return candidates[0];

        return name;
    }

    private string NormalizeName(string name)
    {
        // Keep significant punctuation: SW-01 and SW_01 can be distinct devices.
        // Share CDP serial/FQDN handling with the bridge and exporter.
        return HostKey.Of(name);
    }

    private List<LogicalLink> MergeIntoLogicalLinks(Device srcDevice, Device dstDevice, List<Link> physicalWires)
    {
        var result = new List<LogicalLink>();
        var bundledWires = new HashSet<Link>();

        // Find Port-Channels
        foreach (var po in srcDevice.PortChannels)
        {
            var matchingWires = physicalWires.Where(w => 
                (HostKey.Same(w.Source, srcDevice.Hostname) && po.MemberPorts.Any(p => PortKey.Same(p, w.SourceInterface))) ||
                (HostKey.Same(w.Destination, srcDevice.Hostname) && po.MemberPorts.Any(p => PortKey.Same(p, w.DestinationInterface)))
            ).ToList();

            if (matchingWires.Any())
            {
                var isFiber = matchingWires.Any(w => w.IsFiber);
                var mediaType = matchingWires.FirstOrDefault(w => !string.IsNullOrEmpty(w.MediaType))?.MediaType;

                var ll = new LogicalLink
                {
                    Source = srcDevice.Hostname,
                    Destination = dstDevice.Hostname,
                    SourcePortChannelId = po.Id,
                    Mode = po.Mode,
                    MemberLinks = matchingWires,
                    IsFiber = isFiber,
                    MediaType = mediaType
                };
                
                // Try to find matching PO on dstDevice
                var firstWire = matchingWires.First();
                var dstPort = HostKey.Same(firstWire.Destination, dstDevice.Hostname) 
                    ? firstWire.DestinationInterface 
                    : firstWire.SourceInterface;

                var dstPo = dstDevice.PortChannels.FirstOrDefault(p => p.MemberPorts.Any(mp => PortKey.Same(mp, dstPort)));
                if (dstPo != null)
                {
                    ll.DestinationPortChannelId = dstPo.Id;
                }

                result.Add(ll);
                foreach (var w in matchingWires) bundledWires.Add(w);
            }
        }
        
        // Check remaining wires for Port-Channels inferred from interface names or LinkType
        var remainingWires = physicalWires.Where(w => !bundledWires.Contains(w)).ToList();
        var poGroups = remainingWires
            .GroupBy(w => (Source: ExtractPoId(w.SourceInterface), Destination: ExtractPoId(w.DestinationInterface)))
            .ToList();

        foreach (var grp in poGroups)
        {
            if (grp.Key.Source != null || grp.Key.Destination != null)
            {
                var wireList = grp.ToList();
                result.Add(new LogicalLink
                {
                    Source = srcDevice.Hostname,
                    Destination = dstDevice.Hostname,
                    SourcePortChannelId = grp.Key.Source,
                    DestinationPortChannelId = grp.Key.Destination,
                    MemberLinks = wireList,
                    IsFiber = wireList.Any(w => w.IsFiber),
                    MediaType = wireList.FirstOrDefault(w => !string.IsNullOrEmpty(w.MediaType))?.MediaType
                });
                foreach (var w in wireList) bundledWires.Add(w);
            }
        }

        // Remaining standalone links
        foreach (var wire in physicalWires)
        {
            if (!bundledWires.Contains(wire))
            {
                result.Add(new LogicalLink
                {
                    Source = srcDevice.Hostname,
                    Destination = dstDevice.Hostname,
                    MemberLinks = new List<Link> { wire },
                    IsFiber = wire.IsFiber,
                    MediaType = wire.MediaType
                });
            }
        }

        return result;
    }

    public static string? ExtractPoId(string? iface)
    {
        if (string.IsNullOrWhiteSpace(iface)) return null;
        var match = System.Text.RegularExpressions.Regex.Match(iface, @"(?:Port-channel|Po)\s*(\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return match.Success ? match.Groups[1].Value : null;
    }

    private LinkType DetermineLinkType(Device a, Device b, LogicalLink link)
    {
        if (a.Role == "AP" || b.Role == "AP" || a.Role == "Campus AP" || b.Role == "Campus AP") { link.IsFiber = false; return LinkType.AP; }
        if (a.Role == "Printer" || b.Role == "Printer") { link.IsFiber = false; return LinkType.Printer; }
        if (a.Role is "IP Phones" or "Phone" or "IP Phone" || b.Role is "IP Phones" or "Phone" or "IP Phone" || a.StencilKey == "ip_phone" || b.StencilKey == "ip_phone") { link.IsFiber = false; return LinkType.Phone; }
        if (link.SourcePortChannelId != null || link.DestinationPortChannelId != null ||
            link.MemberLinks.Any(w => w.LinkType == LinkType.PortChannel)) return LinkType.PortChannel;
        if (a.Role == "Access" && b.Role == "External") return LinkType.Access;
        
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
