using System.Net;
using System.Text.RegularExpressions;
using SwitchHandover.Core.Models;
using SwitchHandover.Core.Parsers;
using VisioCreator.Core.Graph;
using VisioCreator.Core.Layout;
using VisioCreator.Core.Models;
using VisioCreator.Core.Parsing;
using VisioCreator.Export;
using VisioCreator.Export.Configuration;
using VisioCreator.Export.DrawIo;
namespace SwitchHandover.Core.Services;

public sealed record AnalysisOptions(string Location, string LocationType = "Branch", string? ManagementVlan = null, bool IncludeSfps = true, bool IncludeAllPorts = true);

public sealed record HandoverAnalysis(
    List<SwitchDetails> Switches,
    List<PortMapping> Ports,
    List<SfpInventory> Sfps,
    List<PortMapping> AllPorts,
    TopologyGraph Graph,
    DiagramLayout Layout,
    List<string> Notes,
    List<VlanSummary> Vlans,
    List<PortCapacitySummary> Capacities,
    List<PortChannelSummary> PortChannels,
    List<AuditFinding> AuditFindings)
{
    public void ExportExcel(string path, string type = "both") =>
        WriteAtomic(path, p => HandoverExcelExporter.ExportExcel(p, type, Switches, Ports, Sfps, AllPorts, Vlans, Capacities, PortChannels, AuditFindings));

    public void ExportCsv(string path, string type) =>
        WriteAtomic(path, p => HandoverExcelExporter.ExportCsv(p, type, Switches, Ports, Sfps, AllPorts, Vlans, Capacities, PortChannels, AuditFindings));

    public void ExportDrawIo(string path, bool bundlePortChannels = true) =>
        WriteAtomic(path, p => new DrawIoExporter().Export(Graph, Layout.CreateSnapshot(), p, bundlePortChannels, new VisioExportOptions { PagePerSite = false, CanvasCardStyle = true }));

    public void ExportBundle(string path)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "SwitchHandover_Bundle_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        var excel = Path.Combine(tempDir, "Complete_Handover.xlsx");
        var drawIo = Path.Combine(tempDir, "Handover_Topology.drawio");
        try
        {
            ExportExcel(excel, "full");
            ExportDrawIo(drawIo);
            var reports = new Dictionary<string, string>();
            foreach (var type in new[]
            {
                ("switches", "Switch_Details.csv"),
                ("ports", "Port_Mapping.csv"),
                ("sfp", "SFP_Inventory.csv"),
                ("allports", "Complete_Port_Config.csv"),
                ("vlans", "VLAN_Subnets.csv"),
                ("capacity", "Port_Capacity.csv"),
                ("portchannels", "Port_Channels.csv"),
                ("audit", "Health_Audit.csv")
            })
            {
                reports[type.Item2] = HandoverExcelExporter.GenerateCsvString(type.Item1, Switches, Ports, Sfps, AllPorts, Vlans, Capacities, PortChannels, AuditFindings);
            }
            WriteAtomic(path, p => ZipArchiveService.CreateReportsBundleZip(p, excel, reports, drawIo));
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, true);
        }
    }

    static void WriteAtomic(string path, Action<string> writer)
    {
        var target = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var temp = Path.Combine(Path.GetDirectoryName(target)!, Guid.NewGuid() + Path.GetExtension(target));
        try
        {
            writer(temp);
            File.Move(temp, target, true);
        }
        finally { File.Delete(temp); }
    }

    public static HandoverAnalysis FromFiles(IEnumerable<string> paths, AnalysisOptions options, Action<string>? log = null, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(options.Location))
            throw new ArgumentException("A site location is required.");
        var source = paths.ToArray();
        if (source.Length == 0 || source.Any(p => !File.Exists(p) && !Directory.Exists(p)))
            throw new FileNotFoundException("Select existing captures, archives or folders.");
        var temporary = Path.Combine(Path.GetTempPath(), "SwitchHandover", Guid.NewGuid().ToString("N"));
        try
        {
            var notes = new List<string>();
            log?.Invoke("Scanning capture sources...");
            var files = ZipArchiveService.ResolveAllFiles(source, temporary, (category, message) => { log?.Invoke(category + ": " + message); if (category == "Error") notes.Add(message); }, token);
            token.ThrowIfCancellationRequested();
            if (files.Count > 1000)
                throw new InvalidDataException("Capture limit is 1,000 files.");
            if (files.Count == 0)
                throw new InvalidDataException("No readable capture files found.");
            var switches = new List<SwitchDetails>();
            var ports = new List<PortMapping>();
            var sfps = new List<SfpInventory>();
            var allPorts = new List<PortMapping>();
            var vlans = new List<VlanSummary>();
            var portChannels = new List<PortChannelSummary>();
            var backups = new List<ParsedBackup>();
            long bytes = 0;
            int index = 0;
            foreach (var file in files)
            {
                token.ThrowIfCancellationRequested();
                index++;
                var info = new FileInfo(file);
                bytes += info.Length;
                if (info.Length > 128L * 1024 * 1024 || bytes > 512L * 1024 * 1024)
                    throw new InvalidDataException("Capture size exceeds 128 MiB per file / 512 MiB total.");
                var text = File.ReadAllText(file);
                var isAp = Regex.IsMatch(text, @"Device Type:\s*AP\b|^\s*AP Name\s*:", RegexOptions.Multiline | RegexOptions.IgnoreCase);
                if (isAp)
                {
                    switches.AddRange(new APHandoverParser(text, options.Location, options.LocationType).ParseDeviceDetails());
                }
                else
                {
                    var parser = new SwitchHandoverParser(text, options.Location, options.LocationType, options.ManagementVlan);
                    switches.AddRange(parser.ParseSwitchDetails());
                    token.ThrowIfCancellationRequested();
                    ports.AddRange(parser.ParsePortMapping());
                    token.ThrowIfCancellationRequested();
                    if (options.IncludeSfps)
                        sfps.AddRange(parser.ParseSfpInventory());
                    token.ThrowIfCancellationRequested();
                    var fileAllPorts = parser.ParsePortMapping(true);
                    if (options.IncludeAllPorts)
                        allPorts.AddRange(fileAllPorts);
                    token.ThrowIfCancellationRequested();
                    vlans.AddRange(parser.ParseVlans());
                    portChannels.AddRange(parser.ParsePortChannels(fileAllPorts));
                    token.ThrowIfCancellationRequested();
                    backups.Add(new ConfigParser().ParseText(text, Path.GetFileName(file)));
                }
                log?.Invoke($"Parsed ({index}/{files.Count}) {Path.GetFileName(file)}");
            }
            token.ThrowIfCancellationRequested();
            var ipDirectory = switches
                .Where(s => Known(s.Hostname) && ValidIp(s.IpAddress))
                .GroupBy(s => HostKey.Of(s.Hostname), StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Select(s => s.IpAddress).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1)
                .ToDictionary(g => g.Key, g => g.First().IpAddress, StringComparer.OrdinalIgnoreCase);

            foreach (var p in ports.Concat(allPorts))
            {
                if (!ValidIp(p.NeighbourDeviceIp) && ipDirectory.TryGetValue(HostKey.Of(p.NeighbourHostname), out var ip))
                    p.NeighbourDeviceIp = ip;
            }
            return Build(switches, ports, sfps, allPorts, backups, notes, vlans, portChannels);
        }
        finally { if (Directory.Exists(temporary)) Directory.Delete(temporary, true); }
    }

    public static HandoverAnalysis Build(
        List<SwitchDetails> switches,
        List<PortMapping> ports,
        List<SfpInventory>? sfps = null,
        List<PortMapping>? allPorts = null,
        IEnumerable<ParsedBackup>? backups = null,
        List<string>? notes = null,
        List<VlanSummary>? vlans = null,
        List<PortChannelSummary>? portChannels = null)
    {
        notes ??= [];
        sfps ??= [];
        allPorts ??= [];
        vlans ??= [];
        portChannels ??= [];

        var devices = new List<Device>();
        foreach (var group in switches.Where(s => Known(s.Hostname)).GroupBy(s => HostKey.Of(s.Hostname)))
        {
            var first = group.First();
            var ips = group.Select(s => s.IpAddress).Where(ValidIp).Distinct().ToArray();
            if (ips.Length > 1)
                notes.Add("Conflicting management addresses: " + first.Hostname + "; topology leaves address unresolved.");
            var role = first.DeviceType.Contains("AP", StringComparison.OrdinalIgnoreCase) ? "AP" : first.DeviceType.Contains("Core", StringComparison.OrdinalIgnoreCase) || first.DeviceType.Contains("L3", StringComparison.OrdinalIgnoreCase) ? "Core" : "Access";
            devices.Add(new()
            {
                Hostname = first.Hostname,
                IpAddress = ips.Length == 1 ? ips[0] : null,
                Model = first.Model,
                SerialNumber = Known(first.SrNo) ? first.SrNo : null,
                SoftwareVersion = Known(first.FirmwareVersion) ? first.FirmwareVersion : null,
                Location = first.Location,
                Role = role,
                IsAp = role == "AP",
                StencilKey = role == "AP" ? "ap" : role == "Core" ? "core_switch" : "access_switch"
            });
        }
        var wires = new List<Link>();
        foreach (var p in ports.Where(p => Known(p.Hostname) && Known(p.NeighbourHostname)))
        {
            wires.Add(new()
            {
                Source = p.Hostname,
                SourceInterface = Known(p.PortNo) ? p.PortNo : "",
                Destination = p.NeighbourHostname,
                DestinationInterface = Known(p.NeighbourPortNo) ? p.NeighbourPortNo : ""
            });
        }
        foreach (var backup in backups ?? [])
        {
            var device = devices.FirstOrDefault(d => HostKey.Same(d.Hostname, backup.Hostname));
            if (device is not null)
            {
                device.PortChannels = backup.PortChannels.Select(p => new PortChannel { Id = p.Id, Mode = p.Mode, MemberPorts = p.MemberPorts.ToList() }).ToList();
            }
            foreach (var neighbor in backup.Neighbors.Where(n => Known(n.RemoteHostname) && Known(backup.Hostname)))
            {
                wires.Add(new()
                {
                    Source = backup.Hostname,
                    SourceInterface = neighbor.LocalPort,
                    Destination = neighbor.RemoteHostname,
                    DestinationInterface = neighbor.RemotePort
                });
            }
        }
        var neighborEvidence = ports.Where(p => Known(p.NeighbourHostname)).Select(p => (Host: p.NeighbourHostname, Ip: p.NeighbourDeviceIp)).Concat((backups ?? []).SelectMany(b => b.Neighbors).Where(n => Known(n.RemoteHostname)).Select(n => (Host: n.RemoteHostname, Ip: n.RemoteIp)));
        foreach (var group in neighborEvidence.GroupBy(n => HostKey.Of(n.Host)))
        {
            if (devices.Any(d => HostKey.Same(d.Hostname, group.Key)))
                continue;
            var ips = group.Select(n => n.Ip).Where(ValidIp).Distinct().ToArray();
            devices.Add(new()
            {
                Hostname = group.First().Host,
                IpAddress = ips.Length == 1 ? ips[0] : null,
                Role = "External",
                IsExternal = true,
                Tier = 5
            });
            if (ips.Length > 1)
                notes.Add("Conflicting neighbor addresses: " + group.First().Host);
        }
        var graph = new GraphEngine().BuildGraph(devices, wires);
        notes.AddRange(graph.Warnings);
        var nodes = graph.Nodes.Values.GroupBy(d => HostKey.Of(d.Hostname)).Select(g => new DiagramNode(g.Key, g.First().Role, g.First().Location));
        var links = new List<DiagramLink>();
        foreach (var edge in graph.Edges)
        foreach (var wire in edge.MemberLinks)
        {
            var forward = HostKey.Same(wire.Source, edge.Source);
            links.Add(new("L" + links.Count, HostKey.Of(edge.Source), HostKey.Of(edge.Destination), PortKey.FormatShort(forward ? wire.SourceInterface : wire.DestinationInterface), PortKey.FormatShort(forward ? wire.DestinationInterface : wire.SourceInterface), edge.Type.ToString(), edge.SourcePortChannelId ?? edge.DestinationPortChannelId, wire.IsFiber || edge.IsFiber, wire.MediaType ?? edge.MediaType));
        }
        var layout = DiagramLayoutEngine.Build(nodes, links);
        var capacities = BuildCapacities(switches, ports, allPorts, sfps);
        var auditFindings = BuildAuditFindings(switches, ports, allPorts, sfps);
        return new(switches, ports, sfps, allPorts, graph, layout, notes, vlans, capacities, portChannels, auditFindings);
    }

    private static List<PortCapacitySummary> BuildCapacities(
        List<SwitchDetails> switches,
        List<PortMapping> ports,
        List<PortMapping> allPorts,
        List<SfpInventory> sfps)
    {
        var results = new List<PortCapacitySummary>();
        var portPool = allPorts.Count > 0 ? allPorts : ports;

        foreach (var group in switches.Where(s => Known(s.Hostname) && !s.DeviceType.Contains("AP", StringComparison.OrdinalIgnoreCase)).GroupBy(s => HostKey.Of(s.Hostname)))
        {
            var first = group.First();
            int reportedPorts = group.Sum(s => int.TryParse(s.TotalPorts, out int n) ? n : 0);
            var swPorts = portPool.Where(p => HostKey.Same(p.Hostname, first.Hostname)).ToList();
            int totalPhysical = Math.Max(reportedPorts, swPorts.Count);

            int up = swPorts.Count(p => p.State.Equals("up", StringComparison.OrdinalIgnoreCase));
            int adminDown = swPorts.Count(p => p.State.Contains("admin", StringComparison.OrdinalIgnoreCase));
            int errDisabled = swPorts.Count(p => p.State.Contains("err", StringComparison.OrdinalIgnoreCase));
            int down = Math.Max(0, totalPhysical - up - adminDown - errDisabled);

            int access = swPorts.Count(p => p.Mode.Equals("Access", StringComparison.OrdinalIgnoreCase));
            int trunk = swPorts.Count(p => p.Mode.Equals("Trunk", StringComparison.OrdinalIgnoreCase));
            int routed = swPorts.Count(p => p.Mode.Contains("Routed", StringComparison.OrdinalIgnoreCase) || p.Mode.Contains("L3", StringComparison.OrdinalIgnoreCase));

            var swSfps = sfps.Where(s => HostKey.Same(s.Hostname, first.Hostname)).ToList();
            int totalSfps = swSfps.Count;
            int activeSfps = swSfps.Count(s => s.InUse.Equals("Yes", StringComparison.OrdinalIgnoreCase));

            string util = totalPhysical > 0 ? $"{(up * 100.0 / totalPhysical):F1}%" : "0.0%";

            results.Add(new PortCapacitySummary
            {
                Location = first.Location,
                Hostname = first.Hostname,
                DeviceIp = first.IpAddress,
                Model = string.Join(" / ", group.Select(s => s.Model).Distinct()),
                TotalPhysicalPorts = totalPhysical,
                ConnectedUpPorts = up,
                FreeDownPorts = down,
                AdminDownPorts = adminDown,
                ErrDisabledPorts = errDisabled,
                AccessPorts = access,
                TrunkPorts = trunk,
                RoutedPorts = routed,
                TotalSfps = totalSfps,
                ActiveSfps = activeSfps,
                UtilizationPercent = util
            });
        }

        return results;
    }

    private static List<AuditFinding> BuildAuditFindings(
        List<SwitchDetails> switches,
        List<PortMapping> ports,
        List<PortMapping> allPorts,
        List<SfpInventory> sfps)
    {
        var findings = new List<AuditFinding>();
        var portPool = allPorts.Count > 0 ? allPorts : ports;

        // 1. Device-level checks
        foreach (var group in switches.Where(s => Known(s.Hostname)).GroupBy(s => HostKey.Of(s.Hostname)))
        {
            var first = group.First();
            if (first.DeviceType.Contains("AP", StringComparison.OrdinalIgnoreCase))
                continue;

            foreach (var member in group)
            {
                if (member.ActivePowerSupplies == "1")
                {
                    findings.Add(new AuditFinding
                    {
                        Severity = "Warning",
                        Category = "Power",
                        Hostname = member.Hostname,
                        DeviceIp = member.IpAddress,
                        Target = member.StackMember,
                        Finding = "Single active power supply detected (1 PSU).",
                        Recommendation = "Verify secondary PSU installation or dual power feed redundancy."
                    });
                }

                if (member.BootMode.Equals("BUNDLE", StringComparison.OrdinalIgnoreCase))
                {
                    findings.Add(new AuditFinding
                    {
                        Severity = "Warning",
                        Category = "Configuration",
                        Hostname = member.Hostname,
                        DeviceIp = member.IpAddress,
                        Target = member.StackMember,
                        Finding = "Switch is running in legacy BUNDLE boot mode.",
                        Recommendation = "Convert switch stack to INSTALL mode for Cisco IOS-XE best-practice compliance."
                    });
                }
            }

            if (string.IsNullOrWhiteSpace(first.NtpServer))
            {
                findings.Add(new AuditFinding
                {
                    Severity = "Info",
                    Category = "Configuration",
                    Hostname = first.Hostname,
                    DeviceIp = first.IpAddress,
                    Target = "System",
                    Finding = "No NTP server is configured.",
                    Recommendation = "Configure enterprise NTP servers for accurate syslog and audit timestamps."
                });
            }

            if (! Known(first.DefaultGateway))
            {
                findings.Add(new AuditFinding
                {
                    Severity = "Warning",
                    Category = "Configuration",
                    Hostname = first.Hostname,
                    DeviceIp = first.IpAddress,
                    Target = "Routing",
                    Finding = "No default gateway or default route configured.",
                    Recommendation = "Configure ip default-gateway or 0.0.0.0/0 route for out-of-subnet management."
                });
            }
        }

        // 2. SFP checks
        foreach (var sfp in sfps.Where(s => s.InUse.Equals("No", StringComparison.OrdinalIgnoreCase)))
        {
            findings.Add(new AuditFinding
            {
                Severity = "Info",
                Category = "Optics",
                Hostname = sfp.Hostname,
                DeviceIp = sfp.DeviceIp,
                Target = sfp.Interface,
                Finding = $"Transceiver {sfp.Pid} (SN: {sfp.SerialNumber}) is inserted in an inactive port.",
                Recommendation = "Verify fiber link status or reclaim unused optical transceiver."
            });
        }

        // 3. Port-level checks
        foreach (var p in portPool)
        {
            if (p.State.Equals("err-disabled", StringComparison.OrdinalIgnoreCase))
            {
                findings.Add(new AuditFinding
                {
                    Severity = "Critical",
                    Category = "Availability",
                    Hostname = p.Hostname,
                    DeviceIp = p.DeviceIp,
                    Target = p.PortNo,
                    Finding = "Interface is in err-disabled state.",
                    Recommendation = "Inspect port-security, BPDU guard, or link-flap logs before recovering interface."
                });
            }

            if (p.Duplex.Contains("half", StringComparison.OrdinalIgnoreCase))
            {
                findings.Add(new AuditFinding
                {
                    Severity = "Warning",
                    Category = "Availability",
                    Hostname = p.Hostname,
                    DeviceIp = p.DeviceIp,
                    Target = p.PortNo,
                    Finding = $"Interface is operating in half-duplex ({p.Duplex}).",
                    Recommendation = "Verify speed/duplex auto-negotiation on both ends to prevent late collisions."
                });
            }

            if (p.Mode.Equals("Trunk", StringComparison.OrdinalIgnoreCase) && p.VlanId == "All" && p.State == "up")
            {
                findings.Add(new AuditFinding
                {
                    Severity = "Info",
                    Category = "Security",
                    Hostname = p.Hostname,
                    DeviceIp = p.DeviceIp,
                    Target = p.PortNo,
                    Finding = "Active trunk allows all VLANs (1-4094) without VLAN pruning.",
                    Recommendation = "Restrict allowed VLANs on trunk using 'switchport trunk allowed vlan <list>'."
                });
            }
        }

        // 4. Uncaptured neighbor devices
        var capturedHosts = switches.Where(s => Known(s.Hostname)).Select(s => HostKey.Of(s.Hostname)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var group in ports.Where(p => Known(p.NeighbourHostname)).GroupBy(p => HostKey.Of(p.NeighbourHostname)))
        {
            if (capturedHosts.Contains(group.Key))
                continue;
            var sample = group.First();
            findings.Add(new AuditFinding
            {
                Severity = "Info",
                Category = "Topology",
                Hostname = sample.Hostname,
                DeviceIp = sample.DeviceIp,
                Target = sample.NeighbourHostname,
                Finding = $"Neighbor '{sample.NeighbourHostname}' ({sample.NeighbourDeviceIp}) discovered on {sample.PortNo} has no uploaded capture.",
                Recommendation = "Capture or upload configuration from this neighbor to complete site inventory."
            });
        }

        return findings;
    }

    static bool Known(string? s) => !string.IsNullOrWhiteSpace(s) && s is not "-" and not "N/A" and not "Unknown";
    static bool ValidIp(string s) => IPAddress.TryParse(s, out var ip) && !ip.Equals(IPAddress.Any) && !ip.Equals(IPAddress.None);
}
