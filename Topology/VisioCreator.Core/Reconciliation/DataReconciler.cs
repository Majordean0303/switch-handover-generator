using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using VisioCreator.Core.Models;
using VisioCreator.Core.Parsing;

namespace VisioCreator.Core.Reconciliation;

public class ReconciledTopology
{
    public List<Device> Devices { get; set; } = new();
    public List<Link> Links { get; set; } = new();
    public List<ValidationError> Errors { get; set; } = new();
}

public partial class DataReconciler
{
    [GeneratedRegex(@"\.(?:[a-z0-9\-]+\.)?(?:com|net|org|in|gov|edu|io|local|internal|corp|lan)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DomainSuffixRegex();

    public static string NormalizeHostname(string hostname)
    {
        if (string.IsNullOrWhiteSpace(hostname)) return string.Empty;
        var lower = hostname.Trim().ToLowerInvariant();
        if (lower.IndexOf('.') >= 0)
        {
            lower = DomainSuffixRegex().Replace(lower, "");
            // Match HostKey: any remaining domain is dropped, so sw1.example.co.uk equals SW1.
            int dot = lower.IndexOf('.');
            if (dot > 0 && !HostKey.KeepsDots(lower)) lower = lower[..dot];
        }
        if (lower.IndexOf('-') >= 0)
            lower = lower.Replace('-', '_');
        return lower;
    }

    private static bool IsGenericHost(string? h) =>
        string.IsNullOrWhiteSpace(h) ||
        h.Equals("cisco", StringComparison.OrdinalIgnoreCase) ||
        h.Equals("switch", StringComparison.OrdinalIgnoreCase) ||
        h.Equals("router", StringComparison.OrdinalIgnoreCase);

    /// <summary>Uses the short "-octet" name unless another device already has it, then the full address.</summary>
    private static string UniqueHost(string candidate, string? ip, Dictionary<string, Device> devices, Device? self)
    {
        if (!devices.TryGetValue(candidate, out var taken) || ReferenceEquals(taken, self)) return candidate;
        var baseName = candidate[..candidate.LastIndexOf('-')];
        return $"{baseName}-{(ip ?? "dup").Replace('.', '_')}";
    }

    private static string DisambiguateHost(string hostname, string? ip)
    {
        if (string.IsNullOrWhiteSpace(ip)) return hostname;
        var lastDot = ip.LastIndexOf('.');
        var suffix = lastDot >= 0 ? ip.Substring(lastDot + 1) : ip.Replace('.', '_');
        return $"{hostname}-{suffix}";
    }

    public ReconciledTopology Reconcile(
        IEnumerable<Device> excelDevices,
        IEnumerable<Link> excelLinks,
        IEnumerable<ParsedBackup> backups) =>
        Reconcile(excelDevices, excelLinks, backups, CancellationToken.None);

    public ReconciledTopology Reconcile(
        IEnumerable<Device> excelDevices,
        IEnumerable<Link> excelLinks,
        IEnumerable<ParsedBackup> backups,
        CancellationToken token)
    {
        var result = new ReconciledTopology();
        var excelDeviceList = excelDevices as IList<Device> ?? excelDevices.ToList();
        var excelLinkList = excelLinks as IList<Link> ?? excelLinks.ToList();
        var backupList = backups as IList<ParsedBackup> ?? backups.ToList();

        bool hasExcelInventory = excelDeviceList.Any(d => !string.Equals(d.Role, "Printer", StringComparison.OrdinalIgnoreCase));
        bool hasBackups = backupList.Count > 0;

        var normHostCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string NormalizeCached(string? host)
        {
            if (string.IsNullOrWhiteSpace(host)) return string.Empty;
            if (!normHostCache.TryGetValue(host, out var cached))
            {
                cached = NormalizeHostname(host);
                normHostCache[host] = cached;
            }
            return cached;
        }

        // 1. Index Excel Devices
        var excelDictByHost = new Dictionary<string, Device>();
        var excelDictByIp = new Dictionary<string, Device>();

        foreach (var d in excelDeviceList)
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrEmpty(d.Site))
            {
                d.Site = SiteHints.GuessSite(d.Hostname);
            }

            var hostNorm = NormalizeCached(d.Hostname);
            if (!string.IsNullOrEmpty(hostNorm) && !excelDictByHost.ContainsKey(hostNorm))
                excelDictByHost[hostNorm] = d;

            if (!string.IsNullOrEmpty(d.IpAddress) && !excelDictByIp.ContainsKey(d.IpAddress))
                excelDictByIp[d.IpAddress] = d;
        }

        var matchedExcelDevices = new HashSet<Device>();
        var finalDevices = new Dictionary<string, Device>(StringComparer.OrdinalIgnoreCase);
        var finalDevicesByIp = new Dictionary<string, Device>(StringComparer.OrdinalIgnoreCase);
        var devicesByExactNorm = new Dictionary<string, List<Device>>(StringComparer.Ordinal);
        var devicesByPrefix = new Dictionary<string, List<Device>>(StringComparer.Ordinal);

        void AddToListDict(Dictionary<string, List<Device>> dict, string key, Device d)
        {
            if (string.IsNullOrEmpty(key)) return;
            if (!dict.TryGetValue(key, out var list))
                dict[key] = list = new List<Device>();
            if (!list.Contains(d))
                list.Add(d);
        }

        void IndexDeviceHostname(Device d, string hostname)
        {
            var norm = NormalizeCached(hostname);
            if (!string.IsNullOrEmpty(norm))
            {
                AddToListDict(devicesByExactNorm, norm, d);
                for (int i = 1; i < norm.Length; i++)
                {
                    if (norm[i] == '_')
                        AddToListDict(devicesByPrefix, norm[..i], d);
                }
            }

        }

        void UnindexDeviceHostname(Device d, string oldHostname)
        {
            var norm = NormalizeCached(oldHostname);
            if (!string.IsNullOrEmpty(norm))
            {
                if (devicesByExactNorm.TryGetValue(norm, out var exactList))
                    exactList.Remove(d);
                for (int i = 1; i < norm.Length; i++)
                {
                    if (norm[i] == '_' && devicesByPrefix.TryGetValue(norm[..i], out var prefList))
                        prefList.Remove(d);
                }
            }

        }

        void RegisterDevice(Device d)
        {
            if (finalDevices.TryGetValue(d.Hostname, out var prev) && !ReferenceEquals(prev, d))
            {
                UnindexDeviceHostname(prev, prev.Hostname);
            }
            finalDevices[d.Hostname] = d;
            if (!string.IsNullOrEmpty(d.IpAddress) && !finalDevicesByIp.ContainsKey(d.IpAddress))
                finalDevicesByIp[d.IpAddress] = d;
            IndexDeviceHostname(d, d.Hostname);
        }

        void RenameDevice(Device d, string newHostname)
        {
            var oldHostname = d.Hostname;
            finalDevices.Remove(oldHostname);
            UnindexDeviceHostname(d, oldHostname);
            d.Hostname = newHostname;
            finalDevices[newHostname] = d;
            IndexDeviceHostname(d, newHostname);
        }

        // 2. Pass 1: Process Backups and register all known backup devices
        foreach (var backup in backupList)
        {
            token.ThrowIfCancellationRequested();
            var source = string.IsNullOrEmpty(backup.SourceName) ? null : backup.SourceName;
            var device = string.IsNullOrWhiteSpace(backup.Hostname) ? null : backup.Hostname.Trim();
            foreach (var err in backup.ParsingErrors)
            {
                result.Errors.Add(new ValidationError { Category = "Backup Parsing", Message = err, Severity = IssueSeverity.Error, Source = source, Device = device });
            }
            foreach (var warn in backup.ParsingWarnings)
            {
                result.Errors.Add(new ValidationError { Category = "Backup Warning", Message = warn, Severity = IssueSeverity.Warning, Source = source, Device = device });
            }
            foreach (var note in backup.ParsingNotes)
            {
                result.Errors.Add(new ValidationError { Category = device is null ? "Skipped File" : "Parsing Note", Message = note, Severity = IssueSeverity.Info, Source = source, Device = device });
            }

            if (string.IsNullOrWhiteSpace(backup.Hostname)) continue;
            backup.Hostname = backup.Hostname.Trim();

            // Check if a device with this management IP was already registered from another backup file
            if (!string.IsNullOrEmpty(backup.ManagementIp) &&
                finalDevicesByIp.TryGetValue(backup.ManagementIp, out var existingByIp))
            {
                existingByIp.RecordEvidence(backup.SourceDescription);
                // Merge duplicate backup of same IP (e.g. 10.183.13.150.txt and 10.183.13.150_Field-Sub-Switch.txt)
                if (IsGenericHost(existingByIp.Hostname) && !IsGenericHost(backup.Hostname))
                {
                    RenameDevice(existingByIp, backup.Hostname);
                }
                if (string.IsNullOrEmpty(existingByIp.Model) && !string.IsNullOrEmpty(backup.Model))
                    existingByIp.Model = backup.Model;
                if (string.IsNullOrEmpty(existingByIp.SerialNumber) && !string.IsNullOrEmpty(backup.SerialNumber))
                    existingByIp.SerialNumber = backup.SerialNumber;

                if (backup.Interfaces.Count > 0)
                {
                    var existingPortNorms = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var existingIface in existingByIp.Interfaces)
                    {
                        var normExisting = PortKey.Normalize(existingIface.Name);
                        if (!string.IsNullOrEmpty(normExisting))
                            existingPortNorms.Add(normExisting);
                    }

                    foreach (var iface in backup.Interfaces)
                    {
                        var normIface = PortKey.Normalize(iface.Name);
                        bool exists = existingPortNorms.Contains(normIface) ||
                                      existingByIp.Interfaces.Any(i => PortKey.Same(i.Name, iface.Name));
                        if (!exists)
                        {
                            existingPortNorms.Add(normIface);
                            existingByIp.Interfaces.Add(new Interface
                            {
                                Name = iface.Name, Description = iface.Description, Mode = iface.Mode,
                                Vlans = iface.Vlans, IsShutdown = iface.IsShutdown, Speed = iface.Speed, Duplex = iface.Duplex
                            });
                        }
                    }
                }
                continue;
            }

            var bHostNorm = NormalizeCached(backup.Hostname);
            Device? excelDevice = null;

            if (!string.IsNullOrEmpty(bHostNorm) && excelDictByHost.TryGetValue(bHostNorm, out var matchHost))
            {
                excelDevice = matchHost;
            }
            else if (!string.IsNullOrEmpty(backup.ManagementIp) && excelDictByIp.TryGetValue(backup.ManagementIp, out var matchIp))
            {
                excelDevice = matchIp;
            }

            // Check if another device already used this exact hostname but has a different IP
            if (finalDevices.TryGetValue(backup.Hostname, out var duplicateHostDev))
            {
                if (!string.IsNullOrEmpty(duplicateHostDev.IpAddress) &&
                    !string.IsNullOrEmpty(backup.ManagementIp) &&
                    duplicateHostDev.IpAddress != backup.ManagementIp)
                {
                    // Two distinct physical switches configured with the identical hostname: keep both, with names
                    // that cannot collide, and tell the user which is which.
                    var original = backup.Hostname;
                    var firstName = UniqueHost(DisambiguateHost(duplicateHostDev.Hostname, duplicateHostDev.IpAddress), duplicateHostDev.IpAddress, finalDevices, duplicateHostDev);
                    RenameDevice(duplicateHostDev, firstName);
                    backup.Hostname = UniqueHost(DisambiguateHost(original, backup.ManagementIp), backup.ManagementIp, finalDevices, null);
                    result.Errors.Add(new ValidationError
                    {
                        Category = "Duplicate hostname",
                        Severity = IssueSeverity.Warning,
                        Device = backup.Hostname,
                        Source = string.IsNullOrEmpty(backup.SourceName) ? null : backup.SourceName,
                        Message = $"Two devices are configured as '{original}' ({duplicateHostDev.IpAddress} and {backup.ManagementIp}). " +
                                  $"They are shown as '{firstName}' and '{backup.Hostname}'. Rename one on the device to fix this."
                    });
                }
            }

            if (excelDevice != null)
            {
                matchedExcelDevices.Add(excelDevice);

                // Create the merged device
                var merged = new Device
                {
                    Hostname = string.IsNullOrEmpty(backup.Hostname) ? excelDevice.Hostname : backup.Hostname,
                    IpAddress = !string.IsNullOrEmpty(backup.ManagementIp) ? backup.ManagementIp : excelDevice.IpAddress,
                    Location = string.IsNullOrEmpty(excelDevice.Location) ? "" : excelDevice.Location,
                    Site = !string.IsNullOrEmpty(excelDevice.Site) ? excelDevice.Site : SiteHints.GuessSite(backup.Hostname),
                    StackId = string.IsNullOrEmpty(excelDevice.StackId) ? "" : excelDevice.StackId,
                    SerialNumber = string.IsNullOrEmpty(excelDevice.SerialNumber) ? backup.SerialNumber : excelDevice.SerialNumber,
                    SoftwareVersion = !string.IsNullOrEmpty(backup.SoftwareVersion) ? backup.SoftwareVersion : excelDevice.SoftwareVersion,
                    Model = string.IsNullOrEmpty(excelDevice.Model) ? backup.Model : excelDevice.Model,
                    DeviceType = excelDevice.DeviceType,
                    Vendor = excelDevice.Vendor,
                    Role = excelDevice.Role,
                    IsAp = excelDevice.IsAp || excelDevice.IsApDevice || (backup.Hostname != null && Device.ApHostnameRegex().IsMatch(backup.Hostname)),
                    Interfaces = backup.Interfaces.Select(i => new Interface { Name = i.Name, Description = i.Description, Mode = i.Mode, Vlans = i.Vlans, IsShutdown = i.IsShutdown, Speed = i.Speed, Duplex = i.Duplex }).ToList(),
                    PortChannels = backup.PortChannels.Select(p => new PortChannel { Id = p.Id, Mode = p.Mode, MemberPorts = p.MemberPorts.ToList() }).ToList()
                };

                CheckMismatch(result.Errors, merged.Hostname, "Hostname", excelDevice.Hostname, backup.Hostname, "Backup");
                CheckMismatch(result.Errors, merged.Hostname, "Management IP", excelDevice.IpAddress, backup.ManagementIp, "Backup");
                CheckMismatch(result.Errors, merged.Hostname, "Serial Number", excelDevice.SerialNumber, backup.SerialNumber, "Excel");
                CheckMismatch(result.Errors, merged.Hostname, "Model", excelDevice.Model, backup.Model, "Excel");

                merged.Evidence = [.. excelDevice.Evidence];
                merged.RecordEvidence(backup.SourceDescription);
                RegisterDevice(merged);
            }
            else
            {
                // Orphan Backup (In Backup, not in Excel) — only flag when an Excel inventory was actually provided
                if (hasExcelInventory)
                {
                    result.Errors.Add(new ValidationError { Category = "Missing in Excel", Message = $"Device '{backup.Hostname}' ({backup.ManagementIp}) found in Backup but not in Excel Inventory.", Severity = IssueSeverity.Info, Device = backup.Hostname, Source = string.IsNullOrEmpty(backup.SourceName) ? null : backup.SourceName });
                }

                string site = SiteHints.GuessSite(backup.Hostname);

                bool isApDevice = (backup.Hostname != null && Device.ApHostnameRegex().IsMatch(backup.Hostname)) ||
                                  backup.Model?.Contains("AIR-", StringComparison.OrdinalIgnoreCase) == true ||
                                  backup.Model?.Contains("C91", StringComparison.OrdinalIgnoreCase) == true ||
                                  backup.Model?.Contains("CW91", StringComparison.OrdinalIgnoreCase) == true ||
                                  backup.Model?.Contains("Catalyst Wireless", StringComparison.OrdinalIgnoreCase) == true;

                var newDevice = new Device
                {
                    Hostname = backup.Hostname ?? string.Empty,
                    IpAddress = backup.ManagementIp,
                    Model = backup.Model,
                    SerialNumber = backup.SerialNumber,
                    SoftwareVersion = backup.SoftwareVersion,
                    Site = site,
                    Role = isApDevice ? "AP" : "Unknown",
                    Tier = isApDevice ? 4 : 0,
                    IsAp = isApDevice,
                    StencilKey = isApDevice ? "ap" : null,
                    Interfaces = backup.Interfaces.Select(i => new Interface { Name = i.Name, Description = i.Description, Mode = i.Mode, Vlans = i.Vlans, IsShutdown = i.IsShutdown, Speed = i.Speed, Duplex = i.Duplex }).ToList(),
                    PortChannels = backup.PortChannels.Select(p => new PortChannel { Id = p.Id, Mode = p.Mode, MemberPorts = p.MemberPorts.ToList() }).ToList()
                };
                newDevice.RecordEvidence(backup.SourceDescription);
                RegisterDevice(newDevice);
            }
        }

