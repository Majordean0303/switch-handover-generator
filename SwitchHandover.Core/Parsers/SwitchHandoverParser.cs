using System.Text.RegularExpressions;
using SwitchHandover.Core.Models;

namespace SwitchHandover.Core.Parsers;

public class SwitchHandoverParser
{
    private static readonly Regex SwitchNamePrefixRegex = new(@"^switch\s+\d+\s*-\s*", RegexOptions.Compiled);
    private static readonly Regex NormHuRegex = new(@"^hundredgige|^hun|^hu", RegexOptions.Compiled);
    private static readonly Regex NormFoRegex = new(@"^fortygigabitethernet|^fo", RegexOptions.Compiled);
    private static readonly Regex NormTweRegex = new(@"^twentyfivegige|^twe", RegexOptions.Compiled);
    private static readonly Regex NormTeRegex = new(@"^tengigabitethernet|^ten|^te", RegexOptions.Compiled);
    private static readonly Regex NormFiRegex = new(@"^fivegigabitethernet|^fi", RegexOptions.Compiled);
    private static readonly Regex NormTwRegex = new(@"^twogigabitethernet|^tw(?=\d|\s)", RegexOptions.Compiled);
    private static readonly Regex NormApRegex = new(@"^appgigabitethernet|^ap(?=\d|\s)", RegexOptions.Compiled);
    private static readonly Regex NormGigRegex = new(@"^gigabitethernet|^gig|^gi", RegexOptions.Compiled);
    private static readonly Regex NormFaRegex = new(@"^fastethernet|^fas|^fa", RegexOptions.Compiled);
    private static readonly Regex NormPoRegex = new(@"^port-channel|^po", RegexOptions.Compiled);
    private static readonly Regex NormEthRegex = new(@"^ethernet|^eth", RegexOptions.Compiled);
    private static readonly Regex WhitespaceRegex = new(@"\s+", RegexOptions.Compiled);
    private static readonly Regex CleanHuRegex = new(@"^HundredGigE", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex CleanFoRegex = new(@"^FortyGigabitEthernet", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex CleanTweRegex = new(@"^TwentyFiveGigE", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex CleanTeRegex = new(@"^TenGigabitEthernet", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex CleanFiRegex = new(@"^FiveGigabitEthernet", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex CleanTwRegex = new(@"^TwoGigabitEthernet", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex CleanApRegex = new(@"^AppGigabitEthernet", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex CleanGigRegex = new(@"^GigabitEthernet", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex CleanFaRegex = new(@"^FastEthernet", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex BlockIpAddressRegex = new(@"^\s*ip address\s+(\d+\.\d+\.\d+\.\d+)\b", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex RoutedIpAddressRegex = new(@"^\s*ip address\s+\d+\.\d+\.\d+\.\d+", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex DigitsRegex = new(@"\d+", RegexOptions.Compiled);
    private static readonly Regex CdpDashSplitRegex = new(@"-------------------------", RegexOptions.Compiled);
    private static readonly Regex CdpSummaryDeviceIdRegex = new(@"Device ID:\s*(\S+)", RegexOptions.Compiled);
    private static readonly Regex CdpSummaryIpRegex = new(@"(?:IP|IPv4)\s+address:\s*([\d\.]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex SwitchportModeTrunkRegex = new(@"^\s*switchport mode trunk\b", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex SwitchportTrunkAllowedRegex = new(@"^\s*switchport trunk allowed vlan\b", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex SwitchportTrunkAllowedCaptureRegex = new(@"^\s*switchport trunk allowed vlan\s+(?:add\s+)?([0-9,\-\s]+)", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex SwitchportAccessVlanRegex = new(@"^\s*switchport access vlan\s+(\d+)", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex NoSwitchportRegex = new(@"^\s*no switchport\b", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex InterfaceBlockSplitRegex = new(@"^interface ", RegexOptions.Multiline | RegexOptions.Compiled);
    private static readonly Regex PortChannelHeaderRegex = new(@"^Port-channel\s*(\d+)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex DescriptionLineRegex = new(@"^\s*description\s+(.*)", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex VoiceVlanLineRegex = new(@"^\s*switchport voice vlan\s+(\d+)", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex ChannelGroupLineRegex = new(@"^\s*channel-group\s+(\d+)(?:\s+mode\s+(\S+))?", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex ExplicitSwitchportRegex = new(@"^\s*switchport\s+(?:mode|access|trunk)", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex SpeedLineRegex = new(@"^\s*speed\s+(\S+)", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex DuplexLineRegex = new(@"^\s*duplex\s+(\S+)", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex ShutdownLineRegex = new(@"^\s*shutdown\b", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex DigitsOnlyRegex = new(@"^\d+$", RegexOptions.Compiled);
    private static readonly Regex CdpTablePortRegex = new(@"\b(HundredGigE|Hun|Hu|FortyGigabitEthernet|Fo|TwentyFiveGigE|Twe|Tw|TenGigabitEthernet|Ten|Te|FiveGigabitEthernet|Fi|AppGigabitEthernet|Ap|GigabitEthernet|Gig|Gi|FastEthernet|Fas|Fa|Port|Eth|Ethernet)\s*\d+(?:/\d+)*", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex CdpDetailSplitRegex = new(@"Device ID:", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex CdpLocalInterfaceRegex = new(@"Interface:\s*([^,\r\n]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex CdpRemotePortRegex = new(@"Port ID \(outgoing port\):\s*([^\r\n]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex CdpDetailIpRegex = new(@"(?:IP|IPv4) address:\s*((?:\d{1,3}\.){3}\d{1,3})", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex LldpDetailSplitRegex = new(@"Local Intf:\s*", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex LldpSysNameRegex = new(@"System Name:\s*([^\r\n]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex LldpChassisIdRegex = new(@"Chassis id:\s*([^\r\n]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex LldpPortIdRegex = new(@"Port id:\s*([^\r\n]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex LldpMgmtIpRegex = new(@"(?:Management Address|IP)\s*:\s*(?:\r?\n\s*(?:IP:\s*)?)?((?:\d{1,3}\.){3}\d{1,3})", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex SfpInventoryEntryRegex = new(@"NAME:\s*""([^""]+)"",\s*DESCR:\s*""([^""]+)""(?:\r?\n)*PID:\s*([^,]*?)\s*,\s*VID:\s*([^,]*?)\s*,\s*SN:\s*(.*)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex SfpDescKeywordRegex = new(@"(SFP|QSFP|XFP|Transceiver|GLC-|FET-|BIDI|10G|40G|100G|25G|CWDM|DWDM|1000Base)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex SfpPidKeywordRegex = new(@"(SFP|QSFP|XFP|GLC-|FET-|BIDI|CWDM|DWDM)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex VlanNameLineRegex = new(@"^\s*name\s+(\S+)", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex SviIpMaskRegex = new(@"^\s*ip address\s+(\d+\.\d+\.\d+\.\d+)\s+(\d+\.\d+\.\d+\.\d+)", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex DhcpHelperRegex = new(@"^\s*ip helper-address\s+(\d+\.\d+\.\d+\.\d+)", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex GatewayVipRegex = new(@"^\s*(?:standby|vrrp)(?:\s+\d+)?\s+ip\s+(\d+\.\d+\.\d+\.\d+)", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex PortChannelSummaryIdRegex = new(@"^Po(\d+)(?:\s*\(([^)]+)\))?", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly string _logText;
    private readonly string _location;
    private readonly string _locationType;
    private readonly string? _mgmtVlan;
    private readonly string _hostname;
    private readonly string _mgmtIp;

    public SwitchHandoverParser(string logText, string location = "Unknown", string locationType = "Unknown", string? mgmtVlan = null)
    {
        // Normalize: Strip ANSI codes, normalize line endings
        string cleanedText = Regex.Replace(logText ?? "", @"\x1b\[[0-9;]*m", "");
        _logText = cleanedText.Replace("\r", "").Replace("\\", "");
        _location = location;
        _locationType = locationType;
        _mgmtVlan = mgmtVlan;

        _hostname = ExtractHostname();
        _mgmtIp = ExtractMgmtIp();
    }

    private string ExtractHostname()
    {
        var match = Regex.Match(_logText, @"^\s*hostname\s+(\S+)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        if (match.Success) return match.Groups[1].Value.Trim();

        var uptimeHost = Regex.Match(_logText, @"^\s*([A-Za-z0-9_.\-]+)\s+uptime is\b", RegexOptions.Multiline);
        if (uptimeHost.Success)
        {
            string candidate = uptimeHost.Groups[1].Value.Trim();
            if (!candidate.Equals("Switch", StringComparison.OrdinalIgnoreCase) &&
                !candidate.Equals("System", StringComparison.OrdinalIgnoreCase) &&
                !candidate.Equals("Router", StringComparison.OrdinalIgnoreCase))
            {
                return candidate;
            }
        }

        var promptMatch = Regex.Match(_logText, @"^\s*([A-Za-z0-9_.\-]+)[#>]\s*(?:show|sh|terminal|term)\b", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        if (promptMatch.Success) return promptMatch.Groups[1].Value.Trim();

        return "N/A";
    }

    private string ExtractMgmtIp()
    {
        // 1. Explicit management VLAN if provided
        if (!string.IsNullOrWhiteSpace(_mgmtVlan))
        {
            string cleanVlan = Regex.Replace(_mgmtVlan.Trim(), @"^vlan\s*", "", RegexOptions.IgnoreCase);
            string explicitIp = FindInterfaceIp($"Vlan{cleanVlan}");
            if (explicitIp != "N/A") return explicitIp;
        }

        // 2. Source-interface hint from trap-source / radius / tacacs
        var vlanMatch = Regex.Match(_logText, @"(?:snmp-server trap-source|ip radius source-interface|ip tacacs source-interface)\s+(\S+)", RegexOptions.IgnoreCase);
        if (vlanMatch.Success)
        {
            string hintedIp = FindInterfaceIp(vlanMatch.Groups[1].Value.Trim());
            if (hintedIp != "N/A") return hintedIp;
        }

        // 3. Any interface Vlan<X> block with a valid IPv4 address
        string anyVlanIp = FindInterfaceIp(@"Vlan\d+");
        if (anyVlanIp != "N/A") return anyVlanIp;

        // 4. Fallback to show ip interface brief (Vlan or Mgmt interfaces)
        var briefMatch = Regex.Match(_logText, @"^(?:Vlan\d+|Mgmt\S*|GigabitEthernet0/0|Loopback0|BDI\d+)\s+(\d+\.\d+\.\d+\.\d+)\s+", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        if (briefMatch.Success) return briefMatch.Groups[1].Value.Trim();

        // 5. Fallback to capture header (Device IP: x.x.x.x)
        var headerMatch = Regex.Match(_logText, @"^\s*Device IP:\s*(\d+\.\d+\.\d+\.\d+)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        if (headerMatch.Success) return headerMatch.Groups[1].Value.Trim();

        return "N/A";
    }

    private string FindInterfaceIp(string interfacePattern)
    {
        var blocks = Regex.Matches(_logText, $@"^interface {interfacePattern}\b(.*?)(?=^!|^interface |\z)", RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.IgnoreCase);
        foreach (Match block in blocks)
        {
            var ipMatch = BlockIpAddressRegex.Match(block.Groups[1].Value);
            if (ipMatch.Success) return ipMatch.Groups[1].Value.Trim();
        }
        return "N/A";
    }

    public static string NormalizeIntf(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        string n = name.ToLowerInvariant().Trim();
        n = SwitchNamePrefixRegex.Replace(n, ""); // Strip "Switch 1 - " if present in NAME
        n = NormHuRegex.Replace(n, "hu");
        n = NormFoRegex.Replace(n, "fo");
        n = NormTweRegex.Replace(n, "twe");
        n = NormTeRegex.Replace(n, "te");
        n = NormFiRegex.Replace(n, "fi");
        n = NormTwRegex.Replace(n, "tw");
        n = NormApRegex.Replace(n, "ap");
        n = NormGigRegex.Replace(n, "gig");
        n = NormFaRegex.Replace(n, "fa");
        n = NormPoRegex.Replace(n, "po");
        n = NormEthRegex.Replace(n, "eth");
        return WhitespaceRegex.Replace(n, "");
    }

    public static string FormatCleanPortName(string raw)
    {
        string clean = raw.Trim();
        clean = CleanHuRegex.Replace(clean, "Hu ");
        clean = CleanFoRegex.Replace(clean, "Fo ");
        clean = CleanTweRegex.Replace(clean, "Twe ");
        clean = CleanTeRegex.Replace(clean, "Te ");
        clean = CleanFiRegex.Replace(clean, "Fi ");
        clean = CleanTwRegex.Replace(clean, "Tw ");
        clean = CleanApRegex.Replace(clean, "Ap ");
        clean = CleanGigRegex.Replace(clean, "Gig ");
        clean = CleanFaRegex.Replace(clean, "Fa ");
        return WhitespaceRegex.Replace(clean, " ").Trim();
    }

    private sealed record StackTableRow(string SwitchId, bool IsActive, int Ports, string Model, string SwVersion, string BootMode);

    private Dictionary<string, StackTableRow> ParseStackTable()
    {
        var table = new Dictionary<string, StackTableRow>(StringComparer.OrdinalIgnoreCase);
        var matches = Regex.Matches(
            _logText,
            @"^\s*(\*)?\s*(\d+)\s+(\d+)\s+(\S+)\s+(\S+)(?:\s+\S+)?\s+(INSTALL|BUNDLE)\b",
            RegexOptions.Multiline | RegexOptions.IgnoreCase);

        foreach (Match m in matches)
        {
            string swId = m.Groups[2].Value.Trim();
            bool isActive = m.Groups[1].Success && m.Groups[1].Value == "*";
            int.TryParse(m.Groups[3].Value.Trim(), out int ports);
            string model = m.Groups[4].Value.Trim();
            string swVer = m.Groups[5].Value.Trim();
            string mode = m.Groups[6].Value.Trim().ToUpperInvariant();
            table[swId] = new StackTableRow(swId, isActive, ports, model, swVer, mode);
        }
        return table;
    }

    private List<SwitchDetails> ParseStackMembers()
    {
        var members = new List<SwitchDetails>();
        var seenSns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var pattern = @"Base Ethernet MAC Address\s*:\s*(?<mac>[\w:.]+).{0,1200}?Model Number\s*:\s*(?<model>\S+).{0,1200}?System Serial Number\s*:\s*(?<sn>\S+)";
        try
        {
            var matches = Regex.Matches(_logText, pattern, RegexOptions.Singleline | RegexOptions.IgnoreCase, TimeSpan.FromSeconds(2));
            foreach (Match match in matches)
            {
                string sn = match.Groups["sn"].Value.Trim();
                if (seenSns.Add(sn))
                {
                    members.Add(new SwitchDetails
                    {
                        StackMember = $"Switch {members.Count + 1}",
                        Model = match.Groups["model"].Value.Trim(),
                        SrNo = sn,
                        MacAddress = match.Groups["mac"].Value.Trim()
                    });
                }
            }
        }
        catch (RegexMatchTimeoutException)
        {
        }

        if (members.Count == 0)
        {
            var sn = Regex.Match(_logText, @"System Serial Number\s*:\s*(\S+)");
            if (!sn.Success) sn = Regex.Match(_logText, @"Processor board ID\s+(\S+)");
            var mac = Regex.Match(_logText, @"Base Ethernet MAC Address\s*:\s*([\w:.]+)");
            var model = Regex.Match(_logText, @"Model Number\s*:\s*(\S+)");
            if (!model.Success) model = Regex.Match(_logText, @"^[Cc]isco\s+(\S+)\s+.*?processor", RegexOptions.Multiline);

            members.Add(new SwitchDetails
            {
                StackMember = "Switch 1",
                Model = model.Success ? model.Groups[1].Value.Trim() : "N/A",
                SrNo = sn.Success ? sn.Groups[1].Value.Trim() : "N/A",
                MacAddress = mac.Success ? mac.Groups[1].Value.Trim() : "N/A"
            });
        }

        return members;
    }

    private static readonly Regex PhysicalIntfPattern = new(
        @"^(?:HundredGigE|FortyGigabitEthernet|TwentyFiveGigE|TenGigabitEthernet|FiveGigabitEthernet|TwoGigabitEthernet|AppGigabitEthernet|GigabitEthernet|FastEthernet|Hun|Hu|Fo|Twe|Tw|Ten|Te|Fi|Ap|Gig|Gi|Fas|Fa)\s*(\d+)/\d+(?:/\d+)?$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private Dictionary<string, int> CountAllPortsBySwitch()
    {
        var portCounts = new Dictionary<string, int>();
        var seenPorts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var blocks = InterfaceBlockSplitRegex.Split(_logText);
        for (int i = 1; i < blocks.Length; i++)
        {
            string block = blocks[i].Trim();
            var lines = block.Split('\n');
            string name = lines[0].Trim();

            var match = PhysicalIntfPattern.Match(name);
            if (match.Success)
            {
                string norm = NormalizeIntf(name);
                if (seenPorts.Add(norm))
                {
                    // For 2-tuple interfaces like Gi0/1, assign to Switch 1
                    string rawId = match.Groups[1].Value;
                    string switchId = rawId == "0" ? "1" : rawId;
                    portCounts[switchId] = portCounts.GetValueOrDefault(switchId, 0) + 1;
                }
            }
        }

        // Fallback to show ip interface brief / show interfaces status if running-config interfaces weren't present
        if (portCounts.Count == 0)
        {
            foreach (Match m in Regex.Matches(_logText, @"^([A-Za-z]+\d+/\d+(?:/\d+)?)\s+", RegexOptions.Multiline))
            {
                string name = m.Groups[1].Value.Trim();
                var pm = PhysicalIntfPattern.Match(name);
                if (pm.Success && seenPorts.Add(NormalizeIntf(name)))
                {
                    string rawId = pm.Groups[1].Value;
                    string switchId = rawId == "0" ? "1" : rawId;
                    portCounts[switchId] = portCounts.GetValueOrDefault(switchId, 0) + 1;
                }
            }
        }

        return portCounts;
    }

    private Dictionary<string, int> CountActivePowerSupplies()
    {
        var psCounts = new Dictionary<string, int>();
        bool foundAny = false;

        var matches = Regex.Matches(_logText, @"^(\d+)[A-Z]\s+(?:PWR|C\dK)\S+\s+\S+\s+(?:OK|Good)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        foreach (Match m in matches)
        {
            string swId = m.Groups[1].Value;
            psCounts[swId] = psCounts.GetValueOrDefault(swId, 0) + 1;
            foundAny = true;
        }

        if (!foundAny)
        {
            var fallbackMatches = Regex.Matches(_logText, @"^\s*PS\d+\s+Vout\s+(\d+)\s+GOOD", RegexOptions.Multiline | RegexOptions.IgnoreCase);
            foreach (Match m in fallbackMatches)
            {
                string swId = m.Groups[1].Value;
                psCounts[swId] = psCounts.GetValueOrDefault(swId, 0) + 1;
            }
        }

        return psCounts;
    }

    public List<SwitchDetails> ParseSwitchDetails()
    {
        var portCounts = CountAllPortsBySwitch();
        var psCounts = CountActivePowerSupplies();
        var stackTable = ParseStackTable();
        bool isL3 = Regex.IsMatch(_logText, @"^ip routing\b", RegexOptions.Multiline | RegexOptions.IgnoreCase);

        var uptimeAnchor = Regex.Match(_logText, @"uptime is");
        string firmwareVersion = "N/A";

        if (uptimeAnchor.Success)
        {
            int startIdx = Math.Max(0, uptimeAnchor.Index - 2000);
            string shVerChunk = _logText.Substring(startIdx, uptimeAnchor.Index - startIdx);
            var fwMatch = Regex.Match(shVerChunk, @"Cisco IOS.*?Software.*?Version\s+([A-Za-z0-9\.\(\)]+)", RegexOptions.IgnoreCase);
            if (fwMatch.Success)
            {
                firmwareVersion = fwMatch.Groups[1].Value;
            }
        }

        if (firmwareVersion == "N/A")
        {
            var fwMatch = Regex.Match(_logText, @"Cisco IOS.*?Software.*?Version\s+([A-Za-z0-9\.\(\)]+)", RegexOptions.IgnoreCase);
            if (fwMatch.Success) firmwareVersion = fwMatch.Groups[1].Value;
        }

        var uptimeMatch = Regex.Match(_logText, @"uptime is\s+(.*?)(?:\r|\n|$)");
        var gwMatch = Regex.Match(_logText, @"ip default-gateway (\d+\.\d+\.\d+\.\d+)");
        if (!gwMatch.Success)
        {
            gwMatch = Regex.Match(_logText, @"ip route 0\.0\.0\.0 0\.0\.0\.0 (?:\S+\s+)?(\d+\.\d+\.\d+\.\d+)");
        }

        var ntpServers = new List<string>();
        foreach (Match m in Regex.Matches(_logText, @"^ntp server (?:\S+\s+)?(\d+\.\d+\.\d+\.\d+)", RegexOptions.Multiline))
        {
            if (!ntpServers.Contains(m.Groups[1].Value))
                ntpServers.Add(m.Groups[1].Value);
        }

        var stackMembers = ParseStackMembers();
        var results = new List<SwitchDetails>();

        foreach (var member in stackMembers)
        {
            var swNumMatch = DigitsRegex.Match(member.StackMember);
            string sId = swNumMatch.Success ? swNumMatch.Value : "1";

            stackTable.TryGetValue(sId, out var row);
            int totalPorts = portCounts.GetValueOrDefault(sId, 0);
            if (row is not null && row.Ports > totalPorts)
            {
                totalPorts = row.Ports;
            }

            int psCount = psCounts.GetValueOrDefault(sId, 0);
            string stackRole = stackMembers.Count == 1
                ? "Standalone"
                : (row?.IsActive == true ? "Active" : "Member");
            string bootMode = row?.BootMode ?? "N/A";
            string model = member.Model != "N/A" ? member.Model : (row?.Model ?? "N/A");
            string fw = firmwareVersion != "N/A" ? firmwareVersion : (row?.SwVersion ?? "N/A");

            results.Add(new SwitchDetails
            {
                Location = _location,
                LocationType = _locationType,
                Hostname = _hostname,
                StackMember = member.StackMember,
                StackRole = stackRole,
                IpAddress = _mgmtIp,
                DeviceType = isL3 ? "L3 / Core Switch" : "L2 / Access Switch",
                Make = "Cisco",
                Model = model,
                SrNo = member.SrNo,
                FirmwareVersion = fw,
                BootMode = bootMode,
                Uptime = uptimeMatch.Success ? uptimeMatch.Groups[1].Value.Trim() : "N/A",
                TotalPorts = totalPorts.ToString(),
                MacAddress = member.MacAddress,
                DefaultGateway = gwMatch.Success ? gwMatch.Groups[1].Value : "N/A",
                NtpServer = string.Join(", ", ntpServers),
                ActivePowerSupplies = psCount > 0 ? psCount.ToString() : "1"
            });
        }

        return results;
    }

    public static Dictionary<string, string> ExtractCdpNeighborIps(string rawText)
    {
        var neighborMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var cdpBlocks = CdpDashSplitRegex.Split(rawText);

        foreach (var block in cdpBlocks)
        {
            var deviceMatch = CdpSummaryDeviceIdRegex.Match(block);
            var ipMatch = CdpSummaryIpRegex.Match(block);

            if (deviceMatch.Success && ipMatch.Success)
            {
                string rawHostname = deviceMatch.Groups[1].Value.Trim();
                string ipAddress = ipMatch.Groups[1].Value.Trim();
                neighborMap[rawHostname] = ipAddress;
            }
        }

        return neighborMap;
    }

    private Dictionary<string, string> ExtractPortStates()
    {
        var portStates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match m in Regex.Matches(_logText, @"^([A-Za-z0-9/.\-]+)\s+(?:\S+)\s+(?:\w+)\s+(?:\w+)\s+(up|down|administratively down)", RegexOptions.Multiline | RegexOptions.IgnoreCase))
        {
            portStates[NormalizeIntf(m.Groups[1].Value)] = m.Groups[2].Value.ToLowerInvariant();
        }

        foreach (Match m in Regex.Matches(_logText, @"^(\S+)\s+.*?\s+(connected|notconnect|disabled|err-disabled)\s+\S+", RegexOptions.Multiline | RegexOptions.IgnoreCase))
        {
            string key = NormalizeIntf(m.Groups[1].Value);
            string statusWord = m.Groups[2].Value.ToLowerInvariant();
            portStates[key] = statusWord switch
            {
                "connected" => "up",
                "disabled" => "administratively down",
                "err-disabled" => "err-disabled",
                _ => "down"
            };
        }

        return portStates;
    }

    private static (string Mode, string VlanId) ParseVlanAndModeFromBlock(string block)
    {
        bool isTrunk = SwitchportModeTrunkRegex.IsMatch(block) ||
                       SwitchportTrunkAllowedRegex.IsMatch(block);

        if (isTrunk)
        {
            var allowedParts = new List<string>();
            foreach (Match m in SwitchportTrunkAllowedCaptureRegex.Matches(block))
            {
                string part = m.Groups[1].Value.Trim().Replace(" ", "");
                if (!string.IsNullOrEmpty(part))
                    allowedParts.Add(part);
            }
            string vlanId = allowedParts.Count > 0 ? string.Join(",", allowedParts) : "All";
            return ("Trunk", vlanId);
        }

        var vlanMatch = SwitchportAccessVlanRegex.Match(block);
        if (vlanMatch.Success)
        {
            return ("Access", vlanMatch.Groups[1].Value);
        }

        if (NoSwitchportRegex.IsMatch(block) ||
            RoutedIpAddressRegex.IsMatch(block))
        {
            return ("Routed / L3", "-");
        }

        return ("Access", "1");
    }

    public List<PortMapping> ParsePortMapping(bool returnAll = false)
    {
        var ports = new Dictionary<string, PortMapping>(StringComparer.OrdinalIgnoreCase);
        var portChannelSettings = new Dictionary<string, (string Mode, string VlanId, string Description)>(StringComparer.OrdinalIgnoreCase);
        bool isL3Device = Regex.IsMatch(_logText, @"^ip routing\b", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        string deviceRole = isL3Device ? "Core" : "Access";

        var blocks = InterfaceBlockSplitRegex.Split(_logText);

        // Pass 1: Collect Port-channel logical definitions
        for (int i = 1; i < blocks.Length; i++)
        {
            string block = blocks[i].Trim();
            var lines = block.Split('\n');
            string raw = lines[0].Trim();
            var poMatch = PortChannelHeaderRegex.Match(raw);
            if (poMatch.Success)
            {
                string poId = poMatch.Groups[1].Value;
                var (poMode, poVlan) = ParseVlanAndModeFromBlock(block);
                var descM = DescriptionLineRegex.Match(block);
                string poDesc = descM.Success ? descM.Groups[1].Value.Trim() : "";
                portChannelSettings[poId] = (poMode, poVlan, poDesc);
            }
        }

        // Pass 2: Collect physical interfaces from running-config
        for (int i = 1; i < blocks.Length; i++)
        {
            string block = blocks[i].Trim();
            var lines = block.Split('\n');
            string raw = lines[0].Trim();

            if (raw.Contains("Vlan", StringComparison.OrdinalIgnoreCase) ||
                raw.Contains("Loopback", StringComparison.OrdinalIgnoreCase) ||
                raw.Contains("Port-channel", StringComparison.OrdinalIgnoreCase) ||
                raw.Contains("Null", StringComparison.OrdinalIgnoreCase) ||
                raw.Contains("Tunnel", StringComparison.OrdinalIgnoreCase) ||
                raw.Contains("BDI", StringComparison.OrdinalIgnoreCase) ||
                raw.Contains("Nve", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string desc = "";
            var descMatch = DescriptionLineRegex.Match(block);
            if (descMatch.Success) desc = descMatch.Groups[1].Value.Trim();

            var (mode, vlanId) = ParseVlanAndModeFromBlock(block);

            var voiceMatch = VoiceVlanLineRegex.Match(block);
            string voiceVlan = voiceMatch.Success ? voiceMatch.Groups[1].Value.Trim() : "-";

            var cgMatch = ChannelGroupLineRegex.Match(block);
            string portChannel = "-";
            if (cgMatch.Success)
            {
                string cgId = cgMatch.Groups[1].Value.Trim();
                string cgMode = cgMatch.Groups[2].Success ? cgMatch.Groups[2].Value.Trim() : "";
                portChannel = string.IsNullOrEmpty(cgMode) ? $"Po{cgId}" : $"Po{cgId} ({cgMode})";

                // Inherit Trunk/VLAN settings from Port-channel if member port didn't explicitly declare them
                bool hasExplicitSwitchport = ExplicitSwitchportRegex.IsMatch(block);
                if (!hasExplicitSwitchport && portChannelSettings.TryGetValue(cgId, out var poConfig))
                {
                    mode = poConfig.Mode;
                    vlanId = poConfig.VlanId;
                    if (string.IsNullOrEmpty(desc) && !string.IsNullOrEmpty(poConfig.Description))
                        desc = poConfig.Description;
                }
            }

            var speedMatch = SpeedLineRegex.Match(block);
            string speed = speedMatch.Success ? speedMatch.Groups[1].Value.Trim() : "auto";

            var duplexMatch = DuplexLineRegex.Match(block);
            string duplex = duplexMatch.Success ? duplexMatch.Groups[1].Value.Trim() : "auto";

            bool isShutdown = ShutdownLineRegex.IsMatch(block);

            string clean = FormatCleanPortName(raw);
            string key = NormalizeIntf(raw);

            ports[key] = new PortMapping
            {
                Location = _location,
                LocationType = _locationType,
                DeviceType = deviceRole,
                Hostname = _hostname,
                DeviceIp = _mgmtIp,
                PortNo = clean,
                Description = desc,
                Mode = mode,
                VlanId = vlanId,
                VoiceVlan = voiceVlan,
                PortChannel = portChannel,
                Speed = speed,
                Duplex = duplex,
                State = isShutdown ? "administratively down" : "-",
                NeighbourHostname = "-",
                NeighbourDeviceIp = "-",
                NeighbourPortNo = "-"
            };
        }

        // Port states from show ip interface brief
        foreach (Match m in Regex.Matches(_logText, @"^([A-Za-z0-9/]+)\s+(?:\S+)\s+(?:\w+)\s+(?:\w+)\s+(up|down|administratively down)", RegexOptions.Multiline))
        {
            string rawPort = m.Groups[1].Value.Trim();
            string k = NormalizeIntf(rawPort);
            if (!ports.TryGetValue(k, out var p) && PhysicalIntfPattern.IsMatch(rawPort))
            {
                p = new PortMapping
                {
                    Location = _location,
                    LocationType = _locationType,
                    DeviceType = deviceRole,
                    Hostname = _hostname,
                    DeviceIp = _mgmtIp,
                    PortNo = FormatCleanPortName(rawPort)
                };
                ports[k] = p;
            }
            if (p != null)
            {
                p.State = m.Groups[2].Value;
            }
        }

        // Port states and extended attributes from show interfaces status
        foreach (Match m in Regex.Matches(_logText, @"^(\S+)\s+(.*?)\s+(connected|notconnect|disabled|err-disabled)\s+(\S+)\s+(\S+)\s+(\S+)(?:\s+(.*))?$", RegexOptions.Multiline | RegexOptions.IgnoreCase))
        {
            string rawPort = m.Groups[1].Value.Trim();
            string k = NormalizeIntf(rawPort);
            if (!ports.TryGetValue(k, out var currentPort) && PhysicalIntfPattern.IsMatch(rawPort))
            {
                currentPort = new PortMapping
                {
                    Location = _location,
                    LocationType = _locationType,
                    DeviceType = deviceRole,
                    Hostname = _hostname,
                    DeviceIp = _mgmtIp,
                    PortNo = FormatCleanPortName(rawPort),
                    Description = m.Groups[2].Value.Trim()
                };
                ports[k] = currentPort;
            }

            if (currentPort != null)
            {
                string statusWord = m.Groups[3].Value.ToLowerInvariant();
                currentPort.State = statusWord switch
                {
                    "connected" => "up",
                    "disabled" => "administratively down",
                    "err-disabled" => "err-disabled",
                    _ => "down"
                };
                string statusVlan = m.Groups[4].Value.Trim();
                if (statusVlan.Equals("trunk", StringComparison.OrdinalIgnoreCase) && currentPort.Mode == "Access")
                {
                    currentPort.Mode = "Trunk";
                    if (currentPort.VlanId == "1") currentPort.VlanId = "All";
                }
                else if (statusVlan.Equals("routed", StringComparison.OrdinalIgnoreCase))
                {
                    currentPort.Mode = "Routed / L3";
                    currentPort.VlanId = "-";
                }
                else if (DigitsOnlyRegex.IsMatch(statusVlan) && currentPort.VlanId == "1")
                {
                    currentPort.VlanId = statusVlan;
                }

                currentPort.Duplex = m.Groups[5].Value.Trim();
                currentPort.Speed = m.Groups[6].Value.Trim();
                if (m.Groups[7].Success && !string.IsNullOrWhiteSpace(m.Groups[7].Value))
                {
                    currentPort.MediaType = m.Groups[7].Value.Trim();
                }
            }
        }

        // Simpler show interfaces status fallback when columns are truncated
        foreach (Match m in Regex.Matches(_logText, @"^(\S+)\s+.*?\s+(connected|notconnect|disabled|err-disabled)\s+\S+", RegexOptions.Multiline | RegexOptions.IgnoreCase))
        {
            if (ports.TryGetValue(NormalizeIntf(m.Groups[1].Value), out var currentPort) && currentPort.State == "-")
            {
                string statusWord = m.Groups[2].Value.ToLowerInvariant();
                currentPort.State = statusWord switch
                {
                    "connected" => "up",
                    "disabled" => "administratively down",
                    "err-disabled" => "err-disabled",
                    _ => "down"
                };
            }
        }

        var cdpIpDict = ExtractCdpNeighborIps(_logText);

        var splitLines = _logText.Split('\n');
        bool inCdp = false;
        string prev = "";
        var portPat = CdpTablePortRegex;

        foreach (var line in splitLines)
        {
            if (line.Contains("Device ID") && line.Contains("Local Intrfce"))
            {
                inCdp = true;
                prev = "";
                continue;
            }
            if (inCdp && (line.Contains("#") || line.Contains("Total") || line.Contains("====") || line.Contains("Command:")))
            {
                inCdp = false;
                continue;
            }
            if (inCdp)
            {
                var matches = portPat.Matches(line);
                if (matches.Count > 0)
                {
                    string key = NormalizeIntf(matches[0].Value);
                    if (ports.TryGetValue(key, out var p))
                    {
                        string rawH = line.Substring(0, matches[0].Index).Trim();
                        string neighHost = string.IsNullOrEmpty(rawH) ? prev : rawH;

                        if (!string.IsNullOrEmpty(neighHost))
                        {
                            p.NeighbourHostname = neighHost;
                            if (matches.Count >= 2)
                            {
                                p.NeighbourPortNo = matches[^1].Value.Trim();
                            }
                            else
                            {
                                var tailTokens = line.Substring(matches[0].Index + matches[0].Length).Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                                p.NeighbourPortNo = tailTokens.Length > 0 ? tailTokens[^1].Trim() : matches[0].Value.Trim();
                            }

                            if (cdpIpDict.TryGetValue(neighHost, out var resolvedIp))
                            {
                                p.NeighbourDeviceIp = resolvedIp;
                            }
                        }
                    }
                }
            }
            prev = line.Trim();
        }

        // Live captures use detail output; retain the summary parser for old files.
        foreach (var block in CdpDetailSplitRegex.Split(_logText).Skip(1))
        {
            var host = block.Split(['\r', '\n'])[0].Trim();
            var local = CdpLocalInterfaceRegex.Match(block);
            var remote = CdpRemotePortRegex.Match(block);
            var ip = CdpDetailIpRegex.Match(block);
            if (local.Success && ports.TryGetValue(NormalizeIntf(local.Groups[1].Value.Trim()), out var port))
            {
                port.NeighbourHostname = host;
                port.NeighbourPortNo = remote.Success ? remote.Groups[1].Value.Trim() : port.NeighbourPortNo;
                if (ip.Success)
                {
                    port.NeighbourDeviceIp = ip.Groups[1].Value;
                }
                else if (port.NeighbourDeviceIp == "-" && cdpIpDict.TryGetValue(host, out var dictIp))
                {
                    port.NeighbourDeviceIp = dictIp;
                }
            }
        }

        // LLDP detail fallback for non-Cisco or LLDP-only neighbors
        foreach (var block in LldpDetailSplitRegex.Split(_logText).Skip(1))
        {
            var localIntf = block.Split(['\r', '\n'])[0].Trim();
            string key = NormalizeIntf(localIntf);
            if (!ports.TryGetValue(key, out var port) || port.NeighbourHostname != "-")
                continue;

            var sysName = LldpSysNameRegex.Match(block);
            var chassisId = LldpChassisIdRegex.Match(block);
            var portId = LldpPortIdRegex.Match(block);
            var mgmtIp = LldpMgmtIpRegex.Match(block);

            string host = sysName.Success ? sysName.Groups[1].Value.Trim() : (chassisId.Success ? chassisId.Groups[1].Value.Trim() : "");
            if (!string.IsNullOrWhiteSpace(host) && !host.Equals("- not advertised", StringComparison.OrdinalIgnoreCase))
            {
                port.NeighbourHostname = host;
                if (portId.Success && !portId.Groups[1].Value.Contains("not advertised", StringComparison.OrdinalIgnoreCase))
                    port.NeighbourPortNo = portId.Groups[1].Value.Trim();
                if (mgmtIp.Success)
                    port.NeighbourDeviceIp = mgmtIp.Groups[1].Value.Trim();
            }
        }

        if (returnAll)
        {
            return ports.Values.ToList();
        }

        return ports.Values.Where(p => p.NeighbourHostname != "-").ToList();
    }

    public List<SfpInventory> ParseSfpInventory()
    {
        var sfps = new List<SfpInventory>();
        var portStates = ExtractPortStates();

        foreach (Match match in SfpInventoryEntryRegex.Matches(_logText))
        {
            string name = match.Groups[1].Value.Trim();
            string desc = match.Groups[2].Value.Trim();
            string pid = match.Groups[3].Value.Trim();
            string sn = match.Groups[5].Value.Trim();
            if (string.IsNullOrWhiteSpace(sn)) sn = "N/A";

            if (SfpDescKeywordRegex.IsMatch(desc) ||
                SfpPidKeywordRegex.IsMatch(pid))
            {
                string k = NormalizeIntf(name);
                string state = portStates.GetValueOrDefault(k, "unknown");
                string inUse = state == "up" ? "Yes" : (state is "down" or "administratively down" or "err-disabled" ? "No" : "Unknown");

                sfps.Add(new SfpInventory
                {
                    Location = _location,
                    LocationType = _locationType,
                    Hostname = _hostname,
                    DeviceIp = _mgmtIp,
                    Interface = name,
                    Description = desc,
                    Pid = pid,
                    SerialNumber = sn,
                    InUse = inUse
                });
            }
        }

        return sfps;
    }

    public List<VlanSummary> ParseVlans()
    {
        var vlans = new Dictionary<string, VlanSummary>(StringComparer.OrdinalIgnoreCase);

        // 1. Parse L2 VLAN definitions in running-config
        foreach (Match m in Regex.Matches(_logText, @"^vlan\s+(\d+)\s*\n((?:\s+.*\n?)*)", RegexOptions.Multiline))
        {
            string id = m.Groups[1].Value.Trim();
            string body = m.Groups[2].Value;
            var nameM = VlanNameLineRegex.Match(body);
            vlans[id] = new VlanSummary
            {
                Location = _location,
                Hostname = _hostname,
                DeviceIp = _mgmtIp,
                VlanId = id,
                VlanName = nameM.Success ? nameM.Groups[1].Value.Trim() : $"VLAN{id.PadLeft(4, '0')}"
            };
        }

        // 2. Parse show vlan brief lines if present
        foreach (Match m in Regex.Matches(_logText, @"^\s*(\d+)\s+(\S+)\s+(?:active|act/unsup|suspended)\b", RegexOptions.Multiline | RegexOptions.IgnoreCase))
        {
            string id = m.Groups[1].Value.Trim();
            string name = m.Groups[2].Value.Trim();
            if (!vlans.TryGetValue(id, out var v))
            {
                vlans[id] = new VlanSummary
                {
                    Location = _location,
                    Hostname = _hostname,
                    DeviceIp = _mgmtIp,
                    VlanId = id,
                    VlanName = name
                };
            }
            else if (v.VlanName == "-" || v.VlanName.StartsWith("VLAN0"))
            {
                v.VlanName = name;
            }
        }

        // 3. Parse SVI states from show ip interface brief
        var sviStates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Regex.Matches(_logText, @"^Vlan(\d+)\s+\S+\s+\w+\s+\w+\s+(up|down|administratively down)\s+(\S+)", RegexOptions.Multiline | RegexOptions.IgnoreCase))
        {
            sviStates[m.Groups[1].Value.Trim()] = m.Groups[2].Value.Trim().ToLowerInvariant();
        }

        // 4. Parse interface Vlan<X> SVI blocks
        var blocks = Regex.Matches(_logText, @"^interface Vlan(\d+)\b(.*?)(?=^!|^interface |\z)", RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.IgnoreCase);
        foreach (Match b in blocks)
        {
            string id = b.Groups[1].Value.Trim();
            string body = b.Groups[2].Value;

            if (!vlans.TryGetValue(id, out var v))
            {
                v = new VlanSummary
                {
                    Location = _location,
                    Hostname = _hostname,
                    DeviceIp = _mgmtIp,
                    VlanId = id,
                    VlanName = $"VLAN{id.PadLeft(4, '0')}"
                };
                vlans[id] = v;
            }

            var descM = DescriptionLineRegex.Match(body);
            if (descM.Success && (v.VlanName == "-" || v.VlanName.StartsWith("VLAN")))
            {
                v.VlanName = descM.Groups[1].Value.Trim();
            }

            var ipM = SviIpMaskRegex.Match(body);
            if (ipM.Success)
            {
                v.SviIpAddress = ipM.Groups[1].Value.Trim();
                v.SubnetMask = ipM.Groups[2].Value.Trim();
            }

            var helpers = DhcpHelperRegex.Matches(body)
                               .Select(hm => hm.Groups[1].Value.Trim())
                               .Distinct()
                               .ToList();
            if (helpers.Count > 0)
            {
                v.DhcpHelpers = string.Join(", ", helpers);
            }

            var vipM = GatewayVipRegex.Match(body);
            if (vipM.Success)
            {
                v.GatewayVip = vipM.Groups[1].Value.Trim();
            }

            bool isShutdown = ShutdownLineRegex.IsMatch(body);
            v.SviState = sviStates.TryGetValue(id, out var st) ? st : (isShutdown ? "administratively down" : "up");
        }

        return vlans.Values
                    .OrderBy(v => int.TryParse(v.VlanId, out int n) ? n : int.MaxValue)
                    .ToList();
    }

    public List<PortChannelSummary> ParsePortChannels(IEnumerable<PortMapping>? allPorts = null)
    {
        var portList = (allPorts ?? ParsePortMapping(true)).ToList();
        var bundles = new Dictionary<string, PortChannelSummary>(StringComparer.OrdinalIgnoreCase);

        var blocks = InterfaceBlockSplitRegex.Split(_logText);
        for (int i = 1; i < blocks.Length; i++)
        {
            string block = blocks[i].Trim();
            string raw = block.Split('\n')[0].Trim();
            var poMatch = PortChannelHeaderRegex.Match(raw);
            if (poMatch.Success)
            {
                string id = poMatch.Groups[1].Value;
                var (mode, vlanId) = ParseVlanAndModeFromBlock(block);
                bundles[id] = new PortChannelSummary
                {
                    Location = _location,
                    Hostname = _hostname,
                    DeviceIp = _mgmtIp,
                    BundleId = $"Po{id}",
                    Mode = mode,
                    VlanId = vlanId
                };
            }
        }

        foreach (var p in portList.Where(p => p.PortChannel != "-"))
        {
            var m = PortChannelSummaryIdRegex.Match(p.PortChannel);
            if (!m.Success) continue;
            string id = m.Groups[1].Value;
            string proto = m.Groups[2].Success ? m.Groups[2].Value : "on";

            if (!bundles.TryGetValue(id, out var summary))
            {
                summary = new PortChannelSummary
                {
                    Location = _location,
                    Hostname = _hostname,
                    DeviceIp = _mgmtIp,
                    BundleId = $"Po{id}",
                    Mode = p.Mode,
                    VlanId = p.VlanId
                };
                bundles[id] = summary;
            }

            if (summary.ProtocolMode == "-")
            {
                summary.ProtocolMode = proto;
            }

            summary.MemberPorts = string.IsNullOrEmpty(summary.MemberPorts)
                ? p.PortNo
                : $"{summary.MemberPorts}, {p.PortNo}";
            summary.MemberCount++;

            if (summary.PeerHostname == "-" && p.NeighbourHostname != "-")
            {
                summary.PeerHostname = p.NeighbourHostname;
            }
        }

        return bundles.Values
                      .OrderBy(b => int.TryParse(b.BundleId.AsSpan(2), out int n) ? n : int.MaxValue)
                      .ToList();
    }
}
