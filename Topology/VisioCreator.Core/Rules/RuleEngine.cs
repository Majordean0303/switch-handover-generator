using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using VisioCreator.Core.Models;
using VisioCreator.Core.Reconciliation;

namespace VisioCreator.Core.Rules;

public class ClassificationRule
{
    public string RuleName { get; set; } = string.Empty;
    public int Priority { get; set; }

    // Conditions
    public string? HostnameRegex { get; set; }
    public string? ModelContains { get; set; }
    public string? CdpPlatformContains { get; set; }
    public string? CdpCapability { get; set; }
    public string? InterfaceDescriptionContains { get; set; }
    public int? MinLinkCount { get; set; }
    public int? MaxLinkCount { get; set; }

    // Outcomes
    public string Role { get; set; } = "Unknown";
    public int Tier { get; set; }
    public string? StencilKey { get; set; }
    public bool IsAp { get; set; }
    public bool IsExternal { get; set; }
}

public class RuleProfile
{
    public List<ClassificationRule> Rules { get; set; } = new();
    public string? CustomStencilPath { get; set; }
    public Dictionary<string, string> RoleToMasterMap { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> RoleToPngPathMap { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public DiagramLabelOptions LabelOptions { get; set; } = new();
    public bool UsePngStencilsOnCanvas { get; set; }

    public static Dictionary<string, string> GetDefaultRoleToMasterMap() => new(StringComparer.OrdinalIgnoreCase)
    {
        ["Core"] = "Core Switch",
        ["Distribution"] = "Distribution Switch",
        ["Access"] = "Access Switch",
        ["Router"] = "Router",
        ["Firewall"] = "Firewall",
        ["AP"] = "Access Point",
        ["Printer"] = "Printer",
        ["Phone"] = "IP Phone",
        ["Server"] = "Server",
        ["External"] = "External Device"
    };

    public static RuleProfile GetDefault()
    {
        return new RuleProfile
        {
            CustomStencilPath = string.Empty,
            RoleToMasterMap = GetDefaultRoleToMasterMap(),
            Rules = new List<ClassificationRule>
            {
                new ClassificationRule { RuleName = "Core Switch", Priority = 10, HostnameRegex = @"(?i)[-_]CORE[-_]|_CSW|^CORE[-_]", Role = "Core", Tier = 1, StencilKey = "core_switch" },
                new ClassificationRule { RuleName = "Distribution Switch", Priority = 20, HostnameRegex = @"(?i)-DIST-|_DIST_|^DIST[-_]", Role = "Distribution", Tier = 2, StencilKey = "dist_switch" },

                new ClassificationRule { RuleName = "Router by MikroTik Platform", Priority = 25, CdpPlatformContains = "MikroTik", Role = "Router", Tier = 1, StencilKey = "router" },
                new ClassificationRule { RuleName = "Router by MikroTik Name", Priority = 26, HostnameRegex = @"(?i)MikroTik", Role = "Router", Tier = 1, StencilKey = "router" },

                new ClassificationRule { RuleName = "Access Switch", Priority = 30, HostnameRegex = @"(?i)-ACCESS-|-ACC-|_ASW|_ACCESS_|^ACCESS[-_]|^ACC[-_]", Role = "Access", Tier = 3, StencilKey = "access_switch" },

                // Before the access point rules, because controllers share the "AIR-" prefix.
                new ClassificationRule { RuleName = "WLC by AIR-CT Model", Priority = 38, ModelContains = "AIR-CT", Role = "Distribution", Tier = 2, StencilKey = "wlc" },
                new ClassificationRule { RuleName = "WLC by AIR-CT Platform", Priority = 39, CdpPlatformContains = "AIR-CT", Role = "Distribution", Tier = 2, StencilKey = "wlc" },
                new ClassificationRule { RuleName = "WLC by AIR-WLC Platform", Priority = 39, CdpPlatformContains = "AIR-WLC", Role = "Distribution", Tier = 2, StencilKey = "wlc" },
                new ClassificationRule { RuleName = "WLC by AIR-WLC Model", Priority = 38, ModelContains = "AIR-WLC", Role = "Distribution", Tier = 2, StencilKey = "wlc" },
                new ClassificationRule { RuleName = "AP by Model", Priority = 40, ModelContains = "AIR-", Role = "AP", Tier = 4, StencilKey = "ap", IsAp = true },
                new ClassificationRule { RuleName = "AP by CDP Platform", Priority = 41, CdpPlatformContains = "AIR-", Role = "AP", Tier = 4, StencilKey = "ap", IsAp = true },
                new ClassificationRule { RuleName = "AP by C91 Platform", Priority = 42, CdpPlatformContains = "C91", Role = "AP", Tier = 4, StencilKey = "ap", IsAp = true },
                new ClassificationRule { RuleName = "AP by C91 Model", Priority = 42, ModelContains = "C91", Role = "AP", Tier = 4, StencilKey = "ap", IsAp = true },
                new ClassificationRule { RuleName = "AP by CW91 Model", Priority = 42, ModelContains = "CW91", Role = "AP", Tier = 4, StencilKey = "ap", IsAp = true },
                new ClassificationRule { RuleName = "AP by CW91 Platform", Priority = 42, CdpPlatformContains = "CW91", Role = "AP", Tier = 4, StencilKey = "ap", IsAp = true },
                new ClassificationRule { RuleName = "AP by Catalyst Wireless", Priority = 42, ModelContains = "Catalyst Wireless", Role = "AP", Tier = 4, StencilKey = "ap", IsAp = true },
                new ClassificationRule { RuleName = "AP by Catalyst Wireless Platform", Priority = 42, CdpPlatformContains = "Catalyst Wireless", Role = "AP", Tier = 4, StencilKey = "ap", IsAp = true },
                new ClassificationRule { RuleName = "AP by Aironet", Priority = 42, ModelContains = "Aironet", Role = "AP", Tier = 4, StencilKey = "ap", IsAp = true },
                new ClassificationRule { RuleName = "AP by CDP Capability", Priority = 43, CdpCapability = "WLAN Access Point", Role = "AP", Tier = 4, StencilKey = "ap", IsAp = true },
                new ClassificationRule { RuleName = "AP by Trans-Bridge Capability", Priority = 44, CdpCapability = "Trans-Bridge", Role = "AP", Tier = 4, StencilKey = "ap", IsAp = true },
                new ClassificationRule { RuleName = "AP by WLAN Capability", Priority = 45, CdpCapability = "WLAN", Role = "AP", Tier = 4, StencilKey = "ap", IsAp = true },
                new ClassificationRule { RuleName = "AP by Hostname Pattern", Priority = 46, HostnameRegex = @"(?i)RuckusAP|(?:^|[-_])(?:AP|WAP)(?:[-_\d]|$)|[-_](?:AP|WAP)\b|\b(?:AP|WAP)\d+", Role = "AP", Tier = 4, StencilKey = "ap", IsAp = true },

                new ClassificationRule { RuleName = "Router by Name", Priority = 50, HostnameRegex = @"(?i)-RT-|_RT|_WAN|WAN", Role = "Router", Tier = 1, StencilKey = "router" },
                new ClassificationRule { RuleName = "Router by ISR Model", Priority = 51, ModelContains = "ISR", Role = "Router", Tier = 1, StencilKey = "router" },
                new ClassificationRule { RuleName = "Router by ASR Model", Priority = 52, ModelContains = "ASR", Role = "Router", Tier = 1, StencilKey = "router" },
                new ClassificationRule { RuleName = "Router by C8000 Model", Priority = 53, ModelContains = "C8", Role = "Router", Tier = 1, StencilKey = "router" },

                new ClassificationRule { RuleName = "Firewall by FortiGate Model", Priority = 54, ModelContains = "FortiGate", Role = "Firewall", Tier = 1, StencilKey = "firewall" },
                new ClassificationRule { RuleName = "Firewall by FortiGate Platform", Priority = 54, CdpPlatformContains = "FortiGate", Role = "Firewall", Tier = 1, StencilKey = "firewall" },
                new ClassificationRule { RuleName = "Firewall by FG Model", Priority = 54, ModelContains = "FG-", Role = "Firewall", Tier = 1, StencilKey = "firewall" },
                new ClassificationRule { RuleName = "Firewall by FG Prefix", Priority = 54, ModelContains = "FG200", Role = "Firewall", Tier = 1, StencilKey = "firewall" },
                new ClassificationRule { RuleName = "Firewall by Name", Priority = 55, HostnameRegex = @"(?i)[-_]FW[-_]|[-_]FW$|^FW[-_]|Firewall|FortiGate|FortiFW|(?:\b|_)(?:Primary|Secondary)(?:\.|\b|_)", Role = "Firewall", Tier = 1, StencilKey = "firewall" },
                new ClassificationRule { RuleName = "Firewall by ASA Model", Priority = 56, ModelContains = "ASA", Role = "Firewall", Tier = 1, StencilKey = "firewall" },
                new ClassificationRule { RuleName = "Firewall by FPR Model", Priority = 57, ModelContains = "FPR", Role = "Firewall", Tier = 1, StencilKey = "firewall" },

                // Switch Models
                new ClassificationRule { RuleName = "Core Switch by C9500/C9600/Nexus Model", Priority = 58, ModelContains = "C9500", Role = "Core", Tier = 1, StencilKey = "core_switch" },
                new ClassificationRule { RuleName = "Core Switch by C9600 Model", Priority = 58, ModelContains = "C9600", Role = "Core", Tier = 1, StencilKey = "core_switch" },
                new ClassificationRule { RuleName = "Core Switch by Nexus N9K Model", Priority = 58, ModelContains = "N9K", Role = "Core", Tier = 1, StencilKey = "core_switch" },
                new ClassificationRule { RuleName = "Distribution Switch by C9400 Model", Priority = 59, ModelContains = "C9400", Role = "Distribution", Tier = 2, StencilKey = "dist_switch" },
                new ClassificationRule { RuleName = "Distribution Switch by C3850 Model", Priority = 59, ModelContains = "C3850", Role = "Distribution", Tier = 2, StencilKey = "dist_switch" },
                new ClassificationRule { RuleName = "Switch by C1000 Model", Priority = 60, ModelContains = "C1000", Role = "Access", Tier = 3, StencilKey = "access_switch" },
                new ClassificationRule { RuleName = "Switch by CBS Model", Priority = 61, ModelContains = "CBS", Role = "Access", Tier = 3, StencilKey = "access_switch" },
                new ClassificationRule { RuleName = "Switch by SG350 Model", Priority = 62, ModelContains = "SG350", Role = "Access", Tier = 3, StencilKey = "access_switch" },
                new ClassificationRule { RuleName = "Switch by C2960 Model", Priority = 63, ModelContains = "C2960", Role = "Access", Tier = 3, StencilKey = "access_switch" },
                new ClassificationRule { RuleName = "Switch by C9200 Model", Priority = 64, ModelContains = "C9200", Role = "Access", Tier = 3, StencilKey = "access_switch" },
                new ClassificationRule { RuleName = "Switch by C9300 Model", Priority = 65, ModelContains = "C9300", Role = "Distribution", Tier = 2, StencilKey = "dist_switch" },
                new ClassificationRule { RuleName = "Switch by C3650/C3750/C3560 Model", Priority = 66, ModelContains = "C3650", Role = "Access", Tier = 3, StencilKey = "access_switch" },
                new ClassificationRule { RuleName = "Switch by C3750 Model", Priority = 66, ModelContains = "C3750", Role = "Access", Tier = 3, StencilKey = "access_switch" },
                new ClassificationRule { RuleName = "Switch by C3560 Model", Priority = 66, ModelContains = "C3560", Role = "Access", Tier = 3, StencilKey = "access_switch" },

                // IP Phones
                new ClassificationRule { RuleName = "IP Phone by Yealink A30", Priority = 69, HostnameRegex = @"(?i)^A\d{2}$|^MeetingBar|^Yealink", Role = "Phone", Tier = 5, StencilKey = "ip_phone", IsExternal = false },
                new ClassificationRule { RuleName = "IP Phone by Model A30", Priority = 69, ModelContains = "A30", Role = "Phone", Tier = 5, StencilKey = "ip_phone", IsExternal = false },
                new ClassificationRule { RuleName = "IP Phone by Hostname", Priority = 70, HostnameRegex = @"(?i)^SEP[0-9A-F]{12}$|^ATA|^CIP-", Role = "Phone", Tier = 5, StencilKey = "ip_phone", IsExternal = false },
                new ClassificationRule { RuleName = "IP Phone by Model", Priority = 71, ModelContains = "IP Phone", Role = "Phone", Tier = 5, StencilKey = "ip_phone", IsExternal = false },
                new ClassificationRule { RuleName = "IP Phone by CP Model", Priority = 72, ModelContains = "CP-", Role = "Phone", Tier = 5, StencilKey = "ip_phone", IsExternal = false },
                new ClassificationRule { RuleName = "IP Phone by Capability", Priority = 73, CdpCapability = "Host Phone", Role = "Phone", Tier = 5, StencilKey = "ip_phone", IsExternal = false },
                new ClassificationRule { RuleName = "IP Phone by LLDP Telephone", Priority = 73, CdpCapability = "Telephone", Role = "Phone", Tier = 5, StencilKey = "ip_phone", IsExternal = false },

                // Cambium RF
                new ClassificationRule { RuleName = "Cambium RF", Priority = 74, HostnameRegex = @"(?i)450i|450b|^NP\d+", Role = "External", Tier = 5, StencilKey = "rf_bridge", IsExternal = true },

                // WLC
                new ClassificationRule { RuleName = "WLC by Name", Priority = 75, HostnameRegex = @"(?i)WLC", Role = "Distribution", Tier = 2, StencilKey = "wlc" },
                new ClassificationRule { RuleName = "Server Switch by Name", Priority = 85, HostnameRegex = @"(?i)Server[-_]SW", Role = "Distribution", Tier = 2, StencilKey = "dist_switch" },
                new ClassificationRule { RuleName = "Server by Hostname", Priority = 86, HostnameRegex = @"(?i)[-_]PRX[-_]|[-_]ESXi|[-_]SRV|[-_]Server", Role = "Server", Tier = 4, StencilKey = "server" },
                new ClassificationRule { RuleName = "Endpoint Workstation by Hostname", Priority = 87, HostnameRegex = @"(?i)^DESKTOP-|^LAPTOP-|^KOND-|^OPUD-|^OPUL-|^K0N-", Role = "External", Tier = 5, StencilKey = "external", IsExternal = true },

                // Fallback for switches that end in _SW or -SW but lack ACCESS/DIST
                new ClassificationRule { RuleName = "Generic Switch by Name", Priority = 90, HostnameRegex = @"(?i)[-_]SW$|[-_]SW[-_]|[-_]Switch|^SW[-_]", Role = "Access", Tier = 3, StencilKey = "access_switch" },
                new ClassificationRule { RuleName = "Switch by Default Name", Priority = 91, HostnameRegex = @"(?i)^switch[0-9a-f]{4,6}$", Role = "Access", Tier = 3, StencilKey = "access_switch" },
                new ClassificationRule { RuleName = "Field Switch by Name", Priority = 92, HostnameRegex = @"(?i)petrolpump|Field-Sub-Switch", Role = "Access", Tier = 3, StencilKey = "access_switch" },
                new ClassificationRule { RuleName = "WAN Edge Router", Priority = 93, HostnameRegex = @"(?i)_NUAGAON$", Role = "Router", Tier = 1, StencilKey = "router" },
                new ClassificationRule { RuleName = "External Provider Hand-off", Priority = 95, HostnameRegex = @"(?i)\.tatacommunications\.com$", Role = "External", Tier = 5, StencilKey = "router", IsExternal = true },

                // fallback Access switch for remaining standard switches
                new ClassificationRule { RuleName = "Access Switch by Capability", Priority = 100, CdpCapability = "Switch", Role = "Access", Tier = 3, StencilKey = "access_switch" }
            }
        };
    }

    public void SaveToFile(string path)
    {
        var options = new JsonSerializerOptions { WriteIndented = true };
        File.WriteAllText(path, JsonSerializer.Serialize(this, options));
    }

    public static RuleProfile LoadFromFile(string path)
    {
        if (!File.Exists(path)) return GetDefault();
        var content = File.ReadAllText(path);
        return JsonSerializer.Deserialize<RuleProfile>(content) ?? GetDefault();
    }
}

public class RuleEngine
{
    private readonly List<(ClassificationRule Rule, Regex? HostnamePattern)> _rules;

    public RuleEngine(RuleProfile profile)
    {
        _rules = profile.Rules
            .OrderBy(r => r.Priority)
            .Select(r => (
                Rule: r,
                HostnamePattern: string.IsNullOrEmpty(r.HostnameRegex)
                    ? null
                    : new Regex(r.HostnameRegex, RegexOptions.Compiled | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250))))
            .ToList();
    }

    public void ClassifyTopology(ReconciledTopology topology) =>
        ClassifyTopology(topology, CancellationToken.None);

    public void ClassifyTopology(ReconciledTopology topology, CancellationToken token)
    {
        // Calculate links per device for link count conditions
        var linkCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var neighborMap = new Dictionary<string, List<Link>>(StringComparer.OrdinalIgnoreCase);
        var deviceByHostname = new Dictionary<string, Device>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in topology.Devices)
        {
            if (!string.IsNullOrEmpty(d.Hostname))
                deviceByHostname.TryAdd(d.Hostname, d);
        }

        foreach (var link in topology.Links)
        {
            if (!linkCounts.ContainsKey(link.Source)) linkCounts[link.Source] = 0;
            if (!linkCounts.ContainsKey(link.Destination)) linkCounts[link.Destination] = 0;
            linkCounts[link.Source]++;
            linkCounts[link.Destination]++;

            if (!neighborMap.ContainsKey(link.Destination)) neighborMap[link.Destination] = new List<Link>();
            neighborMap[link.Destination].Add(link);
        }

        foreach (var device in topology.Devices)
        {
            token.ThrowIfCancellationRequested();
            if (device.Role == "Printer" || device.IsManualRole) continue; // Keep printer assigned in previous module

            var cdpPlatform = device.CdpPlatform ?? "";
            var cdpCapability = device.CdpCapability ?? "";
            var model = device.Model ?? "";
            var hostname = device.Hostname ?? "";

            var matched = false;

            foreach (var (rule, hostnamePattern) in _rules)
            {
                if (!rule.IsAp && device.IsApDevice && (rule.Role is "Core" or "Distribution" or "Access" or "Router" or "Firewall"))
                {
                    continue;
                }

                bool matches = true;

                if (hostnamePattern is not null && !hostnamePattern.IsMatch(hostname)) matches = false;
                if (matches && !string.IsNullOrEmpty(rule.ModelContains) && !model.Contains(rule.ModelContains, StringComparison.OrdinalIgnoreCase)) matches = false;
                if (matches && !string.IsNullOrEmpty(rule.CdpPlatformContains) && !cdpPlatform.Contains(rule.CdpPlatformContains, StringComparison.OrdinalIgnoreCase)) matches = false;
                if (matches && !string.IsNullOrEmpty(rule.CdpCapability) && !cdpCapability.Contains(rule.CdpCapability, StringComparison.OrdinalIgnoreCase)) matches = false;

                if (matches && !string.IsNullOrEmpty(rule.InterfaceDescriptionContains))
                {
                    bool descMatch = false;

                    if (device.Interfaces.Any(i => i.Description.Contains(rule.InterfaceDescriptionContains, StringComparison.OrdinalIgnoreCase)))
                        descMatch = true;

                    if (!descMatch && neighborMap.TryGetValue(hostname, out var uplinks))
                    {
                        foreach (var l in uplinks)
                        {
                            if (deviceByHostname.TryGetValue(l.Source, out var parentDev))
                            {
                                var parentInt = parentDev.Interfaces.FirstOrDefault(i => PortKey.Same(i.Name, l.SourceInterface));
                                if (parentInt != null && parentInt.Description.Contains(rule.InterfaceDescriptionContains, StringComparison.OrdinalIgnoreCase))
                                {
                                    descMatch = true;
                                    break;
                                }
                            }
                        }
                    }
                    if (!descMatch) matches = false;
                }

                if (matches)
                {
                    var lCount = linkCounts.GetValueOrDefault(hostname, 0);
                    if (rule.MinLinkCount.HasValue && lCount < rule.MinLinkCount.Value) matches = false;
                    if (rule.MaxLinkCount.HasValue && lCount > rule.MaxLinkCount.Value) matches = false;
                }

                if (matches)
                {
                    device.Role = rule.Role;
                    device.Tier = rule.Tier;
                    device.StencilKey = rule.StencilKey;
                    device.IsAp = rule.IsAp;
                    device.IsExternal = rule.IsExternal;
                    matched = true;
                    break; // First match wins
                }
            }

            if (!matched)
            {
                if (device.IsAp || device.Role is "AP" or "Campus AP" or "Access Point" || device.IsApDevice)
                {
                    device.Role = "AP";
                    device.Tier = 4;
                    device.StencilKey = "ap";
                    device.IsAp = true;
                }
                else if (string.IsNullOrEmpty(device.Role) || device.Role == "Unknown")
                {
                    device.Role = "Unknown";
                }
                else if (device.Tier <= 0)
                {
                    device.Tier = device.Role.Contains("Core", StringComparison.OrdinalIgnoreCase) || device.Role.Contains("Router", StringComparison.OrdinalIgnoreCase) ? 1 :
                                  device.Role.Contains("Dist", StringComparison.OrdinalIgnoreCase) || device.Role.Contains("WLC", StringComparison.OrdinalIgnoreCase) ? 2 :
                                  device.Role.Contains("Access", StringComparison.OrdinalIgnoreCase) ? 3 : 4;
                }
            }
        }

        // 4. Post-process: Leaf (AP, Printer, External endpoints) Parent matching
        // Each leaf records its parent switch and port
        var firstUplinkByDstNorm = new Dictionary<string, Link>(StringComparer.Ordinal);
        foreach (var l in topology.Links)
        {
            if (string.IsNullOrWhiteSpace(l.Destination)) continue;
            var dstNorm = DataReconciler.NormalizeHostname(l.Destination);
            if (!string.IsNullOrEmpty(dstNorm))
                firstUplinkByDstNorm.TryAdd(dstNorm, l);
        }

        foreach (var device in topology.Devices)
        {
            if (!device.IsAp && !device.IsApDevice && device.Role != "Printer" && !device.IsExternal) continue;
            Link? uplink = null;
            if (neighborMap.TryGetValue(device.Hostname, out var directLinks) && directLinks.Count > 0)
            {
                uplink = directLinks[0];
            }
            else
            {
                var devNorm = DataReconciler.NormalizeHostname(device.Hostname);
                if (!string.IsNullOrEmpty(devNorm))
                    firstUplinkByDstNorm.TryGetValue(devNorm, out uplink);
            }

            if (uplink != null)
            {
                device.ParentSwitch = uplink.Source;
                device.ParentPort = uplink.SourceInterface;
            }
        }
    }
}
