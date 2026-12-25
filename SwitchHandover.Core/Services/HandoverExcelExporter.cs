using System.Text;
using ClosedXML.Excel;
using SwitchHandover.Core.Models;

namespace SwitchHandover.Core.Services;

public static class HandoverExcelExporter
{
    private static readonly string[] SwitchCols =
    [
        "Location", "Location Type", "Hostname", "Stack Member",
        "IP Address", "Device Type", "Make", "Model", "Sr No.",
        "Firmware Version", "Uptime", "Total Ports", "MAC Address",
        "Default Gateway", "NTP Server", "Active Power Supplies"
    ];

    private static readonly string[] PortCols =
    [
        "Location", "Location Type", "Device Type", "Hostname", "Device IP",
        "Port No.", "Description", "State", "Mode", "VLAN ID",
        "Neighbour Hostname", "Neighbour Device IP", "Neighbour Port No."
    ];

    private static readonly string[] SfpCols =
    [
        "Location", "Location Type", "Hostname", "Device IP", "Interface",
        "Description", "PID", "Serial Number", "In Use"
    ];

    private static readonly string[] VlanCols =
    [
        "Location", "Hostname", "Device IP", "VLAN ID", "VLAN Name",
        "SVI IP Address", "Subnet Mask", "SVI State", "Gateway VIP", "DHCP Helpers"
    ];

    private static readonly string[] CapacityCols =
    [
        "Location", "Hostname", "Device IP", "Model", "Total Physical Ports",
        "Connected (Up)", "Free (Down)", "Admin Down", "Err-Disabled",
        "Access Ports", "Trunk Ports", "Routed Ports", "Total SFPs", "Active SFPs", "Utilization %"
    ];

    private static readonly string[] PortChannelCols =
    [
        "Location", "Hostname", "Device IP", "Bundle ID", "Protocol Mode",
        "Mode", "VLAN ID", "Member Ports", "Member Count", "Peer Hostname"
    ];

    private static readonly string[] AuditCols =
    [
        "Severity", "Category", "Hostname", "Device IP", "Target", "Finding", "Recommendation"
    ];