        // 3. Process Orphan Excel Devices (In Excel, not in Backup)
        foreach (var excelDevice in excelDeviceList)
        {
            token.ThrowIfCancellationRequested();
            if (!matchedExcelDevices.Contains(excelDevice))
            {
                if (hasBackups && excelDevice.Role != "Printer" && !excelDevice.IsAp)
                {
                    result.Errors.Add(new ValidationError { Category = "Missing in Backup", Message = $"Device '{excelDevice.Hostname}' ({excelDevice.IpAddress}) found in Excel but has no Backup.", Severity = IssueSeverity.Info, Device = excelDevice.Hostname });
                }

                RegisterDevice(excelDevice);
            }
        }

        // 4. Pass 2: Process all backup neighbors now that all switches are registered
        var linksByEndpointPair = new Dictionary<(string SrcKey, string DstKey), List<(Link Link, string SrcPortNorm)>>();
        foreach (var backup in backupList)
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(backup.Hostname)) continue;
            var bHostNorm = NormalizeCached(backup.Hostname);
            Device? srcDev = null;
            if (!string.IsNullOrEmpty(bHostNorm) && devicesByExactNorm.TryGetValue(bHostNorm, out var srcMatches) && srcMatches.Count > 0)
            {
                srcDev = srcMatches[0];
            }
            else if (!string.IsNullOrEmpty(backup.ManagementIp))
            {
                finalDevicesByIp.TryGetValue(backup.ManagementIp, out srcDev);
            }

            if (srcDev != null)
            {
                ProcessBackupNeighbors(
                    backup, srcDev, result.Links,
                    finalDevicesByIp, devicesByExactNorm, devicesByPrefix, result.Errors,
                    RegisterDevice, linksByEndpointPair, NormalizeCached, token);
            }
        }

        // 5. Process Links from Excel (Printers and links for devices without backups)
        foreach (var el in excelLinkList)
        {
            token.ThrowIfCancellationRequested();
            var srcNorm = NormalizeCached(el.Source);
            var srcDev = !string.IsNullOrEmpty(srcNorm) && devicesByExactNorm.TryGetValue(srcNorm, out var srcList) && srcList.Count > 0 ? srcList[0] : null;

            var dstNorm = NormalizeCached(el.Destination);
            var dstDev = !string.IsNullOrEmpty(dstNorm) && devicesByExactNorm.TryGetValue(dstNorm, out var dstList) && dstList.Count > 0 ? dstList[0] : null;

            bool keep = false;
            if (dstDev != null && dstDev.Role == "Printer") keep = true;
            else if (srcDev != null && !matchedExcelDevices.Contains(srcDev)) keep = true;

            if (keep)
            {
                el.IsFiber = LinkMediaHelper.DetermineIsFiber(el, srcDev, dstDev);
                result.Links.Add(el);
            }
        }

        result.Devices = finalDevices.Values.ToList();
        return result;
    }

    private void ProcessBackupNeighbors(
        ParsedBackup backup,
        Device sourceDevice,
        List<Link> links,
        Dictionary<string, Device> finalDevicesByIp,
        Dictionary<string, List<Device>> devicesByExactNorm,
        Dictionary<string, List<Device>> devicesByPrefix,
        List<ValidationError> errors,
        Action<Device> registerDevice,
        Dictionary<(string SrcKey, string DstKey), List<(Link Link, string SrcPortNorm)>> linksByEndpointPair,
        Func<string?, string> normalizeCached,
        CancellationToken token)
    {
        var sourceHostKey = HostKey.Of(sourceDevice.Hostname);

        foreach (var n in backup.Neighbors)
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(n.RemoteHostname)) continue;
            n.RemoteHostname = n.RemoteHostname.Trim();
            if (ConfigParser.IsClientEndpoint(n.RemoteHostname, n.RemotePort, n.Platform, n.Capabilities)) continue;

            var dstNorm = normalizeCached(n.RemoteHostname);
            if (string.IsNullOrEmpty(dstNorm)) continue;

            // Check if destination device already exists among known switches by RemoteIp first, then hostname
            finalDevicesByIp.TryGetValue(n.RemoteIp ?? "", out var dstDev);
            devicesByExactNorm.TryGetValue(dstNorm, out var exact);
            if (dstDev != null && exact is { Count: > 0 } && !exact.Contains(dstDev))
            {
                errors.Add(new ValidationError { Category = "Neighbor identity conflict", Device = sourceDevice.Hostname,
                    Message = $"{sourceDevice.Hostname} {n.LocalPort} reports {n.RemoteHostname} at {n.RemoteIp}, which belongs to {dstDev.Hostname}. Review this connection." });
                continue;
            }

            if (dstDev == null)
            {
                var candidates = exact is { Count: > 0 } ? new List<Device>(exact) : new List<Device>();
                if (candidates.Count == 0)
                {
                    if (devicesByPrefix.TryGetValue(dstNorm, out var children))
                        candidates.AddRange(children);
                    for (int i = 1; i < dstNorm.Length; i++)
                        if (dstNorm[i] == '_' && devicesByExactNorm.TryGetValue(dstNorm[..i], out var parents))
                            candidates.AddRange(parents);
                    candidates = candidates.Distinct().ToList();
                }
                if (candidates.Count > 1)
                {
                    var withPort = candidates.Where(d => d.Interfaces.Any(p => PortKey.Same(p.Name, n.RemotePort))).ToList();
                    if (withPort.Count == 1) candidates = withPort;
                    else
                    {
                        errors.Add(new ValidationError { Category = "Ambiguous neighbor", Device = sourceDevice.Hostname,
                            Message = $"{sourceDevice.Hostname} {n.LocalPort} reports {n.RemoteHostname} ({n.RemoteIp}). Possible devices: {string.Join(", ", candidates.Select(d => d.Hostname))}." });
                        continue;
                    }
                }
                dstDev = candidates.FirstOrDefault();
                if (dstDev != null && !string.IsNullOrEmpty(n.RemoteIp) &&
                    !string.IsNullOrEmpty(dstDev.IpAddress) && n.RemoteIp != dstDev.IpAddress)
                    errors.Add(new ValidationError { Category = "Neighbor address mismatch", Device = sourceDevice.Hostname, Severity = IssueSeverity.Info,
                        Message = $"{sourceDevice.Hostname} {n.LocalPort} reports {n.RemoteHostname} at {n.RemoteIp}. Matched {dstDev.Hostname} by name with management IP {dstDev.IpAddress}." });
            }

            if (dstDev == null)
            {
                var cleanName = n.RemoteHostname.IndexOf('.') >= 0
                    ? DomainSuffixRegex().Replace(n.RemoteHostname, "")
                    : n.RemoteHostname;

                bool isAp = n.Platform?.Contains("AIR-", StringComparison.OrdinalIgnoreCase) == true ||
                            n.Platform?.Contains("C91", StringComparison.OrdinalIgnoreCase) == true ||
                            n.Platform?.Contains("CW91", StringComparison.OrdinalIgnoreCase) == true ||
                            n.Platform?.Contains("Catalyst Wireless", StringComparison.OrdinalIgnoreCase) == true ||
                            n.Platform?.Contains("Aironet", StringComparison.OrdinalIgnoreCase) == true ||
                            n.Capabilities?.Contains("Access-Point", StringComparison.OrdinalIgnoreCase) == true ||
                            n.Capabilities?.Contains("Trans-Bridge", StringComparison.OrdinalIgnoreCase) == true ||
                            n.Capabilities?.Contains("WLAN", StringComparison.OrdinalIgnoreCase) == true ||
                            Device.ApHostnameRegex().IsMatch(cleanName);

                dstDev = new Device
                {
                    Hostname = cleanName.Trim(),
                    Role = isAp ? "AP" : "Unknown",
                    Tier = isAp ? 4 : 0,
                    IsAp = isAp,
                    StencilKey = isAp ? "ap" : null,
                    Model = n.Platform,
                    CdpPlatform = n.Platform,
                    CdpCapability = n.Capabilities,
                    Site = sourceDevice.Site,
                    IpAddress = n.RemoteIp
                };
                registerDevice(dstDev);
            }
            else
            {
                if (string.IsNullOrEmpty(dstDev.CdpPlatform) && !string.IsNullOrEmpty(n.Platform))
                    dstDev.CdpPlatform = n.Platform;

                if (string.IsNullOrEmpty(dstDev.CdpCapability) && !string.IsNullOrEmpty(n.Capabilities))
                    dstDev.CdpCapability = n.Capabilities;

                if (string.IsNullOrEmpty(dstDev.Model) && !string.IsNullOrEmpty(n.Platform))
                    dstDev.Model = n.Platform;

                bool isAp = dstDev.IsApDevice ||
                            n.Platform?.Contains("AIR-", StringComparison.OrdinalIgnoreCase) == true ||
                            n.Platform?.Contains("C91", StringComparison.OrdinalIgnoreCase) == true ||
                            n.Platform?.Contains("CW91", StringComparison.OrdinalIgnoreCase) == true ||
                            n.Platform?.Contains("Catalyst Wireless", StringComparison.OrdinalIgnoreCase) == true ||
                            n.Platform?.Contains("Aironet", StringComparison.OrdinalIgnoreCase) == true ||
                            n.Capabilities?.Contains("Access-Point", StringComparison.OrdinalIgnoreCase) == true ||
                            n.Capabilities?.Contains("Trans-Bridge", StringComparison.OrdinalIgnoreCase) == true ||
                            n.Capabilities?.Contains("WLAN", StringComparison.OrdinalIgnoreCase) == true ||
                            Device.ApHostnameRegex().IsMatch(dstDev.Hostname);

                if (isAp && (dstDev.Role is "Unknown" or "Access" || !dstDev.IsAp))
                {
                    dstDev.Role = "AP";
                    dstDev.Tier = 4;
                    dstDev.IsAp = true;
                    dstDev.StencilKey = "ap";
                }
            }

            dstDev.RecordEvidence($"{n.Protocol} neighbor reported by {sourceDevice.Hostname} on {n.LocalPort} as {n.RemoteHostname} ({backup.SourceDescription})");
            var localPortNorm = PortKey.Normalize(n.LocalPort);
            var localPortShort = PortKey.FormatShort(n.LocalPort);
            string? mediaType = null;
            if (backup.InterfaceTransceivers.TryGetValue(n.LocalPort, out var found) ||
                backup.InterfaceTransceivers.TryGetValue(localPortNorm, out found) ||
                backup.InterfaceTransceivers.TryGetValue(localPortShort, out found))
            {
                mediaType = found;
            }

            var remotePort = n.RemotePort;
            if (dstDev.Hostname.StartsWith("SEP", StringComparison.OrdinalIgnoreCase) || dstDev.Role == "IP Phones" || dstDev.Role == "Phone")
            {
                if (remotePort == "1" || remotePort.StartsWith("P1", StringComparison.OrdinalIgnoreCase))
                    remotePort = "Port 1";
            }

            // Prevent duplicate links on the same physical switch port to the same device
            var dstHostKey = HostKey.Of(dstDev.Hostname);
            var pairKey = (sourceHostKey, dstHostKey);
            Link? existingLink = null;
            if (sourceHostKey.Length > 0 && dstHostKey.Length > 0 &&
                linksByEndpointPair.TryGetValue(pairKey, out var pairLinks))
            {
                foreach (var entry in pairLinks)
                {
                    if (PortKey.SameNormalized(entry.SrcPortNorm, localPortNorm))
                    {
                        existingLink = entry.Link;
                        break;
                    }
                }
            }

            if (existingLink != null)
            {
                if (PortKey.Same(existingLink.DestinationInterface, remotePort) || dstDev.Hostname.StartsWith("SEP", StringComparison.OrdinalIgnoreCase))
                {
                    if (existingLink.DestinationInterface == "1" && remotePort == "Port 1")
                        existingLink.DestinationInterface = "Port 1";
                    continue;
                }
            }

            var link = new Link
            {
                Source = sourceDevice.Hostname,
                SourceInterface = n.LocalPort,
                Destination = dstDev.Hostname,
                DestinationInterface = remotePort,
                Description = $"via {n.Protocol}",
                MediaType = mediaType,
                LinkType = (sourceDevice.IsApDevice || dstDev.IsApDevice) ? LinkType.AP : LinkType.Unknown
            };
            link.IsFiber = LinkMediaHelper.DetermineIsFiber(link, sourceDevice, dstDev);
            links.Add(link);

            if (sourceHostKey.Length > 0 && dstHostKey.Length > 0)
            {
                if (!linksByEndpointPair.TryGetValue(pairKey, out var list))
                    linksByEndpointPair[pairKey] = list = new List<(Link, string)>();
                list.Add((link, localPortNorm));
            }
        }
    }

    private void CheckMismatch(List<ValidationError> errors, string deviceName, string fieldName, string? excelValue, string? backupValue, string winner)
    {
        if (string.IsNullOrWhiteSpace(excelValue) || string.IsNullOrWhiteSpace(backupValue)) return;
        if (!string.Equals(excelValue.Trim(), backupValue.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            errors.Add(new ValidationError
            {
                Category = "Excel/Backup Mismatch",
                Device = deviceName,
                Severity = IssueSeverity.Info,
                Message = $"[{deviceName}] {fieldName} mismatch: Excel='{excelValue}', Backup='{backupValue}'. Using {winner}."
            });
        }
    }
}
