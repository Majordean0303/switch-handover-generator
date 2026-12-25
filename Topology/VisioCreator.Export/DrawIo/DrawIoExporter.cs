using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using VisioCreator.Core.Graph;
using VisioCreator.Core.Layout;
using VisioCreator.Core.Models;
using VisioCreator.Core.Parsing;
using VisioCreator.Export.Configuration;
using VisioCreator.Export.Stencils;

namespace VisioCreator.Export.DrawIo;

/// <summary>
/// Exports topology diagrams to standard diagrams.net / Draw.io (.drawio) XML format.
/// Supports dynamic orthogonal connectors, automatic rerouting on shape drag,
/// styled switch cards, PNG stencils, port badges, and collapsible location containers.
/// </summary>
public class DrawIoExporter
{
    private readonly ILogger<DrawIoExporter> _logger;
    private const double PxScale = 85.0; // Pixels per layout inch

    public DrawIoExporter(ILogger<DrawIoExporter>? logger = null)
    {
        _logger = logger ?? NullLogger<DrawIoExporter>.Instance;
    }

    public void Export(TopologyGraph graph, DiagramLayout layout, string outputPath, bool bundlePortChannels) =>
        Export(graph, layout, outputPath, bundlePortChannels, options: null);

    public void Export(TopologyGraph graph, DiagramLayout layout, string outputPath, bool bundlePortChannels = true, VisioExportOptions? options = null)
    {
        var outputDir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(outputDir) && !Directory.Exists(outputDir))
        {
            Directory.CreateDirectory(outputDir);
        }

        // Same export preparation as Network Health Reporter's Visio writer: keep the routes the
        // canvas already holds, collapse port-channel members into one connector, and reroute only
        // when a bundle was collapsed.
        layout = PrepareDiagramLayout(layout, bundlePortChannels, out var bundleMembers);

        var sb = new StringBuilder();
        sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
        sb.AppendLine($"<mxfile host=\"app.diagrams.net\" modified=\"{DateTime.UtcNow:O}\" agent=\"VisioCreator\" version=\"24.0.0\" type=\"device\">");
        sb.AppendLine("  <diagram id=\"network-topology\" name=\"Network Topology\">");

        double minX = double.MaxValue, minY = double.MaxValue;
        double maxX = double.MinValue, maxY = double.MinValue;

        if (layout.Nodes.Values.Any())
        {
            foreach (var n in layout.Nodes.Values)
            {
                minX = Math.Min(minX, n.X);
                minY = Math.Min(minY, n.Y);
                maxX = Math.Max(maxX, n.Right);
                maxY = Math.Max(maxY, n.Bottom);
            }
        }
        else
        {
            minX = 0; minY = 0; maxX = 12; maxY = 8;
        }

        foreach (var l in layout.Links)
        {
            foreach (var pt in l.Points)
            {
                minX = Math.Min(minX, pt.X);
                minY = Math.Min(minY, pt.Y);
                maxX = Math.Max(maxX, pt.X);
                maxY = Math.Max(maxY, pt.Y);
            }
        }

        foreach (var c in layout.Containers)
        {
            minX = Math.Min(minX, c.X);
            minY = Math.Min(minY, c.Y);
            maxX = Math.Max(maxX, c.X + c.W);
            maxY = Math.Max(maxY, c.Y + c.H);
        }

        double margin = 1.0;
        double pageW = Math.Max(1200, ((maxX - minX) + 2 * margin) * PxScale);
        double pageH = Math.Max(800, ((maxY - minY) + 2 * margin) * PxScale);

        sb.AppendLine($"    <mxGraphModel dx=\"1400\" dy=\"900\" grid=\"1\" gridSize=\"10\" guides=\"1\" tooltips=\"1\" connect=\"1\" arrows=\"1\" fold=\"1\" page=\"1\" pageScale=\"1\" pageWidth=\"{Inv(pageW)}\" pageHeight=\"{Inv(pageH)}\" math=\"0\" shadow=\"0\">");
        sb.AppendLine("      <root>");
        sb.AppendLine("        <mxCell id=\"0\"/>");
        sb.AppendLine("        <mxCell id=\"1\" parent=\"0\"/>");

