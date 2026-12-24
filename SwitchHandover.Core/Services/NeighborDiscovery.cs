using System.Net;
using System.Text.RegularExpressions;

namespace SwitchHandover.Core.Services;

/// <summary>A CDP or LLDP neighbour observed in live capture output.</summary>
public sealed class DiscoveredNeighbor
{
    public string DeviceName { get; set; } = "";
    public string IpAddress { get; set; } = "";
    public string Platform { get; set; } = "";
    public string Capabilities { get; set; } = "";
    public string LocalPort { get; set; } = "";
    public string RemotePort { get; set; } = "";
    public bool IsLldp { get; set; }
    public bool HasCapabilities { get; set; }
    public bool IsAp { get; set; }
    public bool IsPhone { get; set; }
    public bool IsEndpoint { get; set; }
    public bool IsNetworkDevice { get; set; }
}

/// <summary>
/// CDP/LLDP neighbour parsing and classification, kept in line with Bulk Switch Backup's discovery engine.
/// Explicit capability TLVs take precedence over model hints; phones and endpoints are never crawled.
/// </summary>
public static class NeighborDiscovery
{
    private static readonly Regex DeviceIdRegex = new(@"Device[ -]ID:\s*([^\r\n]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex PlatformRegex = new(@"Platform:\s*([^,\r\n]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex CapabilitiesRegex = new(@"Capabilities:\s*([^\r\n]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex CdpIpRegex = new(@"(?:Entry address\(es\):|Management address\(es\):)[\s\S]*?(?:IP|IPv4)\s*[Aa]ddress:\s*([0-9]+\.[0-9]+\.[0-9]+\.[0-9]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex FallbackIpRegex = new(@"\b(?:IP|IPv4)(?:\s+address\s*:|\s*:|\s+)\s*([0-9]+\.[0-9]+\.[0-9]+\.[0-9]+)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex PrimaryManagementIpRegex = new(@"(?im)^[ \t]*Primary Management Address:\s*(?:IP|IPv4)\s+([0-9]+\.[0-9]+\.[0-9]+\.[0-9]+)\b", RegexOptions.Compiled);
    private static readonly Regex CdpDetailBlocksRegex = new(@"(?im)^\s*-{15,}\s*$|(?=^[ \t]*Device[ -]ID:)", RegexOptions.Compiled);
    private static readonly Regex LocalInterfaceRegex = new(@"Interface:\s*([^,\r\n]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex RemotePortIdRegex = new(@"Port ID \(outgoing port\):\s*([^\r\n]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex LldpDetailBlocksRegex = new(@"(?im)^-\s*-{9,}.*$|(?=^[ \t]*(?:Local (?:Intf|Interface|Port id))[ \t]*:)", RegexOptions.Compiled);
    private static readonly Regex LldpEnabledCapabilitiesRegex = new(@"(?im)^[ \t]*Enabled Capabilities[ \t]*:[ \t]*([^\r\n]*)", RegexOptions.Compiled);
    private static readonly Regex LldpSystemDescriptionRegex = new(@"(?ims)^[ \t]*System Description[ \t]*:[ \t]*(.*?)(?=^[ \t]*(?:Time remaining|System Capabilities|Enabled Capabilities|Management Address|Auto Negotiation|Physical media|Vlan ID|Port id|Port Description|System Name)[^\r\n]*:|\z)", RegexOptions.Compiled);
    private static readonly Regex LldpManagementAddressRegex = new(@"(?im)^[ \t]*Management Address(?:es|\(es\))?[ \t]*:[ \t]*(?:\r?\n[ \t]*)?(?:(?:IP|IPv4)[ \t]*:[ \t]*)?([0-9]+\.[0-9]+\.[0-9]+\.[0-9]+)", RegexOptions.Compiled);
    private static readonly Regex LldpSystemCapabilitiesHeaderRegex = new(@"(?im)^[ \t]*System Capabilities[ \t]*:", RegexOptions.Compiled);
    private static readonly Regex LldpPhoneCapRegex = new(@"\b(?:T|Telephone|Phone)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex CdpPhoneCapRegex = new(@"\b(?:P|Phone)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex PhoneModelRegex = new(@"\b(?:IP Phone|Telephone|ATA\d*|CP-\d+)\b|Polycom|Yealink|Avaya|Mitel", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex LldpEndpointCapRegex = new(@"\b(?:S|Station(?:\s+Only)?|Host)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex CdpEndpointCapRegex = new(@"\b(?:H|Host)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex EndpointModelRegex = new(@"\b(?:Windows|VMware|ESXi|Hyper-V|Printer|Print Server|IP Camera)\b|^Linux\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex LldpSwitchRouterCapRegex = new(@"\b(?:B|R|Bridge|Router)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex CdpSwitchRouterCapRegex = new(@"\b(?:S|R|Switch|Router)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex LldpApCapRegex = new(@"\b(?:W|WLAN|WLAN Access Point|Access[- ]Point)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex CdpApCapRegex = new(@"\b(?:W|T|Access[- ]Point|Trans[- ]?Bridge)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex ControllerModelRegex = new(@"\b(?:AIR-CT[\w-]*|C9800[\w-]*|Wireless Controller)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex ApModelRegex = new(@"\b(?:AIR-(?:C|S)?AP[\w-]*|C91[\w-]*|CW91[\w-]*|AP[123456]G[\w-]*|Aironet|CAPWAP)\b|WLAN Access Point", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex SwitchModelRegex = new(@"\b(?:C(?:29|35|36|37|38|45|65|92|93|94|95|96)\d{2}[\w-]*|WS-C[\w-]+|N[3579]K-[\w-]+)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex RejectedRegex = new(
        @"(?im)^\s*(?:%\s*)?(?:Error\s*:?\s*)?(?:Invalid (?:input|command|parameter)|Unrecognized command|Unknown command|Incomplete command|Ambiguous command|Incorrect usage|Syntax error|Command (?:not found|not supported|not authorized|authorization failed)|Permission denied|Access denied|Authorization failed|Insufficient privileges)\b|(?im)^\s*%\s*(?:Invalid|Error|Unrecognized|Unknown|Incomplete|Ambiguous)",
        RegexOptions.Compiled);

    /// <summary>True when a device rejected the command (invalid input, not supported, authorization).</summary>
    public static bool IsRejected(string output) => !string.IsNullOrEmpty(output) && RejectedRegex.IsMatch(output);

    public static bool IsUsableDiscoveryAddress(string address)
    {
        if (!IPAddress.TryParse(address, out var ip) || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
            return false;
        var bytes = ip.GetAddressBytes();
        return bytes[0] is > 0 and < 224 && bytes[0] != 127 && !(bytes[0] == 169 && bytes[1] == 254);
    }

    private static readonly Regex WlcIdentityRegex = new(@"\b(?:C9800[\w-]*|Catalyst\s*9800)\b|AireOS|Cisco Controller|Wireless Controller", RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.Compiled);
    private static readonly Regex ApIdentityRegex = new(@"\b(?:AP[1236]G\d*|C[123]\d00-(?:K9W7|K9W8)|AIR-(?:AP|CAP|LAP)[\w-]+)\b|Cisco.*Aironet|AP-COS|\bC91[0-9]{2}[A-Z-]*\b", RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.Compiled);
    private static readonly Regex RouterIdentityRegex = new(@"\b(?:ISR[\s-]*\d{4}|ASR[\s-]*\d{3,4}|C8[1235]\d{2}|C11\d{2}|CSR1000V|ISRG2|CGR[\s-]*\d{3,4}|CISCO(?:18|19|28|29|38|39)\d{2})[\w/-]*\b", RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.Compiled);
    private static readonly Regex SwitchIdentityRegex = new(@"NX-OS|Nexus Operating System|\b(?:CBS[23]\d\d|SG[235]\d\d|SF[235]\d\d)[\w-]*\b|Cisco Small Business|\bC1000[\w-]*\b|Catalyst", RegexOptions.IgnoreCase | RegexOptions.Multiline | RegexOptions.Compiled);
    private static readonly Regex CdpHostPhoneRegex = new(@"Host Phone|Cisco IP Phone", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex LldpSystemNameFieldRegex = new(@"(?im)^[ \t]*(?:System Name)[ \t]*:[ \t]*([^\r\n]*)", RegexOptions.Compiled);
    private static readonly Regex LldpChassisIdFieldRegex = new(@"(?im)^[ \t]*(?:Chassis id)[ \t]*:[ \t]*([^\r\n]*)", RegexOptions.Compiled);
    private static readonly Regex LldpSystemCapsFieldRegex = new(@"(?im)^[ \t]*(?:System Capabilities)[ \t]*:[ \t]*([^\r\n]*)", RegexOptions.Compiled);
    private static readonly Regex LldpLocalPortFieldRegex = new(@"(?im)^[ \t]*(?:Local Intf|Local Interface|Local Port id)[ \t]*:[ \t]*([^\r\n]*)", RegexOptions.Compiled);
    private static readonly Regex LldpRemotePortFieldRegex = new(@"(?im)^[ \t]*(?:Port id)[ \t]*:[ \t]*([^\r\n]*)", RegexOptions.Compiled);

    /// <summary>Cisco platform kind from a CDP platform string or LLDP system description: Switch, Router, WLC, AP or null.</summary>
    public static string? RecognizeKind(string identity)
    {
        if (string.IsNullOrWhiteSpace(identity)) return null;
        if (WlcIdentityRegex.IsMatch(identity)) return "WLC";
        if (ApIdentityRegex.IsMatch(identity)) return "AP";
        if (RouterIdentityRegex.IsMatch(identity)) return "Router";
        if (SwitchIdentityRegex.IsMatch(identity) || SwitchModelRegex.IsMatch(identity)) return "Switch";
        return null;
    }

    /// <summary>Parses CDP detail and LLDP detail output into one de-duplicated neighbour list.</summary>
    public static List<DiscoveredNeighbor> Parse(string cdpDetail, string lldpDetail) =>
        Combine(ParseCdpDetail(cdpDetail), ParseLldpDetail(lldpDetail));

    public static List<DiscoveredNeighbor> ParseCdpDetail(string output)
    {
        var list = new List<DiscoveredNeighbor>();
        if (string.IsNullOrWhiteSpace(output) || IsRejected(output)) return list;
        foreach (var block in CdpDetailBlocksRegex.Split(output))
        {
            if (string.IsNullOrWhiteSpace(block)) continue;
            var n = new DiscoveredNeighbor();
            var dev = DeviceIdRegex.Match(block);
            if (dev.Success) n.DeviceName = dev.Groups[1].Value.Trim().Split('.')[0];
            if (string.IsNullOrWhiteSpace(n.DeviceName)) continue;

            var ip = PrimaryManagementIpRegex.Match(block);
            if (!ip.Success) ip = CdpIpRegex.Match(block);
            if (!ip.Success) ip = FallbackIpRegex.Match(block);
            if (ip.Success) n.IpAddress = ip.Groups[1].Value.Trim();

            var platform = PlatformRegex.Match(block);
            if (platform.Success) n.Platform = platform.Groups[1].Value.Trim();
            var caps = CapabilitiesRegex.Match(block);
            if (caps.Success) n.Capabilities = caps.Groups[1].Value.Trim();
            var local = LocalInterfaceRegex.Match(block);
            if (local.Success) n.LocalPort = local.Groups[1].Value.Trim();
            var remote = RemotePortIdRegex.Match(block);
            if (remote.Success) n.RemotePort = remote.Groups[1].Value.Trim();
            // CDP has no separate "host phone" TLV; IOS reports it inside capabilities.
            if (CdpHostPhoneRegex.IsMatch(block)) n.IsPhone = true;
            Classify(n);
            list.Add(n);
        }
        return list;
    }

    public static List<DiscoveredNeighbor> ParseLldpDetail(string output)
    {
        var list = new List<DiscoveredNeighbor>();
        if (string.IsNullOrWhiteSpace(output) || IsRejected(output)) return list;
        // Cisco IOS uses dashed separators and Local Intf; NX-OS uses Local Port id.
        // Some releases omit separators, so local-interface headers also delimit records.
        foreach (string block in LldpDetailBlocksRegex.Split(output))
        {
            string name = LldpSystemNameFieldRegex.Match(block).Groups[1].Value.Trim();
            if (string.IsNullOrWhiteSpace(name) || name.Equals("not advertised", StringComparison.OrdinalIgnoreCase))
                name = LldpChassisIdFieldRegex.Match(block).Groups[1].Value.Trim();
            if (string.IsNullOrWhiteSpace(name)) continue;
            var enabled = LldpEnabledCapabilitiesRegex.Match(block);
            var description = LldpSystemDescriptionRegex.Match(block);
            string ip = LldpManagementAddressRegex.Match(block).Groups[1].Value;
            var n = new DiscoveredNeighbor
            {
                DeviceName = name,
                IpAddress = IsUsableDiscoveryAddress(ip) ? IPAddress.Parse(ip).ToString() : "",
                Platform = description.Groups[1].Value.Trim(),
                Capabilities = enabled.Success ? enabled.Groups[1].Value.Trim() : LldpSystemCapsFieldRegex.Match(block).Groups[1].Value.Trim(),
                HasCapabilities = enabled.Success || LldpSystemCapabilitiesHeaderRegex.IsMatch(block),
                IsLldp = true,
                LocalPort = LldpLocalPortFieldRegex.Match(block).Groups[1].Value.Trim(),
                RemotePort = LldpRemotePortFieldRegex.Match(block).Groups[1].Value.Trim()
            };
            Classify(n);
            list.Add(n);
        }
        return list;
    }

    private static void Classify(DiscoveredNeighbor n)
    {
        // LLDP: B=bridge, R=router, W=WLAN AP, T=telephone, S=station.
        // CDP: S=switch, R=router, T=transparent bridge, P=phone, H=host.
        bool phone = n.IsLldp ? LldpPhoneCapRegex.IsMatch(n.Capabilities) : CdpPhoneCapRegex.IsMatch(n.Capabilities);
        n.IsPhone |= phone || n.DeviceName.StartsWith("SEP", StringComparison.OrdinalIgnoreCase) || PhoneModelRegex.IsMatch(n.Platform);
        bool endpoint = n.IsLldp ? LldpEndpointCapRegex.IsMatch(n.Capabilities) : CdpEndpointCapRegex.IsMatch(n.Capabilities);
        n.IsEndpoint = n.IsPhone || endpoint || EndpointModelRegex.IsMatch(n.Platform);
        if (n.IsEndpoint) { n.IsAp = false; n.IsNetworkDevice = false; return; }

        bool switchOrRouter = n.IsLldp ? LldpSwitchRouterCapRegex.IsMatch(n.Capabilities) : CdpSwitchRouterCapRegex.IsMatch(n.Capabilities);
        bool ap = n.IsLldp ? LldpApCapRegex.IsMatch(n.Capabilities) : CdpApCapRegex.IsMatch(n.Capabilities);
        bool controller = ControllerModelRegex.IsMatch(n.Platform);
        bool apModel = ApModelRegex.IsMatch(n.Platform);
        string? kind = RecognizeKind(n.Platform);
        bool networkModel = controller || apModel || kind != null || SwitchModelRegex.IsMatch(n.Platform);
        // Explicit enabled/system capabilities take precedence over model hints.
        // With no capability TLV, a recognized OS/model is the conservative fallback.
        bool capabilitiesPresent = n.HasCapabilities || !string.IsNullOrWhiteSpace(n.Capabilities);
        bool knownSwitch = kind is "Switch" or "Router";
        n.IsAp = !controller && !knownSwitch && (ap || (!capabilitiesPresent && apModel));
        n.IsNetworkDevice = ap || switchOrRouter || (!capabilitiesPresent && networkModel);
    }

    private static List<DiscoveredNeighbor> Combine(params List<DiscoveredNeighbor>[] sources)
    {
        var list = new List<DiscoveredNeighbor>();
        foreach (var n in sources.SelectMany(s => s))
        {
            var existing = list.FirstOrDefault(x =>
                (SameHost(x.DeviceName, n.DeviceName) &&
                    (!IsUsableDiscoveryAddress(x.IpAddress) || !IsUsableDiscoveryAddress(n.IpAddress) || x.IpAddress == n.IpAddress)) ||
                (IsUsableDiscoveryAddress(n.IpAddress) && x.IpAddress == n.IpAddress));
            if (existing == null) { list.Add(n); continue; }
            if (!IsUsableDiscoveryAddress(existing.IpAddress) && IsUsableDiscoveryAddress(n.IpAddress)) existing.IpAddress = n.IpAddress;
            if ((string.IsNullOrEmpty(existing.Platform) || (RecognizeKind(existing.Platform) == null && RecognizeKind(n.Platform) != null)) &&
                !string.IsNullOrEmpty(n.Platform)) existing.Platform = n.Platform;
            if (string.IsNullOrEmpty(existing.LocalPort)) existing.LocalPort = n.LocalPort;
            if (string.IsNullOrEmpty(existing.RemotePort)) existing.RemotePort = n.RemotePort;
            existing.IsPhone |= n.IsPhone;
            existing.IsEndpoint |= n.IsEndpoint;
            existing.IsNetworkDevice |= n.IsNetworkDevice;
            existing.IsAp = !existing.IsEndpoint && (existing.IsAp || n.IsAp);
            if (RecognizeKind(existing.Platform) is "Switch" or "Router") existing.IsAp = false;
        }
        return list;
    }

    /// <summary>Hostname comparison ignoring case, domain suffix and a trailing "(serial)".</summary>
    public static bool SameHost(string? a, string? b)
    {
        static string Key(string? h)
        {
            if (string.IsNullOrWhiteSpace(h)) return "";
            h = h.Trim();
            int paren = h.IndexOf('(');
            if (paren > 0) h = h[..paren];
            int dot = h.IndexOf('.');
            if (dot > 0 && !char.IsDigit(h[0])) h = h[..dot];
            return h.ToUpperInvariant();
        }
        var ka = Key(a);
        return ka.Length > 0 && ka == Key(b);
    }
}

/// <summary>Read-only command policy shared with Bulk Switch Backup: configuration and write commands never reach a device.</summary>
public static class ReadOnlyCommandPolicy
{
    private static readonly Regex ConfigPushCommandRegex = new(@"^(?:conf(?:ig(?:ure)?)?|system-view|set|delete|commit|save|write|copy|reload|reboot|erase|debug|clear|reset|format)(?:\s|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static bool IsConfigurationPushCommand(string command)
    {
        if (string.IsNullOrWhiteSpace(command)) return false;
        string cmd = command.Trim();
        // Terminal paging commands that share a configuration keyword are allowed.
        if (cmd.Equals("config paging disable", StringComparison.OrdinalIgnoreCase) ||
            cmd.Equals("config paging enable", StringComparison.OrdinalIgnoreCase) ||
            cmd.Equals("set cli screen-length 0", StringComparison.OrdinalIgnoreCase)) return false;
        return ConfigPushCommandRegex.IsMatch(cmd);
    }
}
