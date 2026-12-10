using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
namespace SwitchHandover.Core.Services;

public sealed record CaptureOptions(int Workers = 5, int MaxHops = 8, int MaxDevices = 512, bool Traverse = true, bool IncludeAps = true, string SubnetFilter = "");
public sealed record CaptureResult(List<string> Files, List<string> Errors);
public sealed class BoundedLiveCapture(ICommandSessionFactory factory)
{
    public static readonly string[] SwitchCommands = ["show version", "show inventory", "show idprom backplane", "show env power", "show environment", "show vlan brief", "show ip interface brief", "show interfaces status", "show cdp neighbors detail", "show lldp neighbors detail", "show running-config"];
    public static readonly string[] ApCommands = ["show run", "show interfaces wired 0", "show inventory"];
    public Task<CaptureResult> RunAsync(IEnumerable<string> seeds, DeviceCredentials credentials, string folder, CaptureOptions? options = null, Action<string>? log = null, CancellationToken token = default)
        => RunAsync(seeds, [credentials], folder, options, log, token);

    public async Task<CaptureResult> RunAsync(IEnumerable<string> seeds, IReadOnlyList<DeviceCredentials> credentialsPool, string folder, CaptureOptions? options = null, Action<string>? log = null, CancellationToken token = default)
    {
        options ??= new();
        if (options.Workers is < 1 or > 32 || options.MaxHops is < 0 or > 32 || options.MaxDevices is < 1 or > 2000)
            throw new ArgumentException("Invalid live capture limits.");
        if (credentialsPool == null || credentialsPool.Count == 0)
            throw new ArgumentException("At least one credential profile is required.");
        foreach (var cred in credentialsPool) cred.Validate();
        var first = seeds.Select(s => s.Trim()).Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (first.Length == 0 || first.Length > options.MaxDevices || first.Any(s => s.Any(char.IsWhiteSpace)))
            throw new ArgumentException("Supply valid seed addresses within the device limit.");
        _ = InScope("192.0.2.1", options.SubnetFilter);
        Directory.CreateDirectory(folder);
        var seen = new HashSet<string>(first, StringComparer.OrdinalIgnoreCase);
        var layer = first.Select(ip => (Ip: ip, IsAp: false)).ToList();
        var files = new ConcurrentBag<string>();
        var errors = new ConcurrentBag<string>();
        for (int depth = 0; layer.Count > 0 && depth <= options.MaxHops; depth++)
        {
            token.ThrowIfCancellationRequested();
            var peers = new ConcurrentBag<(string Ip, bool IsAp)>();
            await Parallel.ForEachAsync(layer, new ParallelOptions { MaxDegreeOfParallelism = options.Workers, CancellationToken = token }, async (target, ct) =>
            {
                try
                {
                    await using var session = await ConnectWithFallbackAsync(target.Ip, credentialsPool, ct);
                    var text = new StringBuilder($"Device IP: {target.Ip}\nDevice Type: {(target.IsAp ? "AP" : "Switch")}\nProtocol: SSH\n");
                    var cdp = "";
                    var lldp = "";
                    foreach (var command in target.IsAp ? ApCommands : SwitchCommands)
                    {
                        ct.ThrowIfCancellationRequested();
                        var output = await session.ExecuteAsync(command, ct);
                        if (command == "show cdp neighbors detail")
                            cdp = output;
                        else if (command == "show lldp neighbors detail")
                            lldp = output;
                        text.AppendLine("==============================\nCommand: " + command + "\n==============================");
                        text.AppendLine(output);
                    }
                    var filename = Regex.Replace(session.Hostname + "_" + target.Ip, @"[^A-Za-z0-9_.-]", "_") + ".txt";
                    var path = Path.Combine(folder, filename);
                    await AtomicFile.WriteAsync(path, text.ToString(), ct);
                    files.Add(path);
                    log?.Invoke(target.Ip + ": capture saved.");
                    if (options.Traverse && !target.IsAp)
                    foreach (var p in ParsePeers(cdp + "\n" + lldp))
                    if ((!p.IsAp || options.IncludeAps) && InScope(p.Ip, options.SubnetFilter))
                        peers.Add(p);
                }
                catch (Exception ex) when (!token.IsCancellationRequested) { errors.Add(target.Ip + ": " + ex.GetType().Name + ": " + ex.Message); }
            });
            var next = new List<(string Ip, bool IsAp)>();
            if (depth < options.MaxHops)
            {
                foreach (var p in peers.OrderBy(p => p.Ip))
                {
                    if (seen.Contains(p.Ip))
                        continue;
                    if (seen.Count >= options.MaxDevices)
                    {
                        errors.Add("Discovery device limit reached; additional peers skipped.");
                        break;
                    }
                    seen.Add(p.Ip);
                    next.Add(p);
                }
            }
            layer = next;
        }
        return new(files.Order().ToList(), errors.ToList());
    }