        int nextCellId = 2;
        var nodeCellMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // 1. Location Containers (Swimlanes)
        int containerIdx = 0;
        foreach (var c in layout.Containers)
        {
            string cId = $"container_{containerIdx++}";
            double cx = (margin + (c.X - minX)) * PxScale;
            double cy = (margin + (c.Y - minY)) * PxScale;
            double cw = c.W * PxScale;
            double ch = c.H * PxScale;

            sb.AppendLine($"        <mxCell id=\"{cId}\" value=\"{Escape(c.Name)}\" style=\"swimlane;whiteSpace=wrap;html=1;startSize=26;fillColor=#F8FAFC;strokeColor=#CBD5E1;fontColor=#475569;fontStyle=1;rounded=1;arcSize=4;collapsible=1;swimlaneLine=0;\" vertex=\"1\" parent=\"1\">");
            sb.AppendLine($"          <mxGeometry x=\"{Inv(cx)}\" y=\"{Inv(cy)}\" width=\"{Inv(cw)}\" height=\"{Inv(ch)}\" as=\"geometry\"/>");
            sb.AppendLine("        </mxCell>");
        }

        // 2. Device Nodes
        var devicesByKey = graph.Nodes.Values
            .GroupBy(d => HostKey.Of(d.Hostname))
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        bool canvasCardStyle = options?.CanvasCardStyle ?? true;
        var labelOptions = options?.LabelOptions;
        var base64Cache = new Dictionary<string, (string Mime, string Base64)>(StringComparer.OrdinalIgnoreCase);

        foreach (var n in layout.Nodes.Values)
        {
            string cellId = $"node_{nextCellId++}";
            nodeCellMap[n.Id] = cellId;
            nodeCellMap[HostKey.Of(n.Id)] = cellId;

            devicesByKey.TryGetValue(HostKey.Of(n.Id), out var dev);
            if (dev != null)
            {
                nodeCellMap[dev.Hostname] = cellId;
            }

            double nx = (margin + (n.X - minX)) * PxScale;
            double ny = (margin + (n.Y - minY)) * PxScale;
            double nw = n.W * PxScale;
            double nh = n.H * PxScale;

            string role = !string.IsNullOrWhiteSpace(dev?.Role) &&
                          !string.Equals(dev.Role, "Unknown", StringComparison.OrdinalIgnoreCase)
                ? dev.Role
                : n.Role;
            var (fillColor, strokeColor, fontColor) = GetNodeStyle(role);
            string hostText = dev?.Hostname ?? n.Id;
            string ipText = dev?.IpAddress ?? "";

            bool isLeaf = LabelFormatter.IsLeafDevice(dev, role, n.Parent);
            var devForLabels = dev;
            if (devForLabels != null && string.IsNullOrWhiteSpace(devForLabels.Location) && !string.IsNullOrWhiteSpace(n.Location))
                devForLabels = devForLabels with { Location = n.Location };

            string? pngPath = !canvasCardStyle
                ? StencilManager.ResolvePngPath(dev?.StencilKey, role, options?.RoleToPngPathMap, options?.CustomStencilPath)
                : null;
            bool hasPng = !string.IsNullOrEmpty(pngPath);

            var lines = LabelFormatter.FormatLines(devForLabels, n.Id, role, labelOptions, isLeaf);
            bool placeLabelBelow = (!canvasCardStyle && labelOptions?.Placement != LabelPlacementMode.InsideShape) ||
                                   labelOptions?.Placement == LabelPlacementMode.BelowShape ||
                                   hasPng;

            string labelHtml = BuildLabelHtml(lines, fillColor, useDarkCardColors: !placeLabelBelow);
            string style;

            if (hasPng && pngPath != null)
            {
                if (!base64Cache.TryGetValue(pngPath, out var encoded))
                {
                    string ext = Path.GetExtension(pngPath);
                    string mime = ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
                                  ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase)
                        ? "image/jpeg"
                        : "image/png";
                    string b64 = Convert.ToBase64String(File.ReadAllBytes(pngPath));
                    encoded = (mime, b64);
                    base64Cache[pngPath] = encoded;
                }

                style = $"shape=image;image=data:{encoded.Mime},{encoded.Base64};verticalLabelPosition=bottom;verticalAlign=top;align=center;imageAspect=0;html=1;whiteSpace=wrap;strokeColor={strokeColor};";
            }
            else if (!canvasCardStyle)
            {
                if (placeLabelBelow)
                {
                    style = $"rounded=1;whiteSpace=wrap;html=1;arcSize=8;fillColor={fillColor};strokeColor={strokeColor};fontColor=#0F172A;strokeWidth=1.5;verticalLabelPosition=bottom;verticalAlign=top;align=center;shadow=1;";
                }
                else
                {
                    style = $"rounded=1;whiteSpace=wrap;html=1;arcSize=8;fillColor={fillColor};strokeColor={strokeColor};fontColor={fontColor};strokeWidth=1.5;align=center;verticalAlign=middle;shadow=1;";
                }
            }
            else
            {
                string posPart = placeLabelBelow
                    ? "verticalLabelPosition=bottom;verticalAlign=top;align=center;"
                    : "align=left;verticalAlign=top;spacingLeft=12;spacingTop=10;";
                style = $"rounded=1;whiteSpace=wrap;html=1;arcSize=8;fillColor=#1E293B;strokeColor={CanvasRoleColor(role)};fontColor=#FFFFFF;strokeWidth=1.5;{posPart}shadow=1;";
            }