    public static void ExportExcel(
        string filePath,
        string exportType, // "switches", "ports", "both", "full"
        IEnumerable<SwitchDetails> switchDetails,
        IEnumerable<PortMapping> portMappings,
        IEnumerable<SfpInventory>? sfps = null,
        IEnumerable<PortMapping>? completePorts = null,
        IEnumerable<VlanSummary>? vlans = null,
        IEnumerable<PortCapacitySummary>? capacities = null,
        IEnumerable<PortChannelSummary>? portChannels = null,
        IEnumerable<AuditFinding>? auditFindings = null,
        ReportBranding? branding = null)
    {
        using var workbook = new XLWorkbook();

        if (exportType is "switches" or "both" or "full")
        {
            var ws = workbook.Worksheets.Add("Switch Details");
            WriteHeaders(ws, SwitchCols);

            int r = 2;
            foreach (var item in switchDetails)
            {
                ws.Cell(r, 1).SetValue(item.Location);
                ws.Cell(r, 2).SetValue(item.LocationType);
                ws.Cell(r, 3).SetValue(item.Hostname);
                ws.Cell(r, 4).SetValue(item.StackMember);
                ws.Cell(r, 5).SetValue(item.IpAddress);
                ws.Cell(r, 6).SetValue(item.DeviceType);
                ws.Cell(r, 7).SetValue(item.Make);
                ws.Cell(r, 8).SetValue(item.Model);
                ws.Cell(r, 9).SetValue(item.SrNo);
                ws.Cell(r, 10).SetValue(item.FirmwareVersion);
                ws.Cell(r, 11).SetValue(item.Uptime);
                ws.Cell(r, 12).SetValue(item.TotalPorts);
                ws.Cell(r, 13).SetValue(item.MacAddress);
                ws.Cell(r, 14).SetValue(item.DefaultGateway);
                ws.Cell(r, 15).SetValue(item.NtpServer);
                ws.Cell(r, 16).SetValue(item.ActivePowerSupplies);
                r++;
            }
            FormatWorksheet(ws, SwitchCols.Length, r - 1);
        }

        if (exportType is "ports" or "both" or "full")
        {
            var ws = workbook.Worksheets.Add("Port Mapping");
            WriteHeaders(ws, PortCols);

            int r = 2;
            foreach (var item in portMappings)
            {
                WritePortRow(ws, r, item);
                r++;
            }
            FormatWorksheet(ws, PortCols.Length, r - 1);
        }

        if (exportType is "both" or "full")
        {
            var sfpList = sfps?.ToList();
            if (sfpList != null && sfpList.Count > 0)
            {
                var ws = workbook.Worksheets.Add("SFP Inventory");
                WriteHeaders(ws, SfpCols);

                int r = 2;
                foreach (var item in sfpList)
                {
                    ws.Cell(r, 1).SetValue(item.Location);
                    ws.Cell(r, 2).SetValue(item.LocationType);
                    ws.Cell(r, 3).SetValue(item.Hostname);
                    ws.Cell(r, 4).SetValue(item.DeviceIp);
                    ws.Cell(r, 5).SetValue(item.Interface);
                    ws.Cell(r, 6).SetValue(item.Description);
                    ws.Cell(r, 7).SetValue(item.Pid);
                    ws.Cell(r, 8).SetValue(item.SerialNumber);
                    ws.Cell(r, 9).SetValue(item.InUse);
                    r++;
                }
                FormatWorksheet(ws, SfpCols.Length, r - 1);
            }

            var allPortList = completePorts?.ToList();
            if (allPortList != null && allPortList.Count > 0)
            {
                var ws = workbook.Worksheets.Add("Complete Port Config");
                WriteHeaders(ws, PortCols);

                int r = 2;
                foreach (var item in allPortList)
                {
                    WritePortRow(ws, r, item);
                    r++;
                }
                FormatWorksheet(ws, PortCols.Length, r - 1);
            }
        }

        if (exportType == "full")
        {
            var vlanList = vlans?.ToList();
            if (vlanList != null && vlanList.Count > 0)
            {
                var ws = workbook.Worksheets.Add("VLAN & Subnets");
                WriteHeaders(ws, VlanCols);
                int r = 2;
                foreach (var v in vlanList)
                {
                    ws.Cell(r, 1).SetValue(v.Location);
                    ws.Cell(r, 2).SetValue(v.Hostname);
                    ws.Cell(r, 3).SetValue(v.DeviceIp);
                    ws.Cell(r, 4).SetValue(v.VlanId);
                    ws.Cell(r, 5).SetValue(v.VlanName);
                    ws.Cell(r, 6).SetValue(v.SviIpAddress);
                    ws.Cell(r, 7).SetValue(v.SubnetMask);
                    ws.Cell(r, 8).SetValue(v.SviState);
                    ws.Cell(r, 9).SetValue(v.GatewayVip);
                    ws.Cell(r, 10).SetValue(v.DhcpHelpers);
                    r++;
                }
                FormatWorksheet(ws, VlanCols.Length, r - 1);
            }

            var capList = capacities?.ToList();
            if (capList != null && capList.Count > 0)
            {
                var ws = workbook.Worksheets.Add("Port Capacity");
                WriteHeaders(ws, CapacityCols);
                int r = 2;
                foreach (var c in capList)
                {
                    ws.Cell(r, 1).SetValue(c.Location);
                    ws.Cell(r, 2).SetValue(c.Hostname);
                    ws.Cell(r, 3).SetValue(c.DeviceIp);
                    ws.Cell(r, 4).SetValue(c.Model);
                    ws.Cell(r, 5).SetValue(c.TotalPhysicalPorts);
                    ws.Cell(r, 6).SetValue(c.ConnectedUpPorts);
                    ws.Cell(r, 7).SetValue(c.FreeDownPorts);
                    ws.Cell(r, 8).SetValue(c.AdminDownPorts);
                    ws.Cell(r, 9).SetValue(c.ErrDisabledPorts);
                    ws.Cell(r, 10).SetValue(c.AccessPorts);
                    ws.Cell(r, 11).SetValue(c.TrunkPorts);
                    ws.Cell(r, 12).SetValue(c.RoutedPorts);
                    ws.Cell(r, 13).SetValue(c.TotalSfps);
                    ws.Cell(r, 14).SetValue(c.ActiveSfps);
                    ws.Cell(r, 15).SetValue(c.UtilizationPercent);
                    r++;
                }
                FormatWorksheet(ws, CapacityCols.Length, r - 1);
            }

            var pcList = portChannels?.ToList();
            if (pcList != null && pcList.Count > 0)
            {
                var ws = workbook.Worksheets.Add("Port-Channels");
                WriteHeaders(ws, PortChannelCols);
                int r = 2;
                foreach (var pc in pcList)
                {
                    ws.Cell(r, 1).SetValue(pc.Location);
                    ws.Cell(r, 2).SetValue(pc.Hostname);
                    ws.Cell(r, 3).SetValue(pc.DeviceIp);
                    ws.Cell(r, 4).SetValue(pc.BundleId);
                    ws.Cell(r, 5).SetValue(pc.ProtocolMode);
                    ws.Cell(r, 6).SetValue(pc.Mode);
                    ws.Cell(r, 7).SetValue(pc.VlanId);
                    ws.Cell(r, 8).SetValue(pc.MemberPorts);
                    ws.Cell(r, 9).SetValue(pc.MemberCount);
                    ws.Cell(r, 10).SetValue(pc.PeerHostname);
                    r++;
                }
                FormatWorksheet(ws, PortChannelCols.Length, r - 1);
            }

            var auditList = auditFindings?.ToList();
            if (auditList != null && auditList.Count > 0)
            {
                var ws = workbook.Worksheets.Add("Health Audit");
                WriteHeaders(ws, AuditCols);
                int r = 2;
                foreach (var a in auditList)
                {
                    ws.Cell(r, 1).SetValue(a.Severity);
                    ws.Cell(r, 2).SetValue(a.Category);
                    ws.Cell(r, 3).SetValue(a.Hostname);
                    ws.Cell(r, 4).SetValue(a.DeviceIp);
                    ws.Cell(r, 5).SetValue(a.Target);
                    ws.Cell(r, 6).SetValue(a.Finding);
                    ws.Cell(r, 7).SetValue(a.Recommendation);
                    r++;
                }
                FormatWorksheet(ws, AuditCols.Length, r - 1);
            }
        }

        if (branding is { IsEmpty: false })
            AddCover(workbook, branding, ReportFigures.From(switchDetails, capacities, vlans, auditFindings), ReportBranding.LocationText(switchDetails));

        workbook.SaveAs(filePath);
    }

