using System.Globalization;
using SwitchHandover.Core.Models;

namespace SwitchHandover.Core.Services;

/// <summary>The site in a few numbers, the same on the first page of the PDF and on the Excel cover sheet.</summary>
public sealed record ReportFigures(IReadOnlyList<SwitchDetails> Switches, int AccessPoints, int Ports, int Connected, int Vlans, int Critical, int Warnings)
{
    public static ReportFigures From(IEnumerable<SwitchDetails> switches, IEnumerable<PortCapacitySummary>? capacities,
        IEnumerable<VlanSummary>? vlans, IEnumerable<AuditFinding>? findings)
    {
        var ports = capacities?.ToList() ?? [];
        var audit = findings?.ToList() ?? [];
        int Count(string severity) => audit.Count(f => f.Severity.Equals(severity, StringComparison.OrdinalIgnoreCase));
        // The members of a stack are one switch, and an access point is none.
        var devices = switches.DistinctBy(DeviceKey.Of).ToLookup(DeviceKey.IsAccessPoint);
        return new(devices[false].ToList(), devices[true].Count(),
            ports.Sum(c => c.TotalPhysicalPorts), ports.Sum(c => c.ConnectedUpPorts),
            (vlans ?? []).Select(v => v.VlanId).Distinct().Count(), Count("Critical"), Count("Warning"));
    }

    /// <summary>Number, words below it, and its colour when it needs attention.</summary>
    public IReadOnlyList<(int Value, string Name, string? Color)> Band =>
    [
        (Switches.Count, (Switches.Count == 1 ? "switch" : "switches") + AccessPoints switch
        {
            0 => "",
            1 => ", 1 access point",
            _ => $", {AccessPoints.ToString(CultureInfo.InvariantCulture)} access points"
        }, null),
        (Connected, $"of {Ports.ToString(CultureInfo.InvariantCulture)} ports connected", null),
        (Vlans, Vlans == 1 ? "VLAN" : "VLANs", null),
        (Critical, Critical == 1 ? "critical finding" : "critical findings", Critical > 0 ? "#B91C1C" : null),
        (Warnings, Warnings == 1 ? "warning" : "warnings", Warnings > 0 ? "#B45309" : null)
    ];
}