            sb.AppendLine($"        <mxCell id=\"{cellId}\" value=\"{labelHtml}\" style=\"{style}\" vertex=\"1\" parent=\"1\" vcHostname=\"{Escape(hostText)}\" vcIp=\"{Escape(ipText)}\" vcModel=\"{Escape(dev?.Model ?? "")}\" vcRole=\"{Escape(role)}\" vcLocation=\"{Escape(dev?.Location ?? n.Location ?? "")}\" vcSerial=\"{Escape(dev?.SerialNumber ?? "")}\" vcVersion=\"{Escape(dev?.SoftwareVersion ?? "")}\">");
            sb.AppendLine($"          <mxGeometry x=\"{Inv(nx)}\" y=\"{Inv(ny)}\" width=\"{Inv(nw)}\" height=\"{Inv(nh)}\" as=\"geometry\"/>");
            sb.AppendLine("        </mxCell>");
        }

        // 3. Orthogonal connectors with pinned terminals and port-badge jetty clearance.
        var pairLinkCounts = new Dictionary<(string Low, string High), int>();
        foreach (var link in layout.Links)
        {
            if (link.Points.Count < 2) continue;
            var pair = OrderedPair(link.A, link.B);
            pairLinkCounts[pair] = pairLinkCounts.GetValueOrDefault(pair) + 1;
        }

        for (int i = 0; i < layout.Links.Count; i++)
        {
            var l = layout.Links[i];
            if (l.Points.Count < 2) continue;
            if (!nodeCellMap.TryGetValue(l.A, out var srcCell) || !nodeCellMap.TryGetValue(l.B, out var dstCell)) continue;

            string edgeId = $"edge_{i}";
            var members = bundleMembers.TryGetValue(l.Id, out var wires) ? wires : [];
            bool isBundle = members.Length > 1;
            bool isPortChannel = l.IsPortChannel || isBundle;
            var (strokeColor, strokeWidth, dashed) = GetConnectorStyle(l.Kind, l.IsFiber, isPortChannel);
            string extraStyle = dashed ? "dashed=1;dashPattern=4 4;" : "";

            int srcJetty = JettySizeForPort(l.APort);
            int dstJetty = JettySizeForPort(l.BPort);
            string edgeStyle = $"edgeStyle=orthogonalEdgeStyle;orthogonalLoop=1;jettySize=auto;sourceJettySize={srcJetty};targetJettySize={dstJetty};followTerminals=1;rounded=0;jumpStyle=gap;jumpSize=6;html=1;endArrow=none;strokeColor={strokeColor};strokeWidth={Inv(strokeWidth)};{extraStyle}" +
                TerminalStyle("exit", layout.Nodes[l.A], l.Points[0]) +
                TerminalStyle("entry", layout.Nodes[l.B], l.Points[^1]);

            if (isBundle)
            {
                // Draw.io preserves user-object metadata when a file is edited and saved.
                var details = string.Join("<br>", members.Select(wire =>
                    $"{Escape(PortKey.FormatShort(wire.SourceInterface))} → {Escape(PortKey.FormatShort(wire.DestinationInterface))}"));
                string metadata = Escape(JsonSerializer.Serialize(members));
                sb.AppendLine($"        <UserObject id=\"{edgeId}\" label=\"\" tooltip=\"{Escape(details)}\" vcMembers=\"{metadata}\" vcSourceChannel=\"{Escape(l.AChannelLabel)}\" vcTargetChannel=\"{Escape(l.BChannelLabel)}\">");
            }
            var idAttribute = isBundle ? "" : $" id=\"{edgeId}\"";
            sb.AppendLine($"        <mxCell{idAttribute} value=\"\" style=\"{edgeStyle}\" edge=\"1\" parent=\"1\" source=\"{srcCell}\" target=\"{dstCell}\">");
            sb.AppendLine("          <mxGeometry relative=\"1\" as=\"geometry\">");

            // Emit manual waypoints only for parallel lanes, obstacle detours (>4 pts), or overlapping corridors;
            // simple single links rely on orthogonalEdgeStyle + sourceJettySize/targetJettySize so dragging shapes vertically
            // or horizontally re-routes cleanly without stale fixed bends or border-hugging L-glitches.
            bool isParallelPair = pairLinkCounts.GetValueOrDefault(OrderedPair(l.A, l.B)) > 1;
            if (l.Points.Count > 2 && (isParallelPair || l.Points.Count > 4 || SharesCorridorSegment(i, layout.Links)))
            {
                sb.AppendLine("            <Array as=\"points\">");
                for (int pointIndex = 1; pointIndex < l.Points.Count - 1; pointIndex++)
                {
                    double px = (margin + (l.Points[pointIndex].X - minX)) * PxScale;
                    double py = (margin + (l.Points[pointIndex].Y - minY)) * PxScale;
                    sb.AppendLine($"              <mxPoint x=\"{Inv(px)}\" y=\"{Inv(py)}\"/>");
                }
                sb.AppendLine("            </Array>");
            }

            sb.AppendLine("          </mxGeometry>");
            sb.AppendLine("        </mxCell>");

            if (isBundle) sb.AppendLine("        </UserObject>");

            var tagStyle = GetPillStyle(l.Kind, l.IsFiber, isPortChannel);
            AppendPortBadge(sb, $"lbl_src_{i}", edgeId, l.APort, l.ASide, -1, tagStyle);
            AppendPortBadge(sb, $"lbl_dst_{i}", edgeId, l.BPort, l.BSide, 1, tagStyle);
        }

        sb.AppendLine("      </root>");
        sb.AppendLine("    </mxGraphModel>");
        sb.AppendLine("  </diagram>");
        sb.AppendLine("</mxfile>");

        File.WriteAllText(outputPath, sb.ToString(), Encoding.UTF8);
        _logger.LogInformation("Exported Draw.io diagram to {Path}", outputPath);
    }

    // Ported from Network Health Reporter OpenXmlVisioExporter.PrepareDiagramLayout (synced 2026-12-11).
    private static DiagramLayout PrepareDiagramLayout(DiagramLayout layout, bool bundlePortChannels, out Dictionary<string, Link[]> bundleMembers)
    {
        bundleMembers = new Dictionary<string, Link[]>(StringComparer.Ordinal);
        if (layout.Links.Count == 0) return layout;

        var rawBundles = new Dictionary<int, List<DiagramLink>>();
        foreach (var l in layout.Links)
        {
            if (l.BundleIndex.HasValue)
            {
                if (!rawBundles.TryGetValue(l.BundleIndex.Value, out var list))
                    rawBundles[l.BundleIndex.Value] = list = new List<DiagramLink>();
                list.Add(l);
            }
        }

        static Link OrientMember(DiagramLink target, DiagramLink member)
        {
            if (member.SourceWire is not null)
            {
                return HostKey.Same(member.SourceWire.Source, target.A)
                    ? member.SourceWire
                    : member.SourceWire with
                    {
                        Source = member.SourceWire.Destination,
                        Destination = member.SourceWire.Source,
                        SourceInterface = member.SourceWire.DestinationInterface,
                        DestinationInterface = member.SourceWire.SourceInterface
                    };
            }
            var lt = Enum.TryParse<LinkType>(member.Kind, true, out var parsed) ? parsed : LinkType.Uplink;
            return new Link
            {
                Source = target.A,
                Destination = target.B,
                SourceInterface = member.APort,
                DestinationInterface = member.BPort,
                IsFiber = member.IsFiber,
                MediaType = member.MediaType,
                LinkType = lt
            };
        }

        if (!bundlePortChannels)
        {
            foreach (var l in layout.Links)
                bundleMembers[l.Id] = [OrientMember(l, l)];
            return layout;
        }

        var outputLinks = new List<DiagramLink>();
        var emittedBundles = new HashSet<int>();
        bool collapsedAny = false;

        foreach (var l in layout.Links)
        {
            if (!l.BundleIndex.HasValue)
            {
                outputLinks.Add(l);
                bundleMembers[l.Id] = [OrientMember(l, l)];
                continue;
            }

            int bIdx = l.BundleIndex.Value;
            if (!emittedBundles.Add(bIdx)) continue;

            var group = rawBundles[bIdx];
            var first = group[0];
            var wires = group.Select(m => OrientMember(first, m)).ToArray();

            if (group.Count == 1)
            {
                outputLinks.Add(first);
                bundleMembers[first.Id] = wires;
            }
            else
            {
                collapsedAny = true;
                string aLabel = !string.IsNullOrEmpty(first.AChannelLabel)
                    ? first.AChannelLabel
                    : BundlePortLabel(first.PortChannelId, group.Select(g => g.APort));
                string bLabel = !string.IsNullOrEmpty(first.BChannelLabel)
                    ? first.BChannelLabel
                    : BundlePortLabel(first.PortChannelId, group.Select(g => g.BPort));

                var bundled = new DiagramLink(
                    first.Id,
                    first.A,
                    first.B,
                    aLabel,
                    bLabel,
                    first.Kind,
                    first.PortChannelId,
                    isFiber: group.Any(g => g.IsFiber),
                    mediaType: first.MediaType ?? group.Select(g => g.MediaType).FirstOrDefault(m => !string.IsNullOrEmpty(m)))
                {
                    BundleIndex = bIdx,
                    SourceWire = first.SourceWire,
                    AChannelLabel = first.AChannelLabel,
                    BChannelLabel = first.BChannelLabel
                };
                outputLinks.Add(bundled);
                bundleMembers[bundled.Id] = wires;
            }
        }

        if (!collapsedAny) return layout;

        var rerouted = layout.CreateSnapshot(outputLinks);
        DiagramLayoutEngine.Reroute(rerouted, new DiagramOptions { LabelW = layout.LabelWidth, LabelH = layout.LabelHeight });
        return rerouted;
    }

    private static string BundlePortLabel(string? channelId, IEnumerable<string> ports)
    {
        if (!string.IsNullOrWhiteSpace(channelId)) return PortKey.FormatChannel(channelId);
        var distinct = ports.Select(PortKey.FormatShort).Where(p => p.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return distinct.Length > 1 ? $"{distinct.Length} ports" : distinct.FirstOrDefault() ?? "";
    }

    // Cable colours follow Visio Creator 1.1.0; port-pill colours are the same as on the canvas.
    private static (string Color, double Width, bool Dashed) GetConnectorStyle(string? kind, bool isFiber, bool isPortChannel)
    {
        if (isPortChannel) return ("#8B5CF6", 2.4, false);
        if (isFiber) return ("#D97706", 1.8, false);
        if (kind is "AP" or "Campus AP") return ("#10B981", 1.5, true);
        if (kind is "Phone" or "IP Phone" or "IP Phones") return ("#F59E0B", 1.5, true);
        if (kind is "Printer") return ("#64748B", 1.5, true);
        return ("#334155", 1.5, false);
    }

    private static (string Bg, string Border, string Fg) GetPillStyle(string? kind, bool isFiber, bool isPortChannel)
    {
        if (isPortChannel) return ("#EDE9FE", "#8B5CF6", "#5B21B6");
        if (isFiber) return ("#FEF9C3", "#CA8A04", "#854D0E");
        if (kind is "AP" or "Campus AP") return ("#DCFCE7", "#16A34A", "#14532D");
        if (kind is "Phone" or "IP Phone" or "IP Phones") return ("#FEF3C7", "#D97706", "#78350F");
        if (kind is "Printer") return ("#F1F5F9", "#64748B", "#334155");
        return ("#E0F2FE", "#0284C7", "#075985");
    }

    private static string CanvasRoleColor(string role) => role switch
    {
        "Core" or "Core Switch" => "#0284C7",
        "Distribution" or "Distribution Switch" => "#3730A3",
        "AP" or "Campus AP" => "#10B981",
        "Phone" or "IP Phone" or "IP Phones" => "#F59E0B",
        "WLC" or "WLC Controller" or "Wireless Controller" or "Wireless Controller (WLC)" => "#0D9488",
        "Router" or "Firewall" => "#DC2626",
        _ => "#546E7A"
    };

    private static int JettySizeForPort(string? portText)
    {
        if (string.IsNullOrWhiteSpace(portText)) return 20;
        double badgeLength = Math.Max(30, portText.Length * 6 + 10);
        return Math.Max(48, (int)Math.Ceiling(badgeLength + 18));
    }

    private static (string Low, string High) OrderedPair(string a, string b) =>
        string.Compare(a, b, StringComparison.OrdinalIgnoreCase) <= 0 ? (a, b) : (b, a);

    private static bool SharesCorridorSegment(int linkIndex, IReadOnlyList<DiagramLink> links)
    {
        var l = links[linkIndex];
        if (l.Points.Count != 4) return false;

        var p1 = l.Points[1];
        var p2 = l.Points[2];
        bool isHoriz = Math.Abs(p1.Y - p2.Y) < 0.02;
        bool isVert = Math.Abs(p1.X - p2.X) < 0.02;
        if (!isHoriz && !isVert) return false;

        double spanLo = isHoriz ? Math.Min(p1.X, p2.X) : Math.Min(p1.Y, p2.Y);
        double spanHi = isHoriz ? Math.Max(p1.X, p2.X) : Math.Max(p1.Y, p2.Y);
        double coord = isHoriz ? p1.Y : p1.X;

        for (int j = 0; j < links.Count; j++)
        {
            if (j == linkIndex) continue;
            var other = links[j];
            if (other.Points.Count < 4) continue;

            for (int seg = 1; seg < other.Points.Count - 2; seg++)
            {
                var q1 = other.Points[seg];
                var q2 = other.Points[seg + 1];
                if (isHoriz && Math.Abs(q1.Y - q2.Y) < 0.02 && Math.Abs(q1.Y - coord) < 1.0)
                {
                    double oLo = Math.Min(q1.X, q2.X);
                    double oHi = Math.Max(q1.X, q2.X);
                    if (Math.Min(spanHi, oHi) > Math.Max(spanLo, oLo) + 0.02)
                        return true;
                }
                else if (isVert && Math.Abs(q1.X - q2.X) < 0.02 && Math.Abs(q1.X - coord) < 1.0)
                {
                    double oLo = Math.Min(q1.Y, q2.Y);
                    double oHi = Math.Max(q1.Y, q2.Y);
                    if (Math.Min(spanHi, oHi) > Math.Max(spanLo, oLo) + 0.02)
                        return true;
                }
            }
        }
        return false;
    }

    private static string TerminalStyle(string end, DiagramNode node, RoutePoint port)
    {
        double x = Math.Clamp((port.X - node.X) / node.W, 0, 1);
        double y = Math.Clamp((port.Y - node.Y) / node.H, 0, 1);
        return FormattableString.Invariant($"{end}X={x:F6};{end}Y={y:F6};{end}Perimeter=0;");
    }

    private static void AppendPortBadge(StringBuilder sb, string id, string edgeId, string text, string side,
        int terminal, (string Bg, string Border, string Fg) colors)
    {
        if (string.IsNullOrWhiteSpace(text)) return;

        bool vertical = side is "top" or "bottom";
        double length = Math.Max(30, text.Length * 6 + 10);
        const double thickness = 16;
        const double gap = 4;
        double width = vertical ? thickness : length;
        double height = vertical ? length : thickness;
        // Relative edge label offsets locate the badge's top-left corner.
        double x = side switch { "left" => -width - gap, "right" => gap, _ => -width / 2 };
        double y = side switch { "top" => -height - gap, "bottom" => gap, _ => -height / 2 };
        string style = $"rounded=1;arcSize=50;whiteSpace=nowrap;html=0;fillColor={colors.Bg};strokeColor={colors.Border};strokeWidth=1;fontColor={colors.Fg};fontSize=9;fontStyle=1;align=center;verticalAlign=middle;horizontal={(vertical ? 0 : 1)};movable=0;resizable=0;";
        sb.AppendLine($"        <mxCell id=\"{id}\" value=\"{Escape(text)}\" style=\"{style}\" vertex=\"1\" connectable=\"0\" parent=\"{edgeId}\">");
        sb.AppendLine($"          <mxGeometry x=\"{terminal}\" y=\"0\" width=\"{Inv(width)}\" height=\"{Inv(height)}\" relative=\"1\" as=\"geometry\">");
        sb.AppendLine($"            <mxPoint x=\"{Inv(x)}\" y=\"{Inv(y)}\" as=\"offset\"/>");
        sb.AppendLine("          </mxGeometry>");
        sb.AppendLine("        </mxCell>");
    }

    private static string BuildLabelHtml(IReadOnlyList<LabelLine> lines, string badgeFillColor, bool useDarkCardColors)
    {
        if (lines.Count == 0)
            return string.Empty;

        var parts = new List<string>(lines.Count);
        for (int i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            string escapedText = Escape(line.Text);
            if (useDarkCardColors)
            {
                if (line.IsBadge)
                {
                    parts.Add($"&lt;div style=&quot;margin-top:4px;&quot;&gt;&lt;span style=&quot;background-color:{badgeFillColor};color:#FFFFFF;padding:2px 6px;border-radius:3px;font-size:8.5px;font-weight:bold;&quot;&gt;{escapedText}&lt;/span&gt;&lt;/div&gt;");
                }
                else if (line.VisioStyle == 1)
                {
                    parts.Add($"&lt;b style=&quot;font-size:12px;color:{line.DarkCardColor};&quot;&gt;{escapedText}&lt;/b&gt;");
                }
                else if (line.IsMonospace)
                {
                    string color = string.Equals(line.Key, "IP", StringComparison.OrdinalIgnoreCase) ? "#94A3B8" : line.DarkCardColor;
                    parts.Add($"&lt;span style=&quot;font-size:10px;color:{color};font-family:monospace;&quot;&gt;{escapedText}&lt;/span&gt;");
                }
                else
                {
                    parts.Add($"&lt;span style=&quot;font-size:9.5px;color:{line.DarkCardColor};&quot;&gt;{escapedText}&lt;/span&gt;");
                }
            }
            else
            {
                if (line.VisioStyle == 1 && !line.IsBadge)
                {
                    parts.Add($"&lt;b style=&quot;font-size:11px;color:{line.LightCompanionColor};&quot;&gt;{escapedText}&lt;/b&gt;");
                }
                else if (line.IsBadge)
                {
                    parts.Add($"&lt;span style=&quot;font-size:9.5px;font-weight:bold;color:{line.LightCompanionColor};&quot;&gt;{escapedText}&lt;/span&gt;");
                }
                else if (line.IsMonospace)
                {
                    parts.Add($"&lt;span style=&quot;font-size:9.5px;color:{line.LightCompanionColor};font-family:monospace;&quot;&gt;{escapedText}&lt;/span&gt;");
                }
                else
                {
                    parts.Add($"&lt;span style=&quot;font-size:9px;color:{line.LightCompanionColor};&quot;&gt;{escapedText}&lt;/span&gt;");
                }
            }
        }

        return string.Join("&lt;br/&gt;", parts);
    }

    private static (string Fill, string Stroke, string Font) GetNodeStyle(string role) => role switch
    {
        "Core" or "Core Switch" => ("#0F172A", "#1E293B", "#FFFFFF"),
        "Distribution" or "Distribution Switch" => ("#3730A3", "#312E81", "#FFFFFF"),
        "Access" or "Access Switch" => ("#0284C7", "#0369A1", "#FFFFFF"),
        "Router" => ("#334155", "#1E293B", "#FFFFFF"),
        "Firewall" => ("#DC2626", "#991B1B", "#FFFFFF"),
        "AP" or "Campus AP" => ("#059669", "#047857", "#FFFFFF"),
        "Phone" or "IP Phone" or "IP Phones" => ("#D97706", "#B45309", "#FFFFFF"),
        "WLC" or "WLC Controller" => ("#0D9488", "#0F766E", "#FFFFFF"),
        _ => ("#64748B", "#475569", "#FFFFFF")
    };

    private static string Inv(double val) => val.ToString("F2", CultureInfo.InvariantCulture);

    private static string Escape(string text) => SecurityElement.Escape(TerminalTextSanitizer.SanitizeXml(text)) ?? "";
}