    /// <summary>A first sheet in the order of the PDF's first page: title, location and logo, who and when, the site in figures, then the sheets beside the switches.</summary>
    private static void AddCover(XLWorkbook workbook, ReportBranding branding, ReportFigures site, string location)
    {
        const int first = 2, last = 6, mostSwitches = 25;
        XLColor ink = XLColor.FromHtml("#0F172A"), soft = XLColor.FromHtml("#475569"), rule = XLColor.FromHtml("#CBD5E1");
        var sheets = workbook.Worksheets.ToList();
        var ws = workbook.Worksheets.Add("Cover", 1);
        ws.ShowGridLines = false;
        ws.Style.Font.FontColor = ink;
        ws.Column(1).Width = 3;
        ws.Columns(first, last).Width = 26;

        // Chinese or Korean letters and wide capitals need more room than an average letter.
        static double Letters(string text) => text.Sum(c => c >= 0x1100 ? 2.2 : c is 'W' or 'M' or '@' ? 1.9 : char.IsUpper(c) ? 1.3 : 1);
        // Excel does not make a row higher for text in joined cells, so the height is set here.
        void Joined(int row, int from, int to, string text, double size, bool bold, XLColor color, int perLine, double lineHeight)
        {
            var range = ws.Range(row, from, row, to).Merge();
            ws.Cell(row, from).SetValue(text);
            range.Style.Font.SetFontSize(size).Font.SetBold(bold).Font.SetFontColor(color);
            range.Style.Alignment.SetWrapText(true).Alignment.SetVertical(XLAlignmentVerticalValues.Top);
            ws.Row(row).Height = Math.Max(ws.Row(row).Height, Math.Min(400, lineHeight * (1 + (int)(Letters(text) / perLine))));
        }

        Joined(2, first, 4, "Switch Handover Report", 24, true, ink, 60, 36);
        Joined(3, first, 4, location, 13, false, soft, 60, 24);
        if (branding.LogoPng is { Length: > 0 } logo)
        {
            using var stream = new MemoryStream(logo);
            var picture = ws.AddPicture(stream, "OrganizationLogo").MoveTo(ws.Cell(2, last));
            picture.Scale(Math.Min(1.0, Math.Min(220.0 / picture.OriginalWidth, 70.0 / picture.OriginalHeight)));
            // Its right edge ends with the last column: 26 characters are 187 pixels.
            const int column = 187;
            int over = picture.Width - column;
            picture.MoveTo(ws.Cell(2, over > 0 ? last - 1 : last), over > 0 ? column - over : -over, 4);
        }
        ws.Row(4).Height = 9;
        ws.Range(4, first, 4, last).Style.Border.SetBottomBorder(XLBorderStyleValues.Medium).Border.SetBottomBorderColor(XLColor.FromHtml("#0284C7"));

        // Only what is filled in takes a place.
        int place = first;
        void Fact(string name, string value, int columns)
        {
            if (value.Length == 0) return;
            ws.Cell(5, place).SetValue(name).Style.Font.SetFontSize(9).Font.SetFontColor(soft);
            Joined(6, place, place + columns - 1, value, 11, true, ink, columns * 21, 16);
            place += columns;
        }
        ws.Row(5).Height = 20;
        ws.Row(5).Style.Alignment.Vertical = XLAlignmentVerticalValues.Bottom;
        Fact("Date", DateTime.Now.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture), 1);
        Fact("Prepared by", branding.Organization, 2);
        Fact("Engineer", branding.Engineer, 2);

