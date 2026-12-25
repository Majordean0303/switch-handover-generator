using System.Net;
using System.Text.RegularExpressions;
using SwitchHandover.Core.Models;
using SwitchHandover.Core.Parsers;
using VisioCreator.Core.Graph;
using VisioCreator.Core.Layout;
using VisioCreator.Core.Models;
using VisioCreator.Core.Parsing;
using VisioCreator.Core.Reconciliation;
using VisioCreator.Core.Rules;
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
    /// <summary>Per-file outcome of the analysis: parsed, skipped, duplicate, not recognised or failed.</summary>
    public List<SourceResult> Sources { get; init; } = [];

    /// <summary>Optional organization, engineer and logo for the Excel cover sheet and the PDF.</summary>
    public ReportBranding? Branding { get; init; }

    public void ExportExcel(string path, string type = "both") =>
        WriteAtomic(path, p => HandoverExcelExporter.ExportExcel(p, type, Switches, Ports, Sfps, AllPorts, Vlans, Capacities, PortChannels, AuditFindings, Branding));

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

    /// <summary>Writes beside the target first, so a failed export never leaves half a file or damages an older one.</summary>
    public static void WriteAtomic(string path, Action<string> writer)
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

    public const int MaxCaptureFiles = 1000;
    public const long MaxFileBytes = 256L * 1024 * 1024;
    public const long MaxTotalBytes = 2048L * 1024 * 1024;

    /// <summary>
    /// Parses every selected capture. A file that cannot be read or parsed is reported in
    /// <see cref="Sources"/> and skipped; the run only fails when no file yields a device.
    /// </summary>
    public static HandoverAnalysis FromFiles(IEnumerable<string> paths, AnalysisOptions options, Action<string>? log = null, CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(options.Location))
            throw new ArgumentException("A site location is required.");
        var source = paths.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).ToArray();
        if (source.Length == 0)
            throw new FileNotFoundException("Select at least one capture file, ZIP archive or folder.");
        var temporary = Path.Combine(Path.GetTempPath(), "SwitchHandover", Guid.NewGuid().ToString("N"));
        try
        {
            var notes = new List<string>();
            var sources = new List<SourceResult>();
            var files = new List<(string File, string Source)>();
            log?.Invoke("Scanning capture sources...");

            foreach (var input in source)
            {
                token.ThrowIfCancellationRequested();
                var sourceName = DisplayName(input);
                if (!File.Exists(input) && !Directory.Exists(input))
                {
                    sources.Add(new() { Source = sourceName, File = input, Status = SourceResult.Failed, Detail = "Path not found. It may have been moved, renamed or deleted." });
                    log?.Invoke("Error: path not found: " + input);
                    continue;
                }
                try
                {
                    var resolved = ZipArchiveService.ResolveAllFiles([input], temporary, (category, message) =>
                    {
                        if (category == "Skipped")
                        {
                            sources.Add(new() { Source = sourceName, File = Path.GetFileName(message), Status = SourceResult.Skipped, Detail = "Not a capture file type (" + Path.GetExtension(message) + ")." });
                            return;
                        }
                        log?.Invoke(category + ": " + message);
                        if (category == "Error") notes.Add(message);
                    }, token);
                    if (resolved.Count == 0 && Directory.Exists(input))
                        sources.Add(new() { Source = sourceName, File = sourceName, Status = SourceResult.Skipped, Detail = "Folder contains no capture files." });
                    else if (resolved.Count == 0 && ZipArchiveService.IsZipFile(input))
                        sources.Add(new() { Source = sourceName, File = sourceName, Status = SourceResult.Skipped, Detail = "ZIP contains no capture files." });
                    files.AddRange(resolved.Select(f => (f, sourceName)));
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    sources.Add(new() { Source = sourceName, File = sourceName, Status = SourceResult.Failed, Detail = ex.Message });
                }
            }
            token.ThrowIfCancellationRequested();
            if (files.Count > MaxCaptureFiles)
                throw new InvalidDataException($"The selection holds {files.Count:N0} capture files; the limit is {MaxCaptureFiles:N0}. Select fewer folders.");

            // Size guards: an oversized file is skipped rather than failing the whole run.
            long totalBytes = 0;
            var readable = new List<(string File, string Source)>();
            foreach (var entry in files)
            {
                long length;
                try { length = new FileInfo(entry.File).Length; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    sources.Add(new() { Source = entry.Source, File = Path.GetFileName(entry.File), Status = SourceResult.Failed, Detail = ex.Message });
                    continue;
                }
                if (length == 0)
                {
                    sources.Add(new() { Source = entry.Source, File = Path.GetFileName(entry.File), Status = SourceResult.Skipped, Detail = "File is empty." });
                    continue;
                }
                if (length > MaxFileBytes)
                {
                    sources.Add(new() { Source = entry.Source, File = Path.GetFileName(entry.File), Status = SourceResult.Skipped, Detail = $"File is {length / (1024.0 * 1024.0):F1} MiB; the per-file limit is 256 MiB." });
                    continue;
                }
                if (totalBytes + length > MaxTotalBytes)
                {
                    sources.Add(new() { Source = entry.Source, File = Path.GetFileName(entry.File), Status = SourceResult.Skipped, Detail = "Total selection passed the 2 GiB limit; narrow the selection." });
                    continue;
                }
                totalBytes += length;
                readable.Add(entry);
            }

            var perFileResults = new FileParseOutput[readable.Count];
            int completed = 0;
            var parallelOptions = new ParallelOptions
            {
                MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 2, 4),
                CancellationToken = token
            };

            Parallel.For(0, readable.Count, parallelOptions, i =>
            {
                token.ThrowIfCancellationRequested();
                var (file, sourceName) = readable[i];
                var item = new FileParseOutput { File = file, Source = sourceName };
                try
                {
                    item.LastWrite = File.GetLastWriteTimeUtc(file);
                    ParseOne(ReadCapture(file), Path.GetFileName(file), item, options, log, token);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    item.Error = ex is RegexMatchTimeoutException ? "Parsing timed out; the file may not be a Cisco capture." : ex.Message;
                }
                perFileResults[i] = item;
                int done = Interlocked.Increment(ref completed);
                log?.Invoke($"Parsed ({done}/{readable.Count}) {Path.GetFileName(file)}");
            });
            token.ThrowIfCancellationRequested();

            // Classify each file, then keep only the newest capture of a device captured more than once.
            var usable = new List<FileParseOutput>();
            foreach (var item in perFileResults)
            {
                var row = new SourceResult { Source = item.Source, File = Path.GetFileName(item.File) };
                item.Result = row;
                sources.Add(row);
                if (item.Error is not null)
                {
                    row.Status = SourceResult.Failed;
                    row.Detail = item.Error;
                    continue;
                }
                var hosts = item.Switches.Select(s => s.Hostname).Where(Known).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                if (hosts.Length == 0 && item.Ports.Count == 0)
                {
                    row.Status = SourceResult.NotRecognised;
                    row.Detail = "No hostname or interface data found. Check that the file holds the commands on the Command Reference page.";
                    continue;
                }
                row.Hostname = string.Join(", ", hosts);
                row.Detail = Summary(item);
                usable.Add(item);
            }
            foreach (var group in usable.Where(u => u.Result!.Hostname.Length > 0).GroupBy(u => HostKey.Of(u.Result!.Hostname), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            {
                var keep = group.OrderByDescending(u => u.LastWrite).ThenBy(u => u.File, StringComparer.OrdinalIgnoreCase).First();
                foreach (var dup in group.Where(u => !ReferenceEquals(u, keep)))
                {
                    dup.Result!.Status = SourceResult.Duplicate;
                    dup.Result.Detail = $"Same device as {Path.GetFileName(keep.File)}; the newer capture was used.";
                    usable.Remove(dup);
                }
            }

            if (usable.Count == 0)
            {
                var problems = sources.Where(s => s.IsProblem).ToList();
                var lines = problems.Take(5).Select(p => $"• {p.File}: {p.Status}. {p.Detail}");
                var more = problems.Count > 5 ? $"{Environment.NewLine}• …and {problems.Count - 5} more." : "";
                throw new CaptureSourceException("No Cisco switch or AP data was found in the selection." + Environment.NewLine + string.Join(Environment.NewLine, lines) + more, sources);
            }

            var switches = new List<SwitchDetails>();
            var ports = new List<PortMapping>();
            var sfps = new List<SfpInventory>();
            var allPorts = new List<PortMapping>();
            var checkedPorts = new List<PortMapping>();
            var vlans = new List<VlanSummary>();
            var portChannels = new List<PortChannelSummary>();
            var backups = new List<ParsedBackup>();
            foreach (var item in usable)
            {
                foreach (var s in item.Switches) s.Capture = item.File;
                foreach (var p in item.Ports.Concat(item.CheckedPorts)) p.Capture = item.File;
                foreach (var s in item.Sfps) s.Capture = item.File;
                switches.AddRange(item.Switches);
                ports.AddRange(item.Ports);
                sfps.AddRange(item.Sfps);
                allPorts.AddRange(item.AllPorts);
                checkedPorts.AddRange(item.CheckedPorts);
                vlans.AddRange(item.Vlans);
                portChannels.AddRange(item.PortChannels);
                if (item.Backup is not null)
                    backups.Add(item.Backup);
            }
            foreach (var s in sources.Where(s => s.IsProblem))
                notes.Add($"{s.Status}: {s.File}: {s.Detail}");

            var ipDirectory = switches
                .Where(s => Known(s.Hostname) && ValidIp(s.IpAddress))
                .GroupBy(s => HostKey.Of(s.Hostname), StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Select(s => s.IpAddress).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1)
                .ToDictionary(g => g.Key, g => g.First().IpAddress, StringComparer.OrdinalIgnoreCase);

            foreach (var p in ports.Concat(checkedPorts))
            {
                if (!ValidIp(p.NeighbourDeviceIp) && ipDirectory.TryGetValue(HostKey.Of(p.NeighbourHostname), out var ip))
                    p.NeighbourDeviceIp = ip;
            }
            var ordered = sources.OrderBy(s => s.IsProblem ? 0 : 1).ThenBy(s => s.Source, StringComparer.OrdinalIgnoreCase).ThenBy(s => s.File, StringComparer.OrdinalIgnoreCase).ToList();
            return Build(switches, ports, sfps, allPorts, backups, notes, vlans, portChannels, token, checkedPorts) with { Sources = ordered };
        }
        finally { if (Directory.Exists(temporary)) Directory.Delete(temporary, true); }
    }

    /// <summary>
    /// Reads a capture as text: UTF-16 without a byte order mark (PowerShell output) is recognised, and
    /// terminal leftovers (backspaces, bells, colour codes) are resolved before any parser sees them.
    /// </summary>
    static string ReadCapture(string file)
    {
        var bytes = File.ReadAllBytes(file);
        var utf16 = ConfigParser.DetectUtf16WithoutBom(bytes.AsSpan(0, Math.Min(bytes.Length, 4096)));
        using var reader = new StreamReader(new MemoryStream(bytes), utf16 ?? System.Text.Encoding.UTF8);
        return TerminalTextSanitizer.CleanTerminalArtifacts(reader.ReadToEnd());
    }

    static void ParseOne(string text, string fileName, FileParseOutput item, AnalysisOptions options, Action<string>? log, CancellationToken token)
    {
        var isAp = Regex.IsMatch(text, @"Device Type:\s*AP\b|^\s*AP Name\s*:", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        if (isAp)
        {
            item.Switches.AddRange(new APHandoverParser(text, options.Location, options.LocationType).ParseDeviceDetails());
            return;
        }
        var parser = new SwitchHandoverParser(text, options.Location, options.LocationType, options.ManagementVlan);
        item.Switches.AddRange(parser.ParseSwitchDetails());
        token.ThrowIfCancellationRequested();
        item.Ports.AddRange(parser.ParsePortMapping());
        token.ThrowIfCancellationRequested();
        if (options.IncludeSfps)
            item.Sfps.AddRange(parser.ParseSfpInventory());
        token.ThrowIfCancellationRequested();
        var fileAllPorts = parser.ParsePortMapping(true);
        item.CheckedPorts.AddRange(fileAllPorts);
        if (options.IncludeAllPorts)
            item.AllPorts.AddRange(fileAllPorts);
        token.ThrowIfCancellationRequested();
        item.Vlans.AddRange(parser.ParseVlans());
        item.PortChannels.AddRange(parser.ParsePortChannels(fileAllPorts));
        token.ThrowIfCancellationRequested();
        try
        {
            item.Backup = new ConfigParser().ParseText(text, fileName);
        }
        catch (RegexMatchTimeoutException)
        {
            log?.Invoke($"Note: ConfigParser timed out on {fileName}; primary switch parser output retained.");
        }
    }

    static string Summary(FileParseOutput item)
    {
        var parts = new List<string>();
        bool ap = item.Switches.Any(DeviceKey.IsAccessPoint);
        if (ap) parts.Add("Access point");
        else if (item.Switches.Count > 1) parts.Add($"{item.Switches.Count}-member stack");
        else parts.Add("Switch");
        if (item.PortCount > 0) parts.Add($"{item.PortCount} ports");
        if (item.Ports.Count > 0) parts.Add($"{item.Ports.Count} neighbours");
        if (item.Vlans.Count > 0) parts.Add($"{item.Vlans.Count} VLANs");
        if (!ap && item.Switches.Count > 0 && item.Switches.All(s => !Known(s.Model)))
            parts.Add("no show version / inventory output");
        return string.Join(" · ", parts);
    }

    static string DisplayName(string path) =>
        Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)) is { Length: > 0 } name ? name : path;

    private sealed class FileParseOutput
    {
        public string File { get; init; } = "";
        public string Source { get; init; } = "";
        public DateTime LastWrite { get; set; }
        public string? Error { get; set; }
        public int PortCount => CheckedPorts.Count;
        public SourceResult? Result { get; set; }
        public List<SwitchDetails> Switches { get; } = [];
        public List<PortMapping> Ports { get; } = [];
        public List<SfpInventory> Sfps { get; } = [];
        public List<PortMapping> AllPorts { get; } = [];
        /// <summary>Every port of the capture, also when the All ports table is switched off.</summary>
        public List<PortMapping> CheckedPorts { get; } = [];
        public List<VlanSummary> Vlans { get; } = [];
        public List<PortChannelSummary> PortChannels { get; } = [];
        public ParsedBackup? Backup { get; set; }
    }

    public static HandoverAnalysis Build(
        List<SwitchDetails> switches,
        List<PortMapping> ports,
        List<SfpInventory>? sfps = null,
        List<PortMapping>? allPorts = null,
        IEnumerable<ParsedBackup>? backups = null,
        List<string>? notes = null,
        List<VlanSummary>? vlans = null,
        List<PortChannelSummary>? portChannels = null,
        CancellationToken token = default,
        List<PortMapping>? checkedPorts = null)
    {
        notes ??= [];
        sfps ??= [];
        allPorts ??= [];
        vlans ??= [];
        portChannels ??= [];

        var backupList = backups?.ToList() ?? [];
        List<Device> devices;
        List<Link> wires;

        if (backupList.Count > 0)
        {
            var reconciled = new DataReconciler().Reconcile([], [], backupList, token);
            // Supplement any standalone AP captures (which are parsed by APHandoverParser rather than ConfigParser)
            foreach (var group in switches.Where(s => Known(s.Hostname)).GroupBy(s => HostKey.Of(s.Hostname)))
            {
                if (reconciled.Devices.Any(d => HostKey.Same(d.Hostname, group.Key)))
                    continue;
                var first = group.First();
                var ips = group.Select(s => s.IpAddress).Where(ValidIp).Distinct().ToArray();
                var role = InferDeviceRole(first.Hostname, first.DeviceType);
                reconciled.Devices.Add(new()
                {
                    Hostname = first.Hostname,
                    IpAddress = ips.Length == 1 ? ips[0] : null,
                    Model = first.Model,
                    DeviceType = first.DeviceType,
                    SerialNumber = Known(first.SrNo) ? first.SrNo : null,
                    SoftwareVersion = Known(first.FirmwareVersion) ? first.FirmwareVersion : null,
                    Location = first.Location,
                    Role = role,
                    IsAp = role == "AP",
                    StencilKey = role == "AP" ? "ap" : role == "Core" ? "core_switch" : "access_switch"
                });
            }
            new RuleEngine(RuleProfile.GetDefault()).ClassifyTopology(reconciled, token);
            var capturedHosts = switches.Where(s => Known(s.Hostname))
                .Select(s => HostKey.Of(s.Hostname))
                .Concat(backupList.Where(b => Known(b.Hostname)).Select(b => HostKey.Of(b.Hostname)))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var d in reconciled.Devices)
            {
                if (!capturedHosts.Contains(HostKey.Of(d.Hostname)) && !d.IsAp && d.Role is not "AP" and not "Phone" and not "Printer")
                    d.IsExternal = true;
            }
            devices = reconciled.Devices;
            wires = reconciled.Links;
            foreach (var err in reconciled.Errors)
            {
                // The file list already says why a file was skipped.
                if (!string.IsNullOrWhiteSpace(err.Message) && err.Category != "Skipped File")
                    notes.Add(err.Message);
            }
        }
        else
        {
            devices = [];
            wires = [];
            foreach (var group in switches.Where(s => Known(s.Hostname)).GroupBy(s => HostKey.Of(s.Hostname)))
            {
                var first = group.First();
                var ips = group.Select(s => s.IpAddress).Where(ValidIp).Distinct().ToArray();
                if (ips.Length > 1)
                    notes.Add("Conflicting management addresses: " + first.Hostname + "; topology leaves address unresolved.");
                var role = InferDeviceRole(first.Hostname, first.DeviceType);
                devices.Add(new()
                {
                    Hostname = first.Hostname,
                    IpAddress = ips.Length == 1 ? ips[0] : null,
                    Model = first.Model,
                    DeviceType = first.DeviceType,
                    SerialNumber = Known(first.SrNo) ? first.SrNo : null,
                    SoftwareVersion = Known(first.FirmwareVersion) ? first.FirmwareVersion : null,
                    Location = first.Location,
                    Role = role,
                    IsAp = role == "AP",
                    StencilKey = role == "AP" ? "ap" : role == "Core" ? "core_switch" : "access_switch"
                });
            }
            foreach (var p in ports.Where(p => Known(p.Hostname) && Known(p.NeighbourHostname)))
            {
                var link = new Link
                {
                    Source = p.Hostname,
                    SourceInterface = Known(p.PortNo) ? PortKey.Normalize(p.PortNo) : "",
                    Destination = p.NeighbourHostname,
                    DestinationInterface = Known(p.NeighbourPortNo) ? PortKey.Normalize(p.NeighbourPortNo) : "",
                    MediaType = Known(p.MediaType) ? p.MediaType : null,
                    LinkSpeed = Known(p.Speed) ? p.Speed : null,
                    Description = Known(p.Description) ? p.Description : null
                };
                link.IsFiber = LinkMediaHelper.DetermineIsFiber(link);
                wires.Add(link);
            }
            foreach (var group in ports.Where(p => Known(p.NeighbourHostname)).GroupBy(p => HostKey.Of(p.NeighbourHostname)))
            {
                if (devices.Any(d => HostKey.Same(d.Hostname, group.Key)))
                    continue;
                var ips = group.Select(n => n.NeighbourDeviceIp).Where(ValidIp).Distinct().ToArray();
                devices.Add(new()
                {
                    Hostname = group.First().NeighbourHostname,
                    IpAddress = ips.Length == 1 ? ips[0] : null,
                    Role = "External",
                    IsExternal = true,
                    Tier = 5
                });
                if (ips.Length > 1)
                    notes.Add("Conflicting neighbor addresses: " + group.First().NeighbourHostname);
            }
            new RuleEngine(RuleProfile.GetDefault()).ClassifyTopology(new ReconciledTopology { Devices = devices, Links = wires }, token);
        }
        token.ThrowIfCancellationRequested();
        var graph = new GraphEngine().BuildGraph(devices, wires);
        notes.AddRange(graph.Warnings);
        var nodes = graph.Nodes.Values.GroupBy(d => HostKey.Of(d.Hostname)).Select(g => new DiagramNode(g.Key, g.First().Role, null));
        var links = new List<DiagramLink>();
        for (int edgeIndex = 0; edgeIndex < graph.Edges.Count; edgeIndex++)
        {
            var edge = graph.Edges[edgeIndex];
            foreach (var wire in edge.MemberLinks)
            {
                var forward = HostKey.Same(wire.Source, edge.Source);
                var a = forward ? wire.SourceInterface : wire.DestinationInterface;
                var b = forward ? wire.DestinationInterface : wire.SourceInterface;
                links.Add(new DiagramLink(
                    "L" + links.Count,
                    HostKey.Of(edge.Source),
                    HostKey.Of(edge.Destination),
                    PortKey.FormatShort(a),
                    PortKey.FormatShort(b),
                    edge.Type.ToString(),
                    edge.SourcePortChannelId ?? edge.DestinationPortChannelId,
                    wire.IsFiber || edge.IsFiber,
                    wire.MediaType ?? edge.MediaType)
                {
                    BundleIndex = edge.Type == LinkType.PortChannel ? edgeIndex : null,
                    SourceWire = wire,
                    AChannelLabel = PortKey.FormatChannel(edge.SourcePortChannelId),
                    BChannelLabel = PortKey.FormatChannel(edge.DestinationPortChannelId)
                });
            }
        }
        var layout = DiagramLayoutEngine.Build(nodes, links, null, token);
        // Port figures and findings always cover every port; the All ports option only decides about the table.
        var portPool = checkedPorts is { Count: > 0 } ? checkedPorts : allPorts.Count > 0 ? allPorts : ports;
        var capacities = BuildCapacities(switches, portPool, sfps);
        var auditFindings = BuildAuditFindings(switches, ports, portPool, sfps);
        foreach (var f in auditFindings)
        {
            f.Target = SecretRedactor.Redact(f.Target);
            f.Finding = SecretRedactor.Redact(f.Finding);
            f.Recommendation = SecretRedactor.Redact(f.Recommendation);
        }
        var redactedNotes = notes.Select(SecretRedactor.Redact).ToList();
        return new(switches, ports, sfps, allPorts, graph, layout, redactedNotes, vlans, capacities, portChannels, auditFindings);
    }

    private static List<PortCapacitySummary> BuildCapacities(
        List<SwitchDetails> switches,
        List<PortMapping> portPool,
        List<SfpInventory> sfps)
    {
        var results = new List<PortCapacitySummary>();
        var portsOf = portPool.ToLookup(DeviceKey.Of);
        var sfpsOf = sfps.ToLookup(DeviceKey.Of);

        foreach (var group in switches.Where(s => !DeviceKey.IsAccessPoint(s)).GroupBy(DeviceKey.Of))
        {
            var first = group.First();
            int reportedPorts = group.Sum(s => int.TryParse(s.TotalPorts, out int n) ? n : 0);
            var swPorts = portsOf[group.Key].ToList();
            int totalPhysical = Math.Max(reportedPorts, swPorts.Count);

            int up = swPorts.Count(p => p.State.Equals("up", StringComparison.OrdinalIgnoreCase));
            int adminDown = swPorts.Count(p => p.State.Contains("admin", StringComparison.OrdinalIgnoreCase));
            int errDisabled = swPorts.Count(p => p.State.Contains("err", StringComparison.OrdinalIgnoreCase));
            int down = Math.Max(0, totalPhysical - up - adminDown - errDisabled);

            int access = swPorts.Count(p => p.Mode.Equals("Access", StringComparison.OrdinalIgnoreCase));
            int trunk = swPorts.Count(p => p.Mode.Equals("Trunk", StringComparison.OrdinalIgnoreCase));
            int routed = swPorts.Count(p => p.Mode.Contains("Routed", StringComparison.OrdinalIgnoreCase) || p.Mode.Contains("L3", StringComparison.OrdinalIgnoreCase));

            var swSfps = sfpsOf[group.Key].ToList();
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
        List<PortMapping> portPool,
        List<SfpInventory> sfps)
    {
        var findings = new List<AuditFinding>();

        // 1. Device-level checks
        foreach (var group in switches.Where(s => !DeviceKey.IsAccessPoint(s)).GroupBy(DeviceKey.Of))
        {
            var first = group.First();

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

    private static string InferDeviceRole(string hostname, string deviceType)
    {
        if (deviceType.Contains("AP", StringComparison.OrdinalIgnoreCase))
            return "AP";
        if (deviceType.Contains("Core", StringComparison.OrdinalIgnoreCase) || deviceType.Contains("L3", StringComparison.OrdinalIgnoreCase))
            return "Core";
        if (deviceType.Contains("Dist", StringComparison.OrdinalIgnoreCase))
            return "Distribution";
        if (deviceType.Contains("Firewall", StringComparison.OrdinalIgnoreCase))
            return "Firewall";
        if (deviceType.Contains("Router", StringComparison.OrdinalIgnoreCase))
            return "Router";

        var lower = hostname.ToLowerInvariant();
        if (lower.Contains("core")) return "Core";
        if (lower.Contains("dist") || lower.Contains("dsw")) return "Distribution";
        if (lower.Contains("fw") || lower.Contains("firewall")) return "Firewall";
        if (lower.Contains("rt") || lower.Contains("router")) return "Router";
        return "Access";
    }

    static bool Known(string? s) => DeviceKey.Known(s);
    static bool ValidIp(string s) => IPAddress.TryParse(s, out var ip) && !ip.Equals(IPAddress.Any) && !ip.Equals(IPAddress.None);
}
