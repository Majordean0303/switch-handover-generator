using SwitchHandover.Core.Models;
using VisioCreator.Core.Models;

namespace SwitchHandover.Core.Services;

/// <summary>Which rows belong to one device: its hostname, or its capture file when the capture names none.</summary>
static class DeviceKey
{
    public static string Of(SwitchDetails s) => Of(s.Hostname, s.Capture);
    public static string Of(PortMapping p) => Of(p.Hostname, p.Capture);
    public static string Of(SfpInventory s) => Of(s.Hostname, s.Capture);

    public static bool IsAccessPoint(SwitchDetails s) => s.DeviceType.Contains("AP", StringComparison.OrdinalIgnoreCase);

    public static bool Known(string? s) => !string.IsNullOrWhiteSpace(s) && s is not "-" and not "N/A" and not "Unknown";

    // A line break cannot be in a hostname, so a file never matches a device of the same name.
    static string Of(string hostname, string capture) => Known(hostname) ? HostKey.Of(hostname) : "\n" + capture;
}