        var band = ws.Range(8, first, 9, last);
        band.Style.Fill.SetBackgroundColor(XLColor.FromHtml("#F1F5F9"));
        band.Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Left).Alignment.SetIndent(1);
        ws.Row(8).Height = 34;
        ws.Row(9).Height = 22;
        for (int i = 0; i < site.Band.Count; i++)
        {
            var (value, name, color) = site.Band[i];
            var number = ws.Cell(8, first + i).SetValue(value).Style;
            number.Font.SetFontSize(22).Font.SetBold(true).Font.SetFontColor(color is null ? ink : XLColor.FromHtml(color));
            number.Alignment.SetVertical(XLAlignmentVerticalValues.Bottom);
            ws.Cell(9, first + i).SetValue(name).Style.Font.SetFontColor(soft).Alignment.SetVertical(XLAlignmentVerticalValues.Top);
        }

        const int top = 11;
        ws.Cell(top, 2).SetValue("Sheets").Style.Font.SetFontSize(13).Font.SetBold(true);
        ws.Cell(top, 3).SetValue("Rows").Style.Font.SetFontSize(9).Font.SetFontColor(soft);
        if (site.Switches.Count > 0) ws.Cell(top, 4).SetValue("Switches").Style.Font.SetFontSize(13).Font.SetBold(true);
        void Underline(int row, int from, int to) =>
            ws.Range(row, from, row, to).Style.Border.SetBottomBorder(XLBorderStyleValues.Thin).Border.SetBottomBorderColor(rule);
        int r = top;
        foreach (var sheet in sheets)
        {
            r++;
            ws.Cell(r, 2).SetValue(sheet.Name).SetHyperlink(new XLHyperlink($"'{sheet.Name}'!A1"));
            ws.Cell(r, 3).SetValue(Math.Max(0, (sheet.LastRowUsed()?.RowNumber() ?? 1) - 1));
            ws.Cell(r, 3).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
            Underline(r, 2, 3);
            // "&" starts a code in a page header, so a name such as "A & B" needs it twice.
            if (branding.Organization.Length > 0)
                sheet.PageSetup.Header.Left.AddText(branding.Organization.Replace("&", "&&"));
        }
        int shown = site.Switches.Count <= mostSwitches ? site.Switches.Count : mostSwitches - 1;
        for (int i = 0; i < shown; i++)
        {
            var item = site.Switches[i];
            r = top + 1 + i;
            ws.Cell(r, 4).SetValue(item.Hostname).Style.Font.SetBold(true);
            ws.Cell(r, 5).SetValue(item.Model).Style.Font.SetFontColor(soft);
            ws.Cell(r, 6).SetValue(item.IpAddress).Style.Font.SetFontColor(soft);
            ws.Range(r, 4, r, 6).Style.Alignment.SetShrinkToFit(true);
            Underline(r, 4, 6);
        }
        if (shown < site.Switches.Count)
            ws.Cell(top + 1 + shown, 4).SetValue($"and {site.Switches.Count - shown} more" + (sheets.Any(s => s.Name == "Switch Details") ? ", see Switch Details" : "")).Style.Font.SetFontColor(soft);

        ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        ws.PageSetup.PaperSize = XLPaperSize.A4Paper;
        ws.PageSetup.FitToPages(1, 0);
        ws.SetTabActive();
    }

    public static void ExportCsv(
        string filePath,
        string csvType, // "switches", "ports", "sfp", "allports", "vlans", "capacity", "portchannels", "audit"
        IEnumerable<SwitchDetails> switchDetails,
        IEnumerable<PortMapping> portMappings,
        IEnumerable<SfpInventory>? sfps = null,
        IEnumerable<PortMapping>? completePorts = null,
        IEnumerable<VlanSummary>? vlans = null,
        IEnumerable<PortCapacitySummary>? capacities = null,
        IEnumerable<PortChannelSummary>? portChannels = null,
        IEnumerable<AuditFinding>? auditFindings = null)
    {
        string content = GenerateCsvString(csvType, switchDetails, portMappings, sfps, completePorts, vlans, capacities, portChannels, auditFindings);
        File.WriteAllText(filePath, content, Encoding.UTF8);
    }

    public static string GenerateCsvString(
        string csvType,
        IEnumerable<SwitchDetails> switchDetails,
        IEnumerable<PortMapping> portMappings,
        IEnumerable<SfpInventory>? sfps = null,
        IEnumerable<PortMapping>? completePorts = null,
        IEnumerable<VlanSummary>? vlans = null,
        IEnumerable<PortCapacitySummary>? capacities = null,
        IEnumerable<PortChannelSummary>? portChannels = null,
        IEnumerable<AuditFinding>? auditFindings = null)
    {
        var sb = new StringBuilder();

        switch (csvType.ToLowerInvariant())
        {
            case "switches":
                sb.AppendLine(string.Join(",", SwitchCols));
                foreach (var s in switchDetails)
                {
                    sb.AppendLine(CsvRow(
                        s.Location, s.LocationType, s.Hostname, s.StackMember,
                        s.IpAddress, s.DeviceType, s.Make, s.Model, s.SrNo,
                        s.FirmwareVersion, s.Uptime, s.TotalPorts, s.MacAddress,
                        s.DefaultGateway, s.NtpServer, s.ActivePowerSupplies
                    ));
                }
                break;

            case "ports":
                sb.AppendLine(string.Join(",", PortCols));
                foreach (var p in portMappings)
                {
                    sb.AppendLine(CsvRow(
                        p.Location, p.LocationType, p.DeviceType, p.Hostname, p.DeviceIp,
                        p.PortNo, p.Description, p.State, p.Mode, p.VlanId,
                        p.NeighbourHostname, p.NeighbourDeviceIp, p.NeighbourPortNo
                    ));
                }
                break;

            case "sfp":
                sb.AppendLine(string.Join(",", SfpCols));
                if (sfps != null)
                {
                    foreach (var sfp in sfps)
                    {
                        sb.AppendLine(CsvRow(
                            sfp.Location, sfp.LocationType, sfp.Hostname, sfp.DeviceIp,
                            sfp.Interface, sfp.Description, sfp.Pid, sfp.SerialNumber, sfp.InUse
                        ));
                    }
                }
                break;

            case "allports":
                sb.AppendLine(string.Join(",", PortCols));
                if (completePorts != null)
                {
                    foreach (var p in completePorts)
                    {
                        sb.AppendLine(CsvRow(
                            p.Location, p.LocationType, p.DeviceType, p.Hostname, p.DeviceIp,
                            p.PortNo, p.Description, p.State, p.Mode, p.VlanId,
                            p.NeighbourHostname, p.NeighbourDeviceIp, p.NeighbourPortNo
                        ));
                    }
                }
                break;

            case "vlans":
                sb.AppendLine(string.Join(",", VlanCols));
                if (vlans != null)
                {
                    foreach (var v in vlans)
                    {
                        sb.AppendLine(CsvRow(
                            v.Location, v.Hostname, v.DeviceIp, v.VlanId, v.VlanName,
                            v.SviIpAddress, v.SubnetMask, v.SviState, v.GatewayVip, v.DhcpHelpers
                        ));
                    }
                }
                break;

            case "capacity":
                sb.AppendLine(string.Join(",", CapacityCols));
                if (capacities != null)
                {
                    foreach (var c in capacities)
                    {
                        sb.AppendLine(CsvRow(
                            c.Location, c.Hostname, c.DeviceIp, c.Model,
                            c.TotalPhysicalPorts.ToString(), c.ConnectedUpPorts.ToString(),
                            c.FreeDownPorts.ToString(), c.AdminDownPorts.ToString(),
                            c.ErrDisabledPorts.ToString(), c.AccessPorts.ToString(),
                            c.TrunkPorts.ToString(), c.RoutedPorts.ToString(),
                            c.TotalSfps.ToString(), c.ActiveSfps.ToString(), c.UtilizationPercent
                        ));
                    }
                }
                break;

            case "portchannels":
                sb.AppendLine(string.Join(",", PortChannelCols));
                if (portChannels != null)
                {
                    foreach (var pc in portChannels)
                    {
                        sb.AppendLine(CsvRow(
                            pc.Location, pc.Hostname, pc.DeviceIp, pc.BundleId, pc.ProtocolMode,
                            pc.Mode, pc.VlanId, pc.MemberPorts, pc.MemberCount.ToString(), pc.PeerHostname
                        ));
                    }
                }
                break;

            case "audit":
                sb.AppendLine(string.Join(",", AuditCols));
                if (auditFindings != null)
                {
                    foreach (var a in auditFindings)
                    {
                        sb.AppendLine(CsvRow(
                            a.Severity, a.Category, a.Hostname, a.DeviceIp, a.Target, a.Finding, a.Recommendation
                        ));
                    }
                }
                break;
        }

        return sb.ToString();
    }

    private static string CsvRow(params string[] values)
    {
        return string.Join(",", values.Select(v => $"\"{v?.Replace("\"", "\"\"") ?? ""}\""));
    }

    private static void WritePortRow(IXLWorksheet ws, int row, PortMapping item)
    {
        ws.Cell(row, 1).SetValue(item.Location);
        ws.Cell(row, 2).SetValue(item.LocationType);
        ws.Cell(row, 3).SetValue(item.DeviceType);
        ws.Cell(row, 4).SetValue(item.Hostname);
        ws.Cell(row, 5).SetValue(item.DeviceIp);
        ws.Cell(row, 6).SetValue(item.PortNo);
        ws.Cell(row, 7).SetValue(item.Description);
        ws.Cell(row, 8).SetValue(item.State);
        ws.Cell(row, 9).SetValue(item.Mode);
        ws.Cell(row, 10).SetValue(item.VlanId);
        ws.Cell(row, 11).SetValue(item.NeighbourHostname);
        ws.Cell(row, 12).SetValue(item.NeighbourDeviceIp);
        ws.Cell(row, 13).SetValue(item.NeighbourPortNo);
    }

    private static void WriteHeaders(IXLWorksheet ws, string[] headers)
    {
        for (int i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(1, i + 1);
            cell.SetValue(headers[i]);
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = XLColor.FromArgb(0x1F, 0x24, 0x2E);
            cell.Style.Fill.BackgroundColor = XLColor.FromArgb(0xEB, 0xF0, 0xF5);
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            cell.Style.Border.OutsideBorderColor = XLColor.FromArgb(0x8C, 0x8C, 0x8C);
        }
    }

    private static void FormatWorksheet(IXLWorksheet ws, int colCount, int lastRow)
    {
        int safeLastRow = Math.Max(lastRow, 1);
        var tableRange = ws.Range(1, 1, safeLastRow, colCount);

        tableRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
        tableRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        tableRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        tableRange.Style.Border.InsideBorderColor = XLColor.FromArgb(0xE2, 0xE8, 0xF0);
        tableRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        tableRange.Style.Border.OutsideBorderColor = XLColor.FromArgb(0x8C, 0x8C, 0x8C);

        ws.Row(1).Height = 26;

        for (int r = 2; r <= lastRow; r++)
        {
            ws.Row(r).Height = 20;
            if (r % 2 == 1)
            {
                ws.Range(r, 1, r, colCount).Style.Fill.BackgroundColor = XLColor.FromArgb(0xF8, 0xFA, 0xFC);
            }
        }

        tableRange.SetAutoFilter();

        for (int i = 1; i <= colCount; i++)
        {
            ws.Column(i).AdjustToContents(1, safeLastRow);
            if (ws.Column(i).Width < 14)
                ws.Column(i).Width = 14;
            else
                ws.Column(i).Width += 3;
        }
    }
}