    private async Task<ICommandSession> ConnectWithFallbackAsync(string host, IReadOnlyList<DeviceCredentials> credentialsPool, CancellationToken token)
    {
        Exception? lastAuthFailure = null;
        for (int i = 0; i < credentialsPool.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                return await factory.ConnectAsync(host, credentialsPool[i], new(false), token);
            }
            catch (UnauthorizedAccessException ex) when (i + 1 < credentialsPool.Count)
            {
                lastAuthFailure = ex;
            }
            catch (Renci.SshNet.Common.SshAuthenticationException ex) when (i + 1 < credentialsPool.Count)
            {
                lastAuthFailure = ex;
            }
        }
        throw lastAuthFailure ?? new UnauthorizedAccessException($"All {credentialsPool.Count} credential profile(s) failed for {host}.");
    }
    public static bool IsUsableDiscoveryAddress(string address)
    {
        if (!IPAddress.TryParse(address, out var ip) || ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
            return false;
        var bytes = ip.GetAddressBytes();
        return bytes[0] is > 0 and < 224 && bytes[0] != 127 && !(bytes[0] == 169 && bytes[1] == 254);
    }

    public static IEnumerable<(string Ip, bool IsAp)> ParsePeers(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) yield break;
        var seenIps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1. CDP Detail blocks
        foreach (var block in Regex.Split(text, @"Device[ -]ID:", RegexOptions.IgnoreCase).Skip(1))
        {
            var ip = Regex.Match(block, @"(?:Primary Management Address:\s*(?:IP|IPv4)\s+|(?:IP|IPv4)\s*[Aa]ddress:\s*)((?:\d{1,3}\.){3}\d{1,3})", RegexOptions.IgnoreCase);
            if (!ip.Success) continue;
            string addr = ip.Groups[1].Value.Trim();
            if (!IsUsableDiscoveryAddress(addr)) continue;

            bool isPhone = Regex.IsMatch(block, @"Host Phone|Cisco IP Phone|Polycom|Yealink|Avaya|Mitel|\bATA\d*\b|\bCP-\d|^\s*SEP[0-9A-F]{12}", RegexOptions.IgnoreCase | RegexOptions.Multiline);
            if (isPhone) continue;

            bool isAp = Regex.IsMatch(block, @"WLAN Access Point|AIR-|C91\d|CW91\d|Aironet|CAPWAP", RegexOptions.IgnoreCase);
            bool isEndpoint = Regex.IsMatch(block, @"Capabilities:[^\r\n]*\bHost\b", RegexOptions.IgnoreCase) &&
                              !Regex.IsMatch(block, @"Capabilities:[^\r\n]*\b(Switch|Router)\b", RegexOptions.IgnoreCase);
            if (isEndpoint && !isAp) continue;

            if (!isAp && !Regex.IsMatch(block, @"Capabilities:[^\r\n]*\b(Switch|Router|Trans-Bridge)\b", RegexOptions.IgnoreCase))
                continue;

            if (seenIps.Add(addr))
                yield return (addr, isAp);
        }

        // 2. LLDP Detail blocks
        foreach (var block in Regex.Split(text, @"(?im)^-\s*-{9,}.*$|(?=^[ \t]*(?:Local (?:Intf|Interface|Port id))[ \t]*:)", RegexOptions.Compiled))
        {
            if (string.IsNullOrWhiteSpace(block) || !Regex.IsMatch(block, @"(?im)^[ \t]*(?:System Name|Chassis id)[ \t]*:"))
                continue;

            var mgmt = Regex.Match(block, @"(?im)^[ \t]*Management Address(?:es|\(es\))?[ \t]*:[ \t]*(?:\r?\n[ \t]*)?(?:(?:IP|IPv4)[ \t]*:[ \t]*)?((?:\d{1,3}\.){3}\d{1,3})");
            if (!mgmt.Success) continue;
            string addr = mgmt.Groups[1].Value.Trim();
            if (!IsUsableDiscoveryAddress(addr)) continue;

            string caps = Regex.Match(block, @"(?im)^[ \t]*(?:Enabled|System) Capabilities[ \t]*:[ \t]*([^\r\n]*)").Groups[1].Value;
            string sysDesc = Regex.Match(block, @"(?im)^[ \t]*System Description[ \t]*:[ \t]*([^\r\n]*)").Groups[1].Value;
            string sysName = Regex.Match(block, @"(?im)^[ \t]*System Name[ \t]*:[ \t]*([^\r\n]*)").Groups[1].Value;

            bool isPhone = Regex.IsMatch(caps, @"\b(?:T|Telephone|Phone)\b", RegexOptions.IgnoreCase) ||
                           sysName.TrimStart().StartsWith("SEP", StringComparison.OrdinalIgnoreCase) ||
                           Regex.IsMatch(sysDesc, @"\b(?:IP Phone|Telephone|Polycom|Yealink|Avaya|CP-\d+)\b", RegexOptions.IgnoreCase);
            if (isPhone) continue;

            bool isEndpoint = Regex.IsMatch(caps, @"\b(?:S|Station(?:\s+Only)?|Host)\b", RegexOptions.IgnoreCase) &&
                              !Regex.IsMatch(caps, @"\b(?:B|R|Bridge|Router|W|WLAN)\b", RegexOptions.IgnoreCase);
            if (isEndpoint) continue;

            bool isAp = Regex.IsMatch(caps, @"\b(?:W|WLAN|WLAN Access Point|Access[- ]Point)\b", RegexOptions.IgnoreCase) ||
                        Regex.IsMatch(sysDesc, @"\b(?:AIR-(?:C|S)?AP[\w-]*|C91[\w-]*|CW91[\w-]*|Aironet|CAPWAP)\b", RegexOptions.IgnoreCase);
            bool isSwitchOrRouter = Regex.IsMatch(caps, @"\b(?:B|R|Bridge|Router)\b", RegexOptions.IgnoreCase);
            if (!isAp && !isSwitchOrRouter) continue;

            if (seenIps.Add(addr))
                yield return (addr, isAp);
        }
    }
    public static bool InScope(string address, string filter)
    {
        if (string.IsNullOrWhiteSpace(filter))
            return true;
        filter = filter.Trim();
        if (!filter.Contains('/'))
        {
            if (filter.Any(c => !char.IsDigit(c) && c != '.'))
                throw new ArgumentException("Subnet filter must be IPv4 CIDR or numeric prefix.");
            return filter.EndsWith('.')
                ? address.StartsWith(filter, StringComparison.Ordinal)
                : address.Equals(filter, StringComparison.Ordinal) || address.StartsWith(filter + ".", StringComparison.Ordinal);
        }
        var parts = filter.Split('/');
        if (parts.Length != 2 || !IPAddress.TryParse(parts[0], out var network) || network.GetAddressBytes().Length != 4 || !int.TryParse(parts[1], out var prefix) || prefix is < 0 or > 32)
            throw new ArgumentException("Invalid IPv4 CIDR filter.");
        if (!IPAddress.TryParse(address, out var ip) || ip.GetAddressBytes().Length != 4)
            return false;
        var a = ip.GetAddressBytes();
        var b = network.GetAddressBytes();
        for (int i = 0; i < 4; i++)
        {
            var bits = Math.Clamp(prefix - i * 8, 0, 8);
            var mask = (byte)(255 << (8 - bits));
            if ((a[i] & mask) != (b[i] & mask))
                return false;
        }
        return true;
    }
}
