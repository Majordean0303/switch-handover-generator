// VisioCreator.Core/Layout/DiagramLayoutEngine.cs
// Synced with Network Health Reporter NetHealth.Core/Topology/DiagramLayoutEngine.cs (2026-12-11).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

using System.Threading;
using VisioCreator.Core.Models;

namespace VisioCreator.Core.Layout;

public sealed record DiagramOptions
{
    public double NodeW { get; set; } = 2.4;
    public double NodeH { get; set; } = 1.35;
    public double LeafW { get; set; } = 1.8;
    public double LeafH { get; set; } = 1.15;
    public double HGap { get; set; } = 0.75;
    public double TopGap { get; set; } = 1.65;          // gap between devices on the core row (room for 2 port labels)
    public double TierGap { get; set; } = 2.55;         // vertical gap between rows (room for link lanes)
    public double BandGap { get; set; } = 2.6;
    public double BlockGap { get; set; } = 0.9;
    public double Pad { get; set; } = 0.45;
    public double CaptionH { get; set; } = 0.45;
    public double LabelW { get; set; } = 0.8;
    public double LabelH { get; set; } = 0.17;
    public double SlotPitch { get; set; } = 0.5;       // min horizontal space per link on a node edge
    public double SlotMargin { get; set; } = 0.3;
    public int MaxRowNodes { get; set; } = 6;          // access switches per row inside a container
    public int MaxLeafRow { get; set; } = 8;           // APs per parent per row
    public double MaxLeafRowW { get; set; } = 30.0;
    public double MaxCanvasW { get; set; } = 70.0;     // containers wrap to a new band beyond this
    public double ChannelStepMin { get; set; } = 0.10;
    public double ParallelLaneGap { get; set; } = 0.085;
}

public readonly record struct RoutePoint(double X, double Y);

public sealed class DiagramNode
{
    public DiagramNode(string id, string role, string? location)
    {
        Id = id; Role = role; Location = location;
    }

    public string Id { get; }
    /// Core, Distribution, Access, Router, Firewall, AP, Printer, External, Unknown
    public string Role { get; set; }
    public string? Location { get; set; }
    public string? Parent { get; internal set; }

    public double X { get; set; }
    public double Y { get; set; }
    public double W { get; set; }
    public double H { get; set; }

    public double CenterX => X + W / 2;
    public double CenterY => Y + H / 2;
    public double Right => X + W;
    public double Bottom => Y + H;
}

public sealed class DiagramLink
{
    public DiagramLink(string id, string a, string b, string aPort, string bPort, string kind, string? portChannelId = null, bool isFiber = false, string? mediaType = null)
    {
        Id = id; A = a; B = b; APort = aPort; BPort = bPort; Kind = kind; PortChannelId = portChannelId;
        IsFiber = isFiber; MediaType = mediaType;
    }

    public string Id { get; }
    public string A { get; }
    public bool IsPortChannel => !string.IsNullOrEmpty(PortChannelId) || Kind == "PortChannel";
    public int? BundleIndex { get; init; }
    public Link? SourceWire { get; init; }
    public string AChannelLabel { get; init; } = "";
    public string BChannelLabel { get; init; } = "";
    public string B { get; }
    public string APort { get; }
    public string BPort { get; }
    /// Uplink, PortChannel, AP, Printer, Access (drives colour and line style)
    public string Kind { get; }
    public string? PortChannelId { get; }
    public bool IsFiber { get; set; }
    public string? MediaType { get; set; }

    // ---- results
    public List<RoutePoint> Points { get; internal set; } = new();
    /// Top-left corner of the label boxes (size = DiagramOptions.LabelW x LabelH)
    public RoutePoint ALabel { get; set; }
    public RoutePoint BLabel { get; set; }
    public string ASide { get; internal set; } = "";
    public string BSide { get; internal set; } = "";

    public bool AIsVertical => ASide is "top" or "bottom";
    public bool BIsVertical => BSide is "top" or "bottom";
}

public sealed class DiagramContainer
{
    public DiagramContainer(string name, double x, double y, double w, double h, double captionH)
    {
        Name = name; X = x; Y = y; W = w; H = h; CaptionH = captionH;
    }
    public string Name { get; }
    public double X { get; set; }
    public double Y { get; set; }
    public double W { get; set; }
    public double H { get; set; }
    public double CaptionH { get; }
    /// Caption strip is the bottom CaptionH of the container.
    public double CaptionY => Y + H - CaptionH;
}

/// Oval capsule around member ports of a port-channel
public sealed class DiagramHighlight
{
    public double X { get; set; }
    public double Y { get; set; }
    public double W { get; set; }
    public double H { get; set; }
    public string Text { get; init; } = "";
    public IReadOnlyList<string> MemberLinkIds { get; init; } = [];
}

public sealed class DiagramLayout
{
    internal DiagramOptions RoutingOptions { get; set; } = new();
    public bool ShowPortChannels { get; set; } = true;
    public bool ShowPortLabels { get; set; } = true;
    public double LabelWidth { get; internal set; } = 0.8;
    public double LabelHeight { get; internal set; } = 0.17;
    public Dictionary<string, DiagramNode> Nodes { get; internal set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<DiagramLink> Links { get; internal set; } = new();
    public List<DiagramContainer> Containers { get; internal set; } = new();
    public List<DiagramHighlight> Highlights { get; internal set; } = new();
    public List<DiagramLink> SkippedLinks { get; } = new();
    public DiagramLayout CreateSnapshot(IEnumerable<DiagramLink>? links = null, bool includePortLabels = true)
    {
        var copy = new DiagramLayout
        {
            Width = Width, Height = Height, LabelWidth = LabelWidth, LabelHeight = LabelHeight,
            RoutingOptions = RoutingOptions with { }, ShowPortChannels = ShowPortChannels, ShowPortLabels = ShowPortLabels
        };
        foreach (var n in Nodes.Values)
            copy.Nodes[n.Id] = new DiagramNode(n.Id, n.Role, n.Location) { Parent = n.Parent, X = n.X, Y = n.Y, W = n.W, H = n.H };
        foreach (var l in links ?? Links)
            copy.Links.Add(new DiagramLink(l.Id, l.A, l.B, includePortLabels ? l.APort : "", includePortLabels ? l.BPort : "",
                l.Kind, l.PortChannelId, l.IsFiber, l.MediaType)
            {
                Points = new List<RoutePoint>(l.Points), ALabel = l.ALabel, BLabel = l.BLabel, ASide = l.ASide, BSide = l.BSide,
                BundleIndex = l.BundleIndex, SourceWire = l.SourceWire is { } wire ? wire with { } : null,
                AChannelLabel = l.AChannelLabel, BChannelLabel = l.BChannelLabel
            });
        copy.Containers = Containers.Select(c => new DiagramContainer(c.Name, c.X, c.Y, c.W, c.H, c.CaptionH)).ToList();
        copy.Highlights = Highlights.Select(h => new DiagramHighlight { X = h.X, Y = h.Y, W = h.W, H = h.H, Text = h.Text, MemberLinkIds = h.MemberLinkIds.ToArray() }).ToList();
        return copy;
    }

    public DiagramLayout CreateExportSnapshot()
    {
        var snapshot = CreateSnapshot(Links.Where(l => ShowPortChannels || !l.IsPortChannel), ShowPortLabels);
        if (!ShowPortChannels) snapshot.Highlights.Clear();
        return snapshot;
    }

    public double Width { get; set; }
    public double Height { get; set; }

    public void RetainSurvivingRoutes(DiagramLayout previous, Link removedWire)
    {
        var routes = previous.Links.Where(link => !ReferenceEquals(link.SourceWire, removedWire))
            .ToLookup(link => (link.A, link.B, link.APort, link.BPort));
        var restoredIds = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var link in Links)
        {
            var original = routes[(link.A, link.B, link.APort, link.BPort)].FirstOrDefault();
            bool reversed = original is null;
            original ??= routes[(link.B, link.A, link.BPort, link.APort)].FirstOrDefault();
            if (original is null) continue;
            link.Points = reversed ? original.Points.AsEnumerable().Reverse().ToList() : new(original.Points);
            link.ALabel = reversed ? original.BLabel : original.ALabel;
            link.BLabel = reversed ? original.ALabel : original.BLabel;
            link.ASide = reversed ? original.BSide : original.ASide;
            link.BSide = reversed ? original.ASide : original.BSide;
            restoredIds.TryAdd(original.Id, link.Id);
        }

        Highlights = previous.Highlights
            .Where(highlight => highlight.MemberLinkIds.All(restoredIds.ContainsKey))
            .Select(highlight => new DiagramHighlight
            {
                X = highlight.X, Y = highlight.Y, W = highlight.W, H = highlight.H, Text = highlight.Text,
                MemberLinkIds = highlight.MemberLinkIds.Select(id => restoredIds[id]).ToArray()
            }).ToList();
    }
}

public static partial class DiagramLayoutEngine
{
    [GeneratedRegex(@"\b(?:acc|access|edge|gf|ff|sf|floor|wing)\b|_(?:acc|asw|gf|ff|sf|cc\d*)_", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ExplicitAccessHostRegex();

    [GeneratedRegex(@"\b(?:core[-_]?2|sec(?:ondary)?[-_]?core|core[-_]?sec)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SecondaryCoreHostRegex();
    private static bool IsLeaf(string role) => 
        role is "AP" or "Campus AP" or "Printer" or "Phone" or "IP Phone" or "IP Phones";

    private static bool IsTop(string role) => 
        role is "Core" or "Core Switch" or "Firewall" or "Router" or "External" or "Unknown" or "WLC" or "WLC Controller";

    private static bool IsExternal(string role) => 
        role is "External" or "Unknown";

    private static int TopOrder(string role) => role switch 
    { 
        "Firewall" => 0, 
        "Router" => 1, 
        "Core" or "Core Switch" => 2, 
        "WLC" or "WLC Controller" => 3, 
        _ => 4 
    };

    private static int TierOf(DiagramNode n) =>
        IsLeaf(n.Role) ? 3 : (IsTop(n.Role) ? 0 : (n.Role is "Distribution" or "Distribution Switch" ? 1 : 2));

    // =====================================================================================
    // Public API
    // =====================================================================================

    /// Full layout: place nodes and containers, then route every link.
    public static DiagramLayout Build(IEnumerable<DiagramNode> nodeList, IEnumerable<DiagramLink> linkList, DiagramOptions? options = null) =>
        Build(nodeList, linkList, options, CancellationToken.None);

    public static DiagramLayout Build(IEnumerable<DiagramNode> nodeList, IEnumerable<DiagramLink> linkList, DiagramOptions? options, CancellationToken token)
    {
        var o = options ?? new DiagramOptions();
        var layout = new DiagramLayout { LabelWidth = o.LabelW, LabelHeight = o.LabelH, RoutingOptions = o with { } };

        var nodes = new Dictionary<string, DiagramNode>(StringComparer.OrdinalIgnoreCase);
        foreach (var n in nodeList) nodes[n.Id] = n;
        if (nodes.Count == 0) return layout;

        var links = new List<DiagramLink>();
        foreach (var l in linkList)
        {
            if (StringComparer.OrdinalIgnoreCase.Equals(l.A, l.B) || !nodes.ContainsKey(l.A) || !nodes.ContainsKey(l.B))
            { 
                layout.SkippedLinks.Add(l); 
                continue; 
            }
            links.Add(l);
        }

        layout.Nodes = nodes;
        layout.Links = links;
        layout.Containers = PlaceNodes(nodes, links, o);
        token.ThrowIfCancellationRequested();
        layout.Highlights = RouteLinks(nodes, links, o, token);
        Normalize(layout, 0.6, o);
        return layout;
    }

    /// Re-route all links after nodes were moved (drag in the preview). Node sizes are kept.
    public static void Reroute(DiagramLayout layout, DiagramOptions? options = null) =>
        Reroute(layout, options, CancellationToken.None);

    public static void Reroute(DiagramLayout layout, DiagramOptions? options, CancellationToken token)
    {
        if (options != null) layout.RoutingOptions = options with { };
        var o = layout.RoutingOptions;
        layout.LabelWidth = o.LabelW;
        layout.LabelHeight = o.LabelH;
        layout.Highlights = RouteLinks(layout.Nodes, layout.Links, o, token);
        // Dragging must also expand export bounds; do not normalize/reposition the user's nodes.
        layout.Width = Math.Max(layout.Width, layout.Nodes.Values.Select(n => n.Right).DefaultIfEmpty(0).Max() + 0.6);
        layout.Height = Math.Max(layout.Height, layout.Nodes.Values.Select(n => n.Bottom).DefaultIfEmpty(0).Max() + 0.6);
        foreach (var container in layout.Containers)
        {
            layout.Width = Math.Max(layout.Width, container.X + container.W + 0.6);
            layout.Height = Math.Max(layout.Height, container.Y + container.H + 0.6);
        }
        foreach (var link in layout.Links)
        {
            foreach (var point in link.Points.Append(link.ALabel).Append(link.BLabel))
            {
                layout.Width = Math.Max(layout.Width, point.X + o.LabelW + 0.6);
                layout.Height = Math.Max(layout.Height, point.Y + o.LabelH + 0.6);
            }
        }
    }

    /// Link segments passing through a node that is not one of the link's own ends. Should be empty.
    public static List<(string LinkId, string NodeId)> FindNodeCrossings(DiagramLayout layout, double eps = 0.02)
    {
        var bad = new List<(string, string)>();
        foreach (var l in layout.Links)
        {
            for (int i = 0; i + 1 < l.Points.Count; i++)
            {
                var p = l.Points[i]; var q = l.Points[i + 1];
                double loX = Math.Min(p.X, q.X), hiX = Math.Max(p.X, q.X);
                double loY = Math.Min(p.Y, q.Y), hiY = Math.Max(p.Y, q.Y);
                foreach (var n in layout.Nodes.Values)
                {
                    if (n.Id == l.A || n.Id == l.B) continue;
                    if (hiX > n.X + eps && loX < n.Right - eps && hiY > n.Y + eps && loY < n.Bottom - eps)
                        bad.Add((l.Id, n.Id));
                }
            }
        }
        return bad;
    }

    // =====================================================================================
    // Placement
    // =====================================================================================

    private sealed record BlockBox(string Name, List<DiagramNode> Nodes, double W, double H);

    private static List<DiagramContainer> PlaceNodes(Dictionary<string, DiagramNode> nodes, List<DiagramLink> links, DiagramOptions o)
    {
        if (nodes.Count == 0) return new List<DiagramContainer>();

        bool hasRealLocations = nodes.Values.Any(n =>
            !string.IsNullOrWhiteSpace(n.Location) &&
            !n.Location.Equals("Unassigned", StringComparison.OrdinalIgnoreCase));

        if (!hasRealLocations)
        {
            return PlaceNodesTree(nodes, links, o);
        }

        // ---- sizes: widen a node so every link on its top/bottom edge gets its own slot
        var topCount = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var botCount = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        void Inc(Dictionary<string, int> d, string k) => d[k] = d.GetValueOrDefault(k) + 1;

        foreach (var l in links)
        {
            var a = nodes[l.A]; var b = nodes[l.B];
            int ta = TierOf(a), tb = TierOf(b);
            if (ta == tb) { Inc(topCount, a.Id); Inc(topCount, b.Id); }
            else if (ta < tb) { Inc(botCount, a.Id); Inc(topCount, b.Id); }
            else { Inc(botCount, b.Id); Inc(topCount, a.Id); }
        }
        foreach (var n in nodes.Values)
        {
            double baseW = IsLeaf(n.Role) ? o.LeafW : o.NodeW;
            double baseH = IsLeaf(n.Role) ? o.LeafH : o.NodeH;
            double need = Math.Max(topCount.GetValueOrDefault(n.Id), botCount.GetValueOrDefault(n.Id)) * o.SlotPitch + 2 * o.SlotMargin;
            // Cards carry the hostname, so a long name widens its card.
            double textNeed = n.Id.Length * 0.095 + 0.6;
            n.W = Math.Max(baseW, Math.Max(need, textNeed));
            n.H = baseH;
            n.Parent = null;
        }

        var adj = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var n in nodes.Values) adj[n.Id] = new List<string>();
        foreach (var l in links) { adj[l.A].Add(l.B); adj[l.B].Add(l.A); }

        // ---- leaves (APs, printers, phones) belong to the switch they hang off
        foreach (var n in nodes.Values.Where(x => IsLeaf(x.Role)))
        {
            var parent = adj[n.Id]
                .Where(m => nodes.ContainsKey(m) && !IsLeaf(nodes[m].Role))
                .OrderBy(m => TierOf(nodes[m]) == 0)          // real switches before core/router
                .ThenBy(m => m, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
            if (parent != null)
            {
                n.Parent = parent;
                n.Location ??= nodes[parent].Location;
            }
        }

        // ---- group into location blocks; core/router/firewall/external form the top rows
        var blocks = new Dictionary<string, List<DiagramNode>>(StringComparer.OrdinalIgnoreCase);
        var tops = new List<DiagramNode>();
        foreach (var n in nodes.Values)
        {
            if (TierOf(n) == 0 && !IsLeaf(n.Role)) tops.Add(n);
            else
            {
                var key = n.Location ?? "Unassigned";
                if (!blocks.TryGetValue(key, out var list)) blocks[key] = list = new List<DiagramNode>();
                list.Add(n);
            }
        }

        var containers = new List<DiagramContainer>();
        var blockBoxes = new List<BlockBox>();

        foreach (var name in blocks.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase))
        {
            var bn = blocks[name];
            var t1 = bn.Where(n => TierOf(n) == 1).OrderBy(n => n.Id, StringComparer.OrdinalIgnoreCase).ToList();
            var t2 = bn.Where(n => TierOf(n) == 2).ToList();
            var lf = bn.Where(n => TierOf(n) == 3).ToList();
            var t1Ids = new HashSet<string>(t1.Select(n => n.Id), StringComparer.OrdinalIgnoreCase);

            int ParentIndex(DiagramNode n)
            {
                int best = t1.Count;
                for (int i = 0; i < t1.Count; i++)
                    if (adj[n.Id].Contains(t1[i].Id)) { best = i; break; }
                return best;
            }
            t2 = t2.OrderBy(ParentIndex).ThenBy(n => n.Id, StringComparer.OrdinalIgnoreCase).ToList();

            var rows = new List<List<DiagramNode>>();
            if (t1.Count > 0) rows.Add(t1);
            for (int i = 0; i < t2.Count; i += o.MaxRowNodes)
                rows.Add(t2.Skip(i).Take(o.MaxRowNodes).ToList());

            var order = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            int k = 0;
            foreach (var r in rows) foreach (var n in r) order[n.Id] = k++;

            foreach (var n in t2)
            {
                var ps = adj[n.Id].Where(m => t1Ids.Contains(m)).OrderBy(m => m, StringComparer.OrdinalIgnoreCase).ToList();
                n.Parent = ps.Count > 0 ? ps[0] : null;
            }
            lf = lf.OrderBy(n => n.Parent != null && order.TryGetValue(n.Parent, out var oi) ? oi : int.MaxValue)
                   .ThenBy(n => n.Id, StringComparer.OrdinalIgnoreCase).ToList();

            // ---- tier rows (local coordinates)
            double y = 0.0;
            var placed = new Dictionary<string, DiagramNode>(StringComparer.OrdinalIgnoreCase);
            double? t1Right = null;
            foreach (var r in rows)
            {
                double rh = r.Max(n => n.H);
                double? cursor = null;
                foreach (var n in r)
                {
                    double want;
                    if (n.Parent != null && placed.TryGetValue(n.Parent, out var pn)) want = pn.CenterX - n.W / 2;
                    else if (t1Right != null && TierOf(n) == 2) want = t1Right.Value + o.HGap;   // never sit under a distribution node it is not linked to
                    else want = 0;

                    double x = cursor == null ? want : Math.Max(want, cursor.Value + o.HGap);
                    n.X = x; n.Y = y;
                    cursor = x + n.W;
                    placed[n.Id] = n;
                }
                if (r.All(n => TierOf(n) == 1)) t1Right = r.Max(n => n.Right);
                y += rh + o.TierGap;
            }

            // ---- leaf rows: one group per parent, centred under the parent
            var groups = lf.GroupBy(n => n.Parent ?? "").ToList();
            var glist = groups
                .OrderBy(g => placed.TryGetValue(g.Key, out var p) ? p.CenterX : 1e9)
                .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var pieces = new List<(string Parent, List<DiagramNode> Leaves)>();
            foreach (var g in glist)
            {
                var ls = g.ToList();
                for (int i = 0; i < ls.Count; i += o.MaxLeafRow)
                    pieces.Add((g.Key, ls.Skip(i).Take(o.MaxLeafRow).ToList()));
            }

            double GroupW(List<DiagramNode> ls) => ls.Sum(n => n.W) + (ls.Count - 1) * o.HGap;

            var leafRows = new List<List<(string Parent, List<DiagramNode> Leaves)>>();
            var cur = new List<(string Parent, List<DiagramNode> Leaves)>();
            double curW = 0.0;
            foreach (var piece in pieces)
            {
                double w = GroupW(piece.Leaves);
                if (cur.Count > 0 && curW + o.HGap + w > o.MaxLeafRowW)
                {
                    leafRows.Add(cur); cur = new(); curW = 0.0;
                }
                cur.Add(piece);
                curW += w + (cur.Count > 1 ? o.HGap : 0);
            }
            if (cur.Count > 0) leafRows.Add(cur);

            foreach (var lrow in leafRows)
            {
                double rh = lrow.Max(p => p.Leaves.Max(n => n.H));
                double? cursor = null;
                foreach (var (parent, ls) in lrow)
                {
                    double w = GroupW(ls);
                    double want = placed.TryGetValue(parent, out var pn)
                        ? pn.CenterX - w / 2
                        : (cursor == null ? 0 : cursor.Value + o.HGap);
                    double x = cursor == null ? want : Math.Max(want, cursor.Value + o.HGap);
                    foreach (var n in ls)
                    {
                        n.X = x; n.Y = y;
                        placed[n.Id] = n;
                        x += n.W + o.HGap;
                    }
                    cursor = x - o.HGap;
                }
                y += rh + o.TierGap;
            }
            y -= o.TierGap;

            double minX = bn.Min(n => n.X), maxX = bn.Max(n => n.Right);
            foreach (var n in bn) n.X -= minX;
            blockBoxes.Add(new BlockBox(name, bn, maxX - minX, y));
        }

        // ---- arrange blocks left to right, wrapping into bands
        var bands = new List<(List<BlockBox> Blocks, double Width)>();
        var curBand = new List<BlockBox>();
        double curBandW = 0;
        foreach (var bb in blockBoxes)
        {
            double bw = bb.W + 2 * o.Pad;
            if (curBand.Count > 0 && curBandW + bw + o.BlockGap > o.MaxCanvasW)
            {
                bands.Add((curBand, curBandW)); curBand = new(); curBandW = 0;
            }
            curBand.Add(bb);
            curBandW += bw + (curBand.Count > 1 ? o.BlockGap : 0);
        }
        if (curBand.Count > 0) bands.Add((curBand, curBandW));

        double canvasW = bands.Count > 0 ? bands.Max(b => b.Width) : 0;
        double bandY = 0.0;
        foreach (var (bandBlocks, _) in bands)
        {
            double x0 = 0.0, bandH = 0.0;
            foreach (var bb in bandBlocks)
            {
                double cx0 = x0 + o.Pad, cy0 = bandY + o.Pad;
                foreach (var n in bb.Nodes) { n.X += cx0; n.Y += cy0; }
                double cw = bb.W + 2 * o.Pad;
                double ch = bb.H + 2 * o.Pad + o.CaptionH;
                containers.Add(new DiagramContainer(bb.Name, x0, bandY, cw, ch, o.CaptionH));
                x0 += cw + o.BlockGap;
                bandH = Math.Max(bandH, ch);
            }
            bandY += bandH + o.BandGap;
        }

        // ---- top rows: externals above; core/routers/firewalls below them, routers hugging the core
        var ext = tops.Where(n => IsExternal(n.Role)).OrderBy(n => n.Id, StringComparer.OrdinalIgnoreCase).ToList();
        var midAll = tops.Where(n => !IsExternal(n.Role)).ToList();
        var cores = midAll.Where(n => n.Role is "Core" or "Core Switch").OrderBy(n => n.Id, StringComparer.OrdinalIgnoreCase).ToList();
        var others = midAll.Where(n => n.Role is not "Core" and not "Core Switch")
                           .OrderBy(n => TopOrder(n.Role)).ThenBy(n => n.Id, StringComparer.OrdinalIgnoreCase).ToList();
        var mid = new List<DiagramNode>(cores);
        for (int i = 0; i < others.Count; i++)
        {
            if (i % 2 == 0) mid.Add(others[i]); else mid.Insert(0, others[i]);
        }

        double RowW(List<DiagramNode> r) => r.Sum(n => n.W) + o.TopGap * Math.Max(r.Count - 1, 0);
        double midW = RowW(mid), extW = RowW(ext);
        double span = Math.Max(canvasW, Math.Max(midW, extW));

        double ty = 0.0;
        if (ext.Count > 0)
        {
            double x = (span - extW) / 2;
            foreach (var n in ext) { n.X = x; n.Y = ty; x += n.W + o.TopGap; }
            ty += ext.Max(n => n.H) + o.TierGap;
        }
        double midBottom = ty;
        if (mid.Count > 0)
        {
            double x = (span - midW) / 2;
            foreach (var n in mid) { n.X = x; n.Y = ty; x += n.W + o.TopGap; }
            midBottom = ty + mid.Max(n => n.H);
        }

        if (tops.Count > 0)
        {
            double shift = midBottom + o.BandGap;
            foreach (var c in containers) c.Y += shift;
            foreach (var bb in blockBoxes) foreach (var n in bb.Nodes) n.Y += shift;
        }
        return containers;
    }

    private sealed class SwitchCluster
    {
        public required DiagramNode Switch { get; init; }
        public required List<List<DiagramNode>> LeafRows { get; init; }
        public double X { get; set; }
        public double Y { get; set; }
        public double W { get; init; }
        public double H { get; init; }
        public double Right => X + W;
        public double Bottom => Y + H;
        public double CenterX => X + W / 2.0;
    }

    private sealed class SubtreeBlock
    {
        public required DiagramNode Root { get; init; }
        public List<SwitchCluster> RootRowClusters { get; init; } = new();
        public List<SubtreeBlock> DirectChildren { get; init; } = new();
        public List<SwitchCluster> AllClusters { get; init; } = new();
        public int DepthRows { get; set; } = 1;

        public double RootLeft => RootRowClusters.Min(c => c.X);
        public double RootRight => RootRowClusters.Max(c => c.Right);
        public double RootCenterX => (RootLeft + RootRight) / 2.0;
        public double MinX => AllClusters.Min(c => c.X);
        public double MaxRight => AllClusters.Max(c => c.Right);
        public double MaxBottom => AllClusters.Max(c => c.Bottom);

        public void Shift(double dx, double dy)
        {
            foreach (var c in AllClusters)
            {
                c.X += dx;
                c.Y += dy;
            }
        }
    }

    private static List<DiagramContainer> PlaceNodesTree(Dictionary<string, DiagramNode> nodes, List<DiagramLink> links, DiagramOptions o)
    {
        if (nodes.Count == 0) return new List<DiagramContainer>();

        // 1. Adjacency (with multiplicity and distinct neighbors)
        var adj = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var uniqueAdj = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        var pairLinkCount = new Dictionary<(string, string), int>();
        foreach (var n in nodes.Values)
        {
            adj[n.Id] = new List<string>();
            uniqueAdj[n.Id] = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }
        foreach (var l in links)
        {
            adj[l.A].Add(l.B);
            adj[l.B].Add(l.A);
            uniqueAdj[l.A].Add(l.B);
            uniqueAdj[l.B].Add(l.A);
            var k1 = (l.A.ToUpperInvariant(), l.B.ToUpperInvariant());
            var k2 = (l.B.ToUpperInvariant(), l.A.ToUpperInvariant());
            pairLinkCount[k1] = pairLinkCount.GetValueOrDefault(k1) + 1;
            pairLinkCount[k2] = pairLinkCount.GetValueOrDefault(k2) + 1;
        }
        int PairLinks(string a, string b) => pairLinkCount.GetValueOrDefault((a.ToUpperInvariant(), b.ToUpperInvariant()));

        // 2. Classify leaves and assign parents
        var leaves = new List<DiagramNode>();
        var nonLeaves = new List<DiagramNode>();

        foreach (var n in nodes.Values)
        {
            bool isExplicitLeaf = IsLeaf(n.Role);
            bool isEndpoint = !isExplicitLeaf && (n.Role is "External" or "Unknown") && uniqueAdj[n.Id].Count <= 1;

            if (isExplicitLeaf || isEndpoint)
            {
                leaves.Add(n);
                var parent = uniqueAdj[n.Id]
                    .Where(m => nodes.ContainsKey(m) && !IsLeaf(nodes[m].Role))
                    .OrderBy(m => nodes[m].Role is "Access" or "Access Switch" ? 0 : (nodes[m].Role is "Distribution" or "Distribution Switch" ? 1 : 2))
                    .ThenBy(m => m, StringComparer.OrdinalIgnoreCase)
                    .FirstOrDefault();

                // If connected to a leaf (e.g. unknown device plugged into an AP), inherit the neighbor's parent or cluster
                if (string.IsNullOrEmpty(parent))
                {
                    var leafNeighbor = uniqueAdj[n.Id]
                        .FirstOrDefault(m => nodes.ContainsKey(m) && !string.IsNullOrEmpty(nodes[m].Parent));
                    if (leafNeighbor != null) parent = nodes[leafNeighbor].Parent;
                }
                if (string.IsNullOrEmpty(parent))
                {
                    parent = uniqueAdj[n.Id].FirstOrDefault(m => nodes.ContainsKey(m));
                }

                n.Parent = parent;
            }
            else
            {
                nonLeaves.Add(n);
            }
        }

        var leafIdSet = new HashSet<string>(leaves.Select(l => l.Id), StringComparer.OrdinalIgnoreCase);

        // 3. Calculate node sizes based on port density and hostname length
        foreach (var n in nodes.Values)
        {
            double baseW = IsLeaf(n.Role) ? o.LeafW : o.NodeW;
            double baseH = IsLeaf(n.Role) ? o.LeafH : o.NodeH;
            int nonLeafLinks = adj[n.Id].Count(nb => !leafIdSet.Contains(nb));
            int leafLinks = adj[n.Id].Count - nonLeafLinks;
            int maxEdgeLinks = Math.Max(nonLeafLinks, leafLinks);
            double need = maxEdgeLinks * o.SlotPitch + 2 * o.SlotMargin;
            double textNeed = (n.Id.Length * 0.095) + 0.6;
            n.W = Math.Max(baseW, Math.Max(need, textNeed));
            n.H = baseH;
            if (!leafIdSet.Contains(n.Id)) n.Parent = null;
        }

        // 4. Identify Tier-0 Routers/Firewalls, Core Switch, and Core-Row Side Peers
        var routers = nonLeaves
            .Where(n => n.Role is "Router" or "Firewall")
            .OrderBy(n => n.Id, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var switches = nonLeaves
            .Where(n => n.Role is not "Router" and not "Firewall")
            .ToList();

        DiagramNode? coreSwitch = switches
            .Where(n => n.Role is "Core" or "Core Switch")
            .OrderByDescending(s => uniqueAdj[s.Id].Count(m => !leafIdSet.Contains(m)))
            .ThenBy(s => s.Id, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();

        if (coreSwitch == null && switches.Count > 0)
        {
            coreSwitch = switches
                .OrderByDescending(s => uniqueAdj[s.Id].Count(m => !leafIdSet.Contains(m)))
                .ThenByDescending(s => adj[s.Id].Count)
                .ThenBy(s => s.Id, StringComparer.OrdinalIgnoreCase)
                .First();
        }

        var leftCorePeers = new List<DiagramNode>();
        var rightCorePeers = new List<DiagramNode>();
        var treeSwitches = new List<DiagramNode>();

        foreach (var s in switches)
        {
            if (coreSwitch != null && s.Id.Equals(coreSwitch.Id, StringComparison.OrdinalIgnoreCase)) continue;

            var swNeighbors = uniqueAdj[s.Id]
                .Where(nb => !leafIdSet.Contains(nb) && nodes[nb].Role is not "Router" and not "Firewall")
                .ToList();

            bool isWlcOrServer = s.Role.Contains("WLC", StringComparison.OrdinalIgnoreCase) ||
                                 s.Id.Contains("WLC", StringComparison.OrdinalIgnoreCase) ||
                                 s.Role.Contains("Controller", StringComparison.OrdinalIgnoreCase) ||
                                 s.Id.Contains("Server", StringComparison.OrdinalIgnoreCase);

            bool isSecondaryCore = (s.Role is "Core" or "Core Switch" || SecondaryCoreHostRegex().IsMatch(s.Id)) &&
                                   !ExplicitAccessHostRegex().IsMatch(s.Id);

            if (coreSwitch != null && isWlcOrServer && swNeighbors.Count == 1 &&
                swNeighbors[0].Equals(coreSwitch.Id, StringComparison.OrdinalIgnoreCase))
            {
                leftCorePeers.Add(s);
            }
            else if (coreSwitch != null && isSecondaryCore &&
                     swNeighbors.Any(nb => nb.Equals(coreSwitch.Id, StringComparison.OrdinalIgnoreCase)))
            {
                rightCorePeers.Add(s);
            }
            else
            {
                treeSwitches.Add(s);
            }
        }

        leftCorePeers = leftCorePeers.OrderBy(s => s.Id, StringComparer.OrdinalIgnoreCase).ToList();
        rightCorePeers = rightCorePeers.OrderBy(s => s.Id, StringComparer.OrdinalIgnoreCase).ToList();

        // 5. Leaf clusters per switch
        var leavesByParent = leaves
            .Where(l => !string.IsNullOrEmpty(l.Parent))
            .GroupBy(l => l.Parent!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.OrderBy(l => l.Id, StringComparer.OrdinalIgnoreCase).ToList(), StringComparer.OrdinalIgnoreCase);

        SwitchCluster BuildSwitchCluster(DiagramNode sw)
        {
            var swLeaves = leavesByParent.TryGetValue(sw.Id, out var found) ? found : new List<DiagramNode>();
            var rows = new List<List<DiagramNode>>();
            for (int i = 0; i < swLeaves.Count; i += o.MaxLeafRow)
                rows.Add(swLeaves.Skip(i).Take(o.MaxLeafRow).ToList());

            double maxRowW = 0;
            foreach (var r in rows)
            {
                double rw = r.Sum(l => l.W) + (r.Count - 1) * o.HGap;
                maxRowW = Math.Max(maxRowW, rw);
            }

            double clusterW = Math.Max(sw.W, maxRowW);
            double clusterH = sw.H;
            if (rows.Count > 0)
            {
                double switchLeafGap = Math.Max(o.TierGap, o.LabelW * 2.5 + 0.8);
                clusterH += switchLeafGap + rows.Count * o.LeafH + Math.Max(0, rows.Count - 1) * switchLeafGap;
            }
            return new SwitchCluster { Switch = sw, LeafRows = rows, W = clusterW, H = clusterH };
        }

        // 6. Build Root-to-Leaf BFS Hierarchy across treeSwitches
        var treeSwitchSet = new HashSet<string>(treeSwitches.Select(s => s.Id), StringComparer.OrdinalIgnoreCase);
        var bfsDist = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var treeParent = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var treeChildren = new Dictionary<string, List<DiagramNode>>(StringComparer.OrdinalIgnoreCase);
        var switchById = switches.ToDictionary(s => s.Id, StringComparer.OrdinalIgnoreCase);

        foreach (var s in switches) treeChildren[s.Id] = new List<DiagramNode>();

        var bfsQueue = new Queue<string>();
        if (coreSwitch != null)
        {
            bfsDist[coreSwitch.Id] = 0;
            bfsQueue.Enqueue(coreSwitch.Id);
            foreach (var rp in rightCorePeers)
            {
                bfsDist[rp.Id] = 0;
                bfsQueue.Enqueue(rp.Id);
            }
        }
        else
        {
            foreach (var r in routers)
            {
                bfsDist[r.Id] = 0;
                treeChildren[r.Id] = new List<DiagramNode>();
                bfsQueue.Enqueue(r.Id);
            }
        }

        while (bfsQueue.Count > 0)
        {
            string curr = bfsQueue.Dequeue();
            int nextDist = bfsDist[curr] + 1;
            foreach (var nb in uniqueAdj[curr].OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                if (!treeSwitchSet.Contains(nb) || bfsDist.ContainsKey(nb)) continue;
                bfsDist[nb] = nextDist;
                bfsQueue.Enqueue(nb);
            }
        }

        // Handle any disconnected components deterministically
        foreach (var s in treeSwitches.OrderByDescending(x => uniqueAdj[x.Id].Count).ThenBy(x => x.Id, StringComparer.OrdinalIgnoreCase))
        {
            if (bfsDist.ContainsKey(s.Id)) continue;
            bfsDist[s.Id] = 1;
            bfsQueue.Enqueue(s.Id);
            while (bfsQueue.Count > 0)
            {
                string curr = bfsQueue.Dequeue();
                int nextDist = bfsDist[curr] + 1;
                foreach (var nb in uniqueAdj[curr].OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    if (!treeSwitchSet.Contains(nb) || bfsDist.ContainsKey(nb)) continue;
                    bfsDist[nb] = nextDist;
                    bfsQueue.Enqueue(nb);
                }
            }
        }

        int RolePriority(string id)
        {
            if (coreSwitch != null && id.Equals(coreSwitch.Id, StringComparison.OrdinalIgnoreCase)) return 3;
            if (!nodes.TryGetValue(id, out var n)) return 0;
            return n.Role is "Distribution" or "Distribution Switch" ? 2 : 1;
        }

        foreach (var s in treeSwitches.OrderBy(x => bfsDist[x.Id]).ThenBy(x => x.Id, StringComparer.OrdinalIgnoreCase))
        {
            int d = bfsDist[s.Id];
            var parentCandidates = uniqueAdj[s.Id]
                .Where(nb => bfsDist.TryGetValue(nb, out int nd) && nd == d - 1 && treeChildren.ContainsKey(nb))
                .OrderByDescending(RolePriority)
                .ThenByDescending(nb => PairLinks(s.Id, nb))
                .ThenByDescending(nb => uniqueAdj[nb].Count(m => !leafIdSet.Contains(m)))
                .ThenBy(nb => nb, StringComparer.OrdinalIgnoreCase)
                .ToList();

            string? chosenParent = parentCandidates.FirstOrDefault() ?? coreSwitch?.Id;
            if (chosenParent != null && treeChildren.TryGetValue(chosenParent, out var chList))
            {
                treeParent[s.Id] = chosenParent;
                chList.Add(s);
            }
        }

        // 7. Loop / Ring & 1-to-1 Tail Companion Promotion
        var leftCompanions = new Dictionary<string, List<DiagramNode>>(StringComparer.OrdinalIgnoreCase);
        var rightCompanions = new Dictionary<string, List<DiagramNode>>(StringComparer.OrdinalIgnoreCase);
        var promotedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in switches)
        {
            leftCompanions[s.Id] = new List<DiagramNode>();
            rightCompanions[s.Id] = new List<DiagramNode>();
        }

        // Process bottom-up by BFS distance
        var bottomUpSwitches = treeSwitches
            .OrderByDescending(s => bfsDist.GetValueOrDefault(s.Id, 1))
            .ThenBy(s => s.Id, StringComparer.OrdinalIgnoreCase)
            .ToList();

        // 7A. Triangle / Ring Cycle Promotion: if node U has two children B and C connected to each other (U - B - C - U loop),
        // promote [outer, inner] to left horizontal companions of U so the ring lies flat on U's row.
        foreach (var u in bottomUpSwitches)
        {
            if (promotedIds.Contains(u.Id)) continue;
            var children = treeChildren[u.Id];
            if (children.Count < 2) continue;

            for (int i = 0; i < children.Count; i++)
            {
                var b = children[i];
                if (promotedIds.Contains(b.Id)) continue;
                var c = children.Skip(i + 1).FirstOrDefault(cand =>
                    !promotedIds.Contains(cand.Id) && uniqueAdj[b.Id].Contains(cand.Id));
                if (c == null) continue;

                // Place the one with more children on the outside left, and the zero-child bridge between it and U
                var (outer, inner) = treeChildren[b.Id].Count >= treeChildren[c.Id].Count ? (b, c) : (c, b);
                leftCompanions[u.Id].Add(outer);
                leftCompanions[u.Id].Add(inner);
                promotedIds.Add(outer.Id);
                promotedIds.Add(inner.Id);
                children.Remove(outer);
                children.Remove(inner);
                break;
            }
        }

        // 7B. 1-to-1 Leaf-Switch Tail Promotion:
        // If a degree-1 leaf switch Y (no switch children, no AP/phone leaves, no extra cross-edges) hangs off X:
        // - If X is a hub (has ring companions or >= 3 remaining switch children), attach Y on the right of X.
        // - If X has only Y as its single child, no AP/phone leaves, and X's parent has >= 2 children, pair [X, Y] horizontally.
        foreach (var u in bottomUpSwitches)
        {
            if (promotedIds.Contains(u.Id)) continue;
            var children = treeChildren[u.Id];
            if (children.Count == 0) continue;

            bool IsPureDegreeOneLeafSwitch(DiagramNode cand) =>
                !promotedIds.Contains(cand.Id) &&
                treeChildren[cand.Id].Count == 0 &&
                leftCompanions[cand.Id].Count == 0 &&
                rightCompanions[cand.Id].Count == 0 &&
                !leavesByParent.ContainsKey(cand.Id) &&
                uniqueAdj[cand.Id].Count(nb => !leafIdSet.Contains(nb)) == 1;

            if ((leftCompanions[u.Id].Count > 0 || children.Count >= 3) && rightCompanions[u.Id].Count == 0)
            {
                var tailLeaf = children.LastOrDefault(IsPureDegreeOneLeafSwitch);
                if (tailLeaf != null && (leftCompanions[u.Id].Count > 0 || children.Count - 1 >= 2))
                {
                    rightCompanions[u.Id].Add(tailLeaf);
                    promotedIds.Add(tailLeaf.Id);
                    children.Remove(tailLeaf);
                }
            }
            else if (children.Count == 1 &&
                     leftCompanions[u.Id].Count == 0 &&
                     rightCompanions[u.Id].Count == 0 &&
                     !leavesByParent.ContainsKey(u.Id) &&
                     IsPureDegreeOneLeafSwitch(children[0]) &&
                     treeParent.TryGetValue(u.Id, out var pId) &&
                     treeChildren.TryGetValue(pId, out var siblings) &&
                     siblings.Count >= 2)
            {
                var tailLeaf = children[0];
                rightCompanions[u.Id].Add(tailLeaf);
                promotedIds.Add(tailLeaf.Id);
                children.RemoveAt(0);
            }
        }

        // 8. Recursive Subtree Builder with Multi-Row Stacking & Contour Compaction
        double companionGap = Math.Max(o.HGap * 1.8, o.LabelW * 2.2 + 0.30);
        double siblingGap = o.HGap * 1.65;
        double rowVerticalGap = o.TierGap * 1.15;

        SubtreeBlock BuildSubtree(DiagramNode u, int depthFromCore)
        {
            var block = new SubtreeBlock { Root = u };
            var rowNodes = new List<DiagramNode>();
            rowNodes.AddRange(leftCompanions[u.Id]);
            rowNodes.Add(u);
            rowNodes.AddRange(rightCompanions[u.Id]);

            double rx = 0;
            foreach (var rn in rowNodes)
            {
                if (rx > 0) rx += companionGap;
                var cl = BuildSwitchCluster(rn);
                cl.X = rx;
                cl.Y = 0;
                rx += cl.W;
                block.RootRowClusters.Add(cl);
                block.AllClusters.Add(cl);
            }

            double rootRowH = block.RootRowClusters.Max(c => c.H);
            double childStartY = rootRowH + rowVerticalGap;

            // Collect child subtrees from left companions and primary node u
            var leftChildBlocks = new List<(SwitchCluster Anchor, SubtreeBlock Child)>();
            foreach (var lc in leftCompanions[u.Id])
            {
                var anchorCluster = block.RootRowClusters.First(c => c.Switch.Id.Equals(lc.Id, StringComparison.OrdinalIgnoreCase));
                foreach (var ch in treeChildren[lc.Id].Where(c => !promotedIds.Contains(c.Id)).OrderBy(c => c.Id, StringComparer.OrdinalIgnoreCase))
                {
                    leftChildBlocks.Add((anchorCluster, BuildSubtree(ch, depthFromCore + 1)));
                }
            }

            var mainChildBlocks = treeChildren[u.Id]
                .Where(c => !promotedIds.Contains(c.Id))
                .OrderBy(c => c.Id, StringComparer.OrdinalIgnoreCase)
                .Select(ch => BuildSubtree(ch, depthFromCore + 1))
                .ToList();

            if (leftChildBlocks.Count == 0 && mainChildBlocks.Count == 0)
            {
                block.DepthRows = 1;
                return block;
            }

            int maxCols = depthFromCore == 0 ? Math.Max(6, o.MaxRowNodes) : 4;

            // Case 1: Branch switch with > maxCols children -> stack flat children into compact rows
            // and place any 2-row child subtrees alongside the stacked flat rows!
            if (depthFromCore >= 1 && leftChildBlocks.Count == 0 && mainChildBlocks.Count > maxCols)
            {
                var flat = mainChildBlocks
                    .Where(b => b.DepthRows == 1)
                    .OrderBy(b => b.RootRowClusters.Count)
                    .ThenBy(b => b.Root.Id, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                var tall = mainChildBlocks.Where(b => b.DepthRows > 1).ToList();

                int tallCols = Math.Min(tall.Count, Math.Max(0, maxCols - 2));
                int flatColsPerRow = Math.Max(2, maxCols - tallCols);

                var flatRows = new List<List<SubtreeBlock>>();
                var currentFlatRow = new List<SubtreeBlock>();
                int currentRowWeight = 0;
                foreach (var fb in flat)
                {
                    int w = Math.Max(1, fb.RootRowClusters.Count);
                    if (currentFlatRow.Count > 0 && currentRowWeight + w > flatColsPerRow)
                    {
                        flatRows.Add(currentFlatRow);
                        currentFlatRow = new List<SubtreeBlock>();
                        currentRowWeight = 0;
                    }
                    currentFlatRow.Add(fb);
                    currentRowWeight += w;
                }
                if (currentFlatRow.Count > 0) flatRows.Add(currentFlatRow);

                double stackedGap = Math.Max(siblingGap, 1.35);
                double curY = childStartY;
                double flatGridMaxRight = 0;

                for (int rIdx = 0; rIdx < flatRows.Count; rIdx++)
                {
                    var fRow = flatRows[rIdx];
                    double cx = 0;
                    double rowH = 0;
                    foreach (var fb in fRow)
                    {
                        if (cx > 0) cx += stackedGap;
                        fb.Shift(cx - fb.MinX, curY);
                        cx = fb.MaxRight;
                        rowH = Math.Max(rowH, fb.AllClusters.Max(c => c.H));
                        block.DirectChildren.Add(fb);
                        block.AllClusters.AddRange(fb.AllClusters);
                    }
                    flatGridMaxRight = Math.Max(flatGridMaxRight, cx);
                    curY += rowH + rowVerticalGap;
                }

                // Place tall children as columns immediately to the right of the stacked flat grid
                double tallX = flatGridMaxRight > 0 ? flatGridMaxRight + stackedGap : 0;
                foreach (var tb in tall)
                {
                    tb.Shift(tallX - tb.MinX, childStartY);
                    tallX = tb.MaxRight + stackedGap;
                    block.DirectChildren.Add(tb);
                    block.AllClusters.AddRange(tb.AllClusters);
                }

                // Center root row over the first row of children
                double childrenMinX = block.AllClusters.Where(c => c.Y >= childStartY - 0.01).Min(c => c.X);
                double childrenMaxX = block.AllClusters.Where(c => c.Y >= childStartY - 0.01).Max(c => c.Right);
                double wantRootCenter = (childrenMinX + childrenMaxX) / 2.0;
                double rootShift = wantRootCenter - block.RootCenterX;
                foreach (var rc in block.RootRowClusters) rc.X += rootShift;

                block.DepthRows = 1 + Math.Max(flatRows.Count, tall.Count > 0 ? tall.Max(t => t.DepthRows) : 1);
                return block;
            }

            // Case 2: Standard or contour-compacted sibling placement
            var orderedChildren = new List<(SwitchCluster? Anchor, SubtreeBlock Child)>();
            foreach (var item in leftChildBlocks) orderedChildren.Add((item.Anchor, item.Child));

            var primaryCluster = block.RootRowClusters.First(c => c.Switch.Id.Equals(u.Id, StringComparison.OrdinalIgnoreCase));
            foreach (var mb in mainChildBlocks)
                orderedChildren.Add((leftChildBlocks.Count > 0 ? primaryCluster : null, mb));

            var placedChildClusters = new List<SwitchCluster>();
            SubtreeBlock? prevChild = null;

            foreach (var (anchor, child) in orderedChildren)
            {
                // Shift child vertically to childStartY first
                child.Shift(-child.RootCenterX, childStartY);

                double wantCenter = anchor != null ? anchor.CenterX : 0;
                double minDx = wantCenter;

                if (prevChild != null)
                {
                    // Root row of child must stay to the right of prevChild's root row
                    double rootClearDx = (prevChild.RootRight + siblingGap) - child.RootLeft;
                    minDx = anchor != null ? Math.Max(wantCenter, rootClearDx) : rootClearDx;

                    // Per-depth contour check across all placed sibling clusters
                    foreach (var existing in placedChildClusters)
                    {
                        foreach (var cand in child.AllClusters)
                        {
                            bool yOverlap = existing.Y < cand.Bottom + 0.35 && cand.Y < existing.Bottom + 0.35;
                            if (yOverlap)
                            {
                                double reqDx = (existing.Right + siblingGap) - cand.X;
                                if (reqDx > minDx) minDx = reqDx;
                            }
                        }
                    }
                }

                child.Shift(minDx, 0);
                placedChildClusters.AddRange(child.AllClusters);
                block.DirectChildren.Add(child);
                block.AllClusters.AddRange(child.AllClusters);
                prevChild = child;
            }

            // If no explicit per-companion anchors, center root row over direct child roots
            if (leftChildBlocks.Count == 0 && block.DirectChildren.Count > 0)
            {
                double firstCenter = block.DirectChildren.First().RootCenterX;
                double lastCenter = block.DirectChildren.Last().RootCenterX;
                double wantRootCenter = (firstCenter + lastCenter) / 2.0;
                double rootShift = wantRootCenter - block.RootCenterX;
                foreach (var rc in block.RootRowClusters) rc.X += rootShift;
            }

            block.DepthRows = 1 + block.DirectChildren.Max(c => c.DepthRows);
            return block;
        }

        // Build all top-level subtrees under Core (or top switches)
        var topLevelSubtrees = new List<SubtreeBlock>();
        if (coreSwitch != null)
        {
            var rawCoreChildren = new List<DiagramNode>();
            rawCoreChildren.AddRange(treeChildren[coreSwitch.Id].Where(c => !promotedIds.Contains(c.Id)));
            foreach (var rp in rightCorePeers)
                rawCoreChildren.AddRange(treeChildren[rp.Id].Where(c => !promotedIds.Contains(c.Id)));

            var builtChildren = rawCoreChildren
                .Select(ch => BuildSubtree(ch, 1))
                .ToList();

            // Interleave tall branch subtrees with flat subtrees so tall subtrees can expand underneath flat siblings
            var tallBranches = builtChildren
                .Where(b => b.DepthRows > 1)
                .OrderByDescending(b => b.AllClusters.Count)
                .ThenBy(b => b.Root.Id, StringComparer.OrdinalIgnoreCase)
                .ToList();
            var flatBranches = builtChildren
                .Where(b => b.DepthRows == 1)
                .OrderBy(b => b.Root.Id, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (tallBranches.Count >= 1 && flatBranches.Count >= 2)
            {
                // Place 1 flat sibling before the first tall branch, then remaining flat siblings before subsequent tall branches
                topLevelSubtrees.Add(flatBranches[0]);
                topLevelSubtrees.Add(tallBranches[0]);
                for (int i = 1; i < flatBranches.Count; i++)
                    topLevelSubtrees.Add(flatBranches[i]);
                for (int i = 1; i < tallBranches.Count; i++)
                    topLevelSubtrees.Add(tallBranches[i]);
            }
            else
            {
                topLevelSubtrees.AddRange(builtChildren);
            }
        }
        else
        {
            foreach (var r in routers)
            {
                foreach (var ch in treeChildren[r.Id].Where(c => !promotedIds.Contains(c.Id)))
                    topLevelSubtrees.Add(BuildSubtree(ch, 1));
            }
        }

        // Pack topLevelSubtrees into rows of at most MaxRowNodes using Per-Depth Contour Compaction
        int maxTopPerRow = Math.Max(1, o.MaxRowNodes);
        var topSubtreeRows = new List<List<SubtreeBlock>>();
        for (int i = 0; i < topLevelSubtrees.Count; i += maxTopPerRow)
            topSubtreeRows.Add(topLevelSubtrees.Skip(i).Take(maxTopPerRow).ToList());

        var allPlacedTreeClusters = new List<SwitchCluster>();
        double localTreeY = 0;

        foreach (var sRow in topSubtreeRows)
        {
            var rowPlaced = new List<SwitchCluster>();
            SubtreeBlock? prev = null;
            foreach (var sb in sRow)
            {
                sb.Shift(-sb.RootCenterX, localTreeY);
                double dx = 0;
                if (prev != null)
                {
                    dx = (prev.RootRight + siblingGap) - sb.RootLeft;
                    foreach (var existing in rowPlaced)
                    {
                        foreach (var cand in sb.AllClusters)
                        {
                            bool yOverlap = existing.Y < cand.Bottom + 0.35 && cand.Y < existing.Bottom + 0.35;
                            if (yOverlap)
                            {
                                double reqDx = (existing.Right + siblingGap) - cand.X;
                                if (reqDx > dx) dx = reqDx;
                            }
                        }
                    }
                }
                sb.Shift(dx, 0);
                rowPlaced.AddRange(sb.AllClusters);
                allPlacedTreeClusters.AddRange(sb.AllClusters);
                prev = sb;
            }

            if (rowPlaced.Count > 0)
            {
                double rowMinX = rowPlaced.Min(c => c.X);
                foreach (var c in rowPlaced) c.X -= rowMinX;
                localTreeY = rowPlaced.Max(c => c.Bottom) + rowVerticalGap * 1.25;
            }
        }

        double treeTotalW = allPlacedTreeClusters.Count > 0
            ? allPlacedTreeClusters.Max(c => c.Right) - allPlacedTreeClusters.Min(c => c.X)
            : 0;

        // 9. Core Row & Router Row Sizing and Placement
        var coreLeaves = coreSwitch != null
            ? leaves.Where(l => l.Parent == coreSwitch.Id).OrderBy(l => IsLeaf(l.Role) ? 0 : 1).ThenBy(l => l.Id, StringComparer.OrdinalIgnoreCase).ToList()
            : new List<DiagramNode>();

        var coreLeafRows = new List<List<DiagramNode>>();
        for (int i = 0; i < coreLeaves.Count; i += 4)
            coreLeafRows.Add(coreLeaves.Skip(i).Take(4).ToList());

        double coreLeavesW = 0;
        foreach (var r in coreLeafRows)
        {
            double rw = r.Sum(l => l.W) + (r.Count - 1) * o.HGap;
            coreLeavesW = Math.Max(coreLeavesW, rw);
        }

        double leftPeersW = leftCorePeers.Count > 0
            ? leftCorePeers.Sum(p => p.W) + (leftCorePeers.Count - 1) * o.TopGap
            : 0;
        double coreW = coreSwitch?.W ?? 0;
        double rightPeersW = rightCorePeers.Count > 0
            ? rightCorePeers.Sum(p => p.W) + (rightCorePeers.Count - 1) * o.TopGap
            : 0;

        double midRowW = (coreLeavesW > 0 ? coreLeavesW + o.TopGap : 0) +
                         (leftPeersW > 0 ? leftPeersW + o.TopGap : 0) +
                         coreW +
                         (rightPeersW > 0 ? o.TopGap + rightPeersW : 0);

        double routersW = routers.Count > 0
            ? routers.Sum(r => r.W) + (routers.Count - 1) * o.TopGap
            : 0;

        double totalCanvasW = Math.Max(treeTotalW, Math.Max(midRowW, routersW));

        double curY = 0.0;

        // Place Routers at Tier 0
        if (routers.Count > 0)
        {
            double rx = (totalCanvasW - routersW) / 2.0;
            foreach (var r in routers)
            {
                r.X = rx;
                r.Y = curY;
                rx += r.W + o.TopGap;
            }
            curY += routers.Max(r => r.H) + o.TierGap;
        }

        // Place Core Row (Core Leaves & Left Peers on left, Core in center, Right Peers on right)
        double coreRowY = curY;
        double desiredCoreCenterX = totalCanvasW / 2.0;
        if (topSubtreeRows.Count > 0 && topSubtreeRows[0].Count > 0 && allPlacedTreeClusters.Count > 0)
        {
            double shiftX = (totalCanvasW - treeTotalW) / 2.0;
            double firstRootX = topSubtreeRows[0].First().RootCenterX + shiftX;
            double lastRootX = topSubtreeRows[0].Last().RootCenterX + shiftX;
            desiredCoreCenterX = (firstRootX + lastRootX) / 2.0;
        }

        double leftSideW = (coreLeavesW > 0 ? coreLeavesW + o.TopGap : 0) +
                           (leftPeersW > 0 ? leftPeersW + o.TopGap : 0);
        double midStartX = Math.Max(0, desiredCoreCenterX - coreW / 2.0 - leftSideW);
        double xCursor = midStartX;

        if (coreLeafRows.Count > 0)
        {
            double leafRowH = coreLeafRows[0].Max(l => l.H);
            for (int rIdx = 0; rIdx < coreLeafRows.Count; rIdx++)
            {
                var r = coreLeafRows[rIdx];
                double rw = r.Sum(l => l.W) + (r.Count - 1) * o.HGap;
                double lx = xCursor + (coreLeavesW - rw) / 2.0;
                double ly = coreRowY + rIdx * (leafRowH + Math.Max(o.TierGap, 2 * o.LabelW + 0.4));
                foreach (var l in r)
                {
                    l.X = lx;
                    l.Y = ly;
                    lx += l.W + o.HGap;
                }
            }
            xCursor += coreLeavesW + o.TopGap;
        }

        if (leftCorePeers.Count > 0)
        {
            foreach (var lp in leftCorePeers)
            {
                lp.X = xCursor;
                lp.Y = coreRowY;
                xCursor += lp.W + o.TopGap;
            }
        }

        if (coreSwitch != null)
        {
            coreSwitch.X = xCursor;
            coreSwitch.Y = coreRowY;
            xCursor += coreSwitch.W;

            // Align single router directly above coreSwitch
            if (routers.Count == 1)
            {
                routers[0].X = coreSwitch.CenterX - routers[0].W / 2.0;
            }
        }

        if (rightCorePeers.Count > 0)
        {
            xCursor += o.TopGap;
            foreach (var rp in rightCorePeers)
            {
                rp.X = xCursor;
                rp.Y = coreRowY;
                xCursor += rp.W + o.TopGap;
            }
        }

        double maxMidH = Math.Max(
            coreSwitch?.H ?? 0,
            Math.Max(
                leftCorePeers.Count > 0 ? leftCorePeers.Max(p => p.H) : 0,
                Math.Max(
                    rightCorePeers.Count > 0 ? rightCorePeers.Max(p => p.H) : 0,
                    coreLeafRows.Count > 0 ? coreLeafRows.Count * (o.LeafH + Math.Max(o.TierGap, 2 * o.LabelW + 0.4)) : 0)));

        curY = coreRowY + maxMidH + o.TierGap * 1.15;

        // 10. Commit all placed subtree clusters and their leaf rows
        double treeShiftX = (totalCanvasW - treeTotalW) / 2.0;
        foreach (var cl in allPlacedTreeClusters)
        {
            double cx = cl.X + treeShiftX;
            double cy = cl.Y + curY;
            cl.Switch.X = cx + (cl.W - cl.Switch.W) / 2.0;
            cl.Switch.Y = cy;

            double switchLeafGap = Math.Max(o.TierGap, o.LabelW * 2.5 + 0.8);
            double leafY = cy + cl.Switch.H + switchLeafGap;
            foreach (var row in cl.LeafRows)
            {
                double rowW = row.Sum(l => l.W) + (row.Count - 1) * o.HGap;
                double lx = cx + (cl.W - rowW) / 2.0;
                foreach (var leaf in row)
                {
                    leaf.X = lx;
                    leaf.Y = leafY;
                    lx += leaf.W + o.HGap;
                }
                leafY += o.LeafH + switchLeafGap;
            }
        }

        // 11. Orphan leaves
        var placedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in routers) placedIds.Add(r.Id);
        if (coreSwitch != null) placedIds.Add(coreSwitch.Id);
        foreach (var lp in leftCorePeers) placedIds.Add(lp.Id);
        foreach (var rp in rightCorePeers) placedIds.Add(rp.Id);
        foreach (var row in coreLeafRows)
            foreach (var l in row) placedIds.Add(l.Id);
        foreach (var cl in allPlacedTreeClusters)
        {
            placedIds.Add(cl.Switch.Id);
            foreach (var row in cl.LeafRows)
                foreach (var leaf in row) placedIds.Add(leaf.Id);
        }

        var orphans = leaves.Where(l => !placedIds.Contains(l.Id)).ToList();
        if (orphans.Count > 0)
        {
            double maxY = nodes.Values.Where(n => placedIds.Contains(n.Id)).Select(n => n.Bottom).DefaultIfEmpty(0).Max();
            double ox = 0.5;
            double oy = maxY + o.TierGap;
            foreach (var oLeaf in orphans)
            {
                while (nodes.Values.Any(n => placedIds.Contains(n.Id) &&
                    n.X < ox + oLeaf.W + 0.2 && ox < n.Right + 0.2 &&
                    n.Y < oy + oLeaf.H + 0.2 && oy < n.Bottom + 0.2))
                {
                    ox += oLeaf.W + o.HGap;
                }
                oLeaf.X = ox;
                oLeaf.Y = oy;
                placedIds.Add(oLeaf.Id);
                ox += oLeaf.W + o.HGap;
            }
        }

        return new List<DiagramContainer>();
    }

    private static (string sa, string sb) DetermineSides(DiagramNode A, DiagramNode B, Dictionary<string, DiagramNode> allNodes)
    {
        double hGap = Math.Max(B.X - A.Right, A.X - B.Right);
        double vGapAB = B.Y - A.Bottom;
        double vGapBA = A.Y - B.Bottom;

        // When manually dragged to a near-horizontal diagonal with insufficient vertical room for two vertical port pills,
        // use an L-bend (bottom/top to left/right) so the wire doesn't fold backwards through the port pills.
        if (hGap >= 0.75)
        {
            if (vGapAB >= -0.05 && vGapAB < 0.50)
                return A.CenterX <= B.CenterX ? ("bottom", "left") : ("bottom", "right");
            if (vGapBA >= -0.05 && vGapBA < 0.50)
                return A.CenterX <= B.CenterX ? ("top", "left") : ("top", "right");
        }

        // 1. If A is strictly above B
        if (B.Y >= A.Bottom - 0.05)
        {
            return ("bottom", "top");
        }

        // 2. If B is strictly above A
        if (A.Y >= B.Bottom - 0.05)
        {
            return ("top", "bottom");
        }

        // 3. Vertically overlapping (side-by-side)
        var lo = A.CenterX <= B.CenterX ? A : B;
        var hi = ReferenceEquals(lo, A) ? B : A;
        var blockers = allNodes.Values.Where(n =>
            n.Id != A.Id && n.Id != B.Id &&
            Math.Abs(n.CenterY - A.CenterY) < Math.Max(A.H, n.H) / 2 &&
            lo.Right <= n.CenterX && n.CenterX <= hi.X).ToList();

        if (blockers.Count == 0)
        {
            string sa = A.CenterX <= B.CenterX ? "right" : "left";
            string sb = sa == "right" ? "left" : "right";
            return (sa, sb);
        }

        // Blocked by an intermediate node on the same level (e.g. a 3-switch ring A - C - B - A):
        // Prefer looping underneath ("bottom", "bottom") when A or B sits below a parent tier and C has no node directly beneath it.
        bool hasParentAbove = allNodes.Values.Any(n =>
            n.Id != A.Id && n.Id != B.Id &&
            n.Bottom <= Math.Min(A.Y, B.Y) + 0.1 &&
            n.Bottom >= Math.Min(A.Y, B.Y) - 4.5 &&
            n.CenterX >= lo.X - 1.0 && n.CenterX <= hi.Right + 1.0);
        bool blockerHasChildImmediatelyBelow = blockers.Any(bNode =>
            allNodes.Values.Any(n =>
                n.Y >= bNode.Bottom - 0.1 &&
                n.Y <= bNode.Bottom + 3.5 &&
                Math.Abs(n.CenterX - bNode.CenterX) < bNode.W * 0.65));

        if (hasParentAbove && !blockerHasChildImmediatelyBelow && !IsTop(A.Role) && !IsTop(B.Role))
        {
            return ("bottom", "bottom");
        }

        return ("top", "top");
    }

    // =====================================================================================
    // Routing
    // =====================================================================================

    private static List<DiagramHighlight> RouteLinks(Dictionary<string, DiagramNode> nodes, List<DiagramLink> links, DiagramOptions o, CancellationToken token = default)
    {
        // ---- 1. which edge does each end of each link use
        foreach (var l in links)
        {
            var A = nodes[l.A]; var B = nodes[l.B];
            var (sa, sb) = DetermineSides(A, B, nodes);
            l.ASide = sa; l.BSide = sb;
        }

        // ---- 2. one slot per link end along its edge, ordered by where the other end is (fewer crossings)
        var groups = new Dictionary<(string Node, string Side), List<(DiagramLink Link, char End)>>();
        foreach (var l in links)
        {
            AddTo(groups, (l.A, l.ASide), (l, 'a'));
            AddTo(groups, (l.B, l.BSide), (l, 'b'));
        }

        var slot = new Dictionary<(string Link, char End), (double X, double Y, int Index)>();
        foreach (var (key, items) in groups)
        {
            var n = nodes[key.Node];
            bool horizontalEdge = key.Side is "top" or "bottom";
            var ordered = items
                .OrderBy(it =>
                {
                    var other = nodes[it.End == 'a' ? it.Link.B : it.Link.A];
                    return horizontalEdge ? Math.Round(other.CenterX, 2) : Math.Round(other.CenterY, 2);
                })
                .ThenBy(it => it.Link.PortChannelId ?? "", StringComparer.OrdinalIgnoreCase)
                .ThenBy(it => it.Link.Id, StringComparer.Ordinal)
                .ToList();
            int cnt = ordered.Count;
            for (int i = 0; i < cnt; i++)
            {
                double f = (i + 1) / (double)(cnt + 1);
                (double px, double py) = key.Side switch
                {
                    "top" => (n.X + n.W * f, n.Y),
                    "bottom" => (n.X + n.W * f, n.Bottom),
                    "left" => (n.X, n.Y + n.H * f),
                    _ => (n.Right, n.Y + n.H * f)
                };
                slot[(ordered[i].Link.Id, ordered[i].End)] = (px, py, i);
            }
        }

        double zone = o.LabelW + 0.10;       // room for vertical port label pill along connection line

        // ---- 3. lanes: links that share the same horizontal or vertical corridor share one unified lane pool
        var pools = new Dictionary<(bool Vertical, string Mode, double Bucket), List<(DiagramLink Link, double P1, double P2, double UpperX, double LowerX)>>();
        foreach (var l in links)
        {
            if (l.ASide is "top" or "bottom" && l.BSide is "top" or "bottom")
            {
                var s1 = slot[(l.Id, 'a')]; var s2 = slot[(l.Id, 'b')];
                if (l.ASide != l.BSide && Math.Abs(s1.X - s2.X) < 0.02)
                    continue; // straight vertical wire needs no horizontal lane

                string mode = l.ASide == l.BSide ? l.ASide : "corridor";
                double yUpper = Math.Min(s1.Y, s2.Y);
                double upperX = s1.Y <= s2.Y ? s1.X : s2.X;
                double lowerX = s1.Y <= s2.Y ? s2.X : s1.X;
                var key = (true, mode, Math.Round(yUpper * 2.0) / 2.0);
                if (!pools.TryGetValue(key, out var list)) pools[key] = list = new();
                list.Add((l, s1.X, s2.X, upperX, lowerX));
            }
            else if (l.ASide is "left" or "right" && l.BSide is "left" or "right")
            {
                var s1 = slot[(l.Id, 'a')]; var s2 = slot[(l.Id, 'b')];
                if (l.ASide != l.BSide && Math.Abs(s1.Y - s2.Y) < 0.02)
                    continue;

                string mode = l.ASide == l.BSide ? l.ASide : "hcorridor";
                var key = (false, mode, Math.Round((s1.X + s2.X) / 2, 1));
                if (!pools.TryGetValue(key, out var list)) pools[key] = list = new();
                list.Add((l, s1.Y, s2.Y, s1.Y, s2.Y));
            }
        }

        var lane = new Dictionary<string, (int Index, int Count)>(StringComparer.Ordinal);
        foreach (var (poolKey, items) in pools)
        {
            // Order left-going links by ascending UpperX and right-going links by descending UpperX
            // so parallel / Port-Channel bundles never cross their own member wires when turning!
            var ordered = poolKey.Vertical && poolKey.Mode == "corridor"
                ? items
                    .OrderBy(t => t.LowerX < t.UpperX ? 0 : 1)
                    .ThenBy(t => t.LowerX < t.UpperX ? t.UpperX : -t.UpperX)
                    .ThenBy(t => t.Link.Id, StringComparer.Ordinal)
                    .ToList()
                : items
                    .OrderBy(t => Math.Min(t.P1, t.P2))
                    .ThenBy(t => t.Link.Id, StringComparer.Ordinal)
                    .ToList();

            var lanes = new List<List<(double Lo, double Hi)>>();
            var assign = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var item in ordered)
            {
                double lo = Math.Min(item.P1, item.P2) - 0.06;
                double hi = Math.Max(item.P1, item.P2) + 0.06;
                int chosenLane = -1;
                for (int c = 0; c < lanes.Count; c++)
                {
                    bool conflict = lanes[c].Any(span => hi > span.Lo && lo < span.Hi);
                    if (!conflict)
                    {
                        chosenLane = c;
                        lanes[c].Add((lo, hi));
                        break;
                    }
                }
                if (chosenLane < 0)
                {
                    chosenLane = lanes.Count;
                    lanes.Add(new List<(double Lo, double Hi)> { (lo, hi) });
                }
                assign[item.Link.Id] = chosenLane;
            }
            foreach (var item in ordered)
                lane[item.Link.Id] = (assign[item.Link.Id], lanes.Count);
        }

        // ---- 4. geometry
        foreach (var l in links)
        {
            var sa = l.ASide; var sb = l.BSide;
            var a = slot[(l.Id, 'a')]; var b = slot[(l.Id, 'b')];
            var pts = new List<RoutePoint>();

            if (sa is "top" or "bottom" && sb is "top" or "bottom")
            {
                double yc = (a.Y + b.Y) / 2;
                if (lane.TryGetValue(l.Id, out var ln))
                {
                    var (c, count) = ln;
                    if (sa == sb)
                    {
                        double step = Math.Max(o.ChannelStepMin, 0.12);
                        yc = sa == "top"
                            ? Math.Min(a.Y, b.Y) - zone - (c + 1) * step
                            : Math.Max(a.Y, b.Y) + zone + (c + 1) * step;
                    }
                    else
                    {
                        bool down = sa == "bottom";
                        double yFrom = down ? a.Y : b.Y;
                        double yTo = down ? b.Y : a.Y;
                        double lo = yFrom + zone;
                        double minChannelSpan = Math.Max(o.TierGap, 2 * zone + (count + 1) * o.ChannelStepMin);
                        double hi = Math.Min(yFrom + minChannelSpan - zone, yTo - zone);
                        if (hi <= lo)
                        {
                            double mid = (yFrom + yTo) / 2.0;
                            double step = o.ParallelLaneGap;
                            yc = mid + (c - (count - 1) / 2.0) * step;
                        }
                        else
                        {
                            double step = Math.Clamp((hi - lo) / (count + 1), o.ParallelLaneGap, 0.16);
                            double bandH = (count - 1) * step;
                            double startY = Math.Max(lo, (lo + hi - bandH) / 2.0);
                            yc = startY + c * step;
                        }
                    }
                }
                else if (sa == sb)
                {
                    double step = Math.Max(o.ChannelStepMin, 0.12);
                    yc = sa == "top"
                        ? Math.Min(a.Y, b.Y) - zone - step
                        : Math.Max(a.Y, b.Y) + zone + step;
                }

                if (Math.Abs(a.X - b.X) < 0.0001) { pts.Add(new(a.X, a.Y)); pts.Add(new(b.X, b.Y)); }
                else { pts.Add(new(a.X, a.Y)); pts.Add(new(a.X, yc)); pts.Add(new(b.X, yc)); pts.Add(new(b.X, b.Y)); }
            }
            else if (sa is "left" or "right" && sb is "left" or "right")
            {
                if (Math.Abs(a.Y - b.Y) < 0.0001) { pts.Add(new(a.X, a.Y)); pts.Add(new(b.X, b.Y)); }
                else if (sa == sb)
                {
                    double step = Math.Max(o.ChannelStepMin, 0.12);
                    double xc = sa == "left"
                        ? Math.Min(a.X, b.X) - zone - step
                        : Math.Max(a.X, b.X) + zone + step;
                    pts.Add(new(a.X, a.Y)); pts.Add(new(xc, a.Y)); pts.Add(new(xc, b.Y)); pts.Add(new(b.X, b.Y));
                }
                else
                {
                    double xc = (a.X + b.X) / 2;
                    if (lane.TryGetValue(l.Id, out var ln))
                    {
                        double span = Math.Abs(a.X - b.X);
                        double pitch = Math.Min(Math.Max(o.ChannelStepMin, o.ParallelLaneGap), span / (ln.Count + 1));
                        xc += (ln.Index - (ln.Count - 1) / 2.0) * pitch;
                        if (span >= 2 * zone)
                        {
                            xc = Math.Clamp(xc, Math.Min(a.X, b.X) + zone, Math.Max(a.X, b.X) - zone);
                        }
                    }
                    pts.Add(new(a.X, a.Y)); pts.Add(new(xc, a.Y)); pts.Add(new(xc, b.Y)); pts.Add(new(b.X, b.Y));
                }
            }
            else if (sa is "top" or "bottom")
            {
                double dirAy = sa == "bottom" ? 1.0 : -1.0;
                double dirBx = sb == "right" ? 1.0 : -1.0;
                if ((b.Y - a.Y) * dirAy >= zone && (a.X - b.X) * dirBx >= zone)
                {
                    pts.Add(new(a.X, a.Y));
                    pts.Add(new(a.X, b.Y));
                    pts.Add(new(b.X, b.Y));
                }
                else
                {
                    void AddPt(RoutePoint pt)
                    {
                        if (pts.Count == 0 ||
                            Math.Abs(pts[^1].X - pt.X) >= 0.005 ||
                            Math.Abs(pts[^1].Y - pt.Y) >= 0.005)
                        {
                            pts.Add(pt);
                        }
                    }

                    var exitA = new RoutePoint(a.X, a.Y + dirAy * zone);
                    var exitB = new RoutePoint(b.X + dirBx * zone, b.Y);
                    AddPt(new(a.X, a.Y));
                    AddPt(exitA);
                    AddPt(new(exitB.X, exitA.Y));
                    AddPt(exitB);
                    AddPt(new(b.X, b.Y));
                }
            }
            else
            {
                double dirAx = sa == "right" ? 1.0 : -1.0;
                double dirBy = sb == "bottom" ? 1.0 : -1.0;
                if ((b.X - a.X) * dirAx >= zone && (a.Y - b.Y) * dirBy >= zone)
                {
                    pts.Add(new(a.X, a.Y));
                    pts.Add(new(b.X, a.Y));
                    pts.Add(new(b.X, b.Y));
                }
                else
                {
                    void AddPt(RoutePoint pt)
                    {
                        if (pts.Count == 0 ||
                            Math.Abs(pts[^1].X - pt.X) >= 0.005 ||
                            Math.Abs(pts[^1].Y - pt.Y) >= 0.005)
                        {
                            pts.Add(pt);
                        }
                    }

                    var exitA = new RoutePoint(a.X + dirAx * zone, a.Y);
                    var exitB = new RoutePoint(b.X, b.Y + dirBy * zone);
                    AddPt(new(a.X, a.Y));
                    AddPt(exitA);
                    AddPt(new(exitA.X, exitB.Y));
                    AddPt(exitB);
                    AddPt(new(b.X, b.Y));
                }
            }

            l.Points = pts;
            l.ALabel = LabelPos(sa, a.X, a.Y, a.Index, true, o);
            l.BLabel = LabelPos(sb, b.X, b.Y, b.Index, false, o);
        }

        OrthogonalLinkRouter.Repair(nodes, links, o, token);

        // ---- 5. port-channel highlights (ovals overlapping member link ports)
        var hl = new List<DiagramHighlight>();
        var pcGroups = new Dictionary<(string Node, string Side, string Pc), List<(double X, double Y, string LinkId)>>();
        foreach (var l in links.Where(x => !string.IsNullOrEmpty(x.PortChannelId)))
        {
            var a = slot[(l.Id, 'a')];
            var b = slot[(l.Id, 'b')];
            AddTo(pcGroups, (l.A, l.ASide, l.PortChannelId!), (a.X, a.Y, l.Id));
            AddTo(pcGroups, (l.B, l.BSide, l.PortChannelId!), (b.X, b.Y, l.Id));
        }
        foreach (var (key, ss) in pcGroups)
        {
            if (ss.Count < 2) continue;
            const double pad = 0.18;
            var members = ss.Select(port => port.LinkId).ToArray();
            if (key.Side is "top" or "bottom")
            {
                double minX = ss.Min(s => s.X), maxX = ss.Max(s => s.X), y = ss[0].Y;
                double h = 0.26;
                double cy = key.Side == "bottom" ? y + h / 2.0 : y - h / 2.0;
                hl.Add(new DiagramHighlight
                {
                    X = minX - pad,
                    Y = cy - h / 2.0,
                    W = maxX - minX + 2 * pad,
                    H = h,
                    Text = "Po" + key.Pc,
                    MemberLinkIds = members
                });
            }
            else if (key.Side is "left" or "right")
            {
                double minY = ss.Min(s => s.Y), maxY = ss.Max(s => s.Y), x = ss[0].X;
                double w = 0.26;
                double cx = key.Side == "right" ? x + w / 2.0 : x - w / 2.0;
                hl.Add(new DiagramHighlight
                {
                    X = cx - w / 2.0,
                    Y = minY - pad,
                    W = w,
                    H = maxY - minY + 2 * pad,
                    Text = "Po" + key.Pc,
                    MemberLinkIds = members
                });
            }
        }
        return hl;
    }

    private static void AddTo<TKey, TVal>(Dictionary<TKey, List<TVal>> d, TKey key, TVal value) where TKey : notnull
    {
        if (!d.TryGetValue(key, out var list)) d[key] = list = new List<TVal>();
        list.Add(value);
    }

    private static RoutePoint LabelPos(string side, double x, double y, int idx, bool isA, DiagramOptions o)
    {
        switch (side)
        {
            case "bottom":
                return new(x + 0.03, y + 0.04);
            case "top":
                return new(x + 0.03, y - o.LabelW - 0.04);
            case "right":
                double dyR = isA ? -o.LabelH - 0.02 : 0.02;
                return new(x + 0.05, y + dyR);
            default: // "left"
                double dyL = isA ? -o.LabelH - 0.02 : 0.02;
                return new(x - o.LabelW - 0.05, y + dyL);
        }
    }

    // =====================================================================================
    // Normalise
    // =====================================================================================

    public static void Normalize(DiagramLayout layout, double margin = 0.6, DiagramOptions? options = null)
    {
        var o = options ?? new DiagramOptions();
        double minX = double.MaxValue, minY = double.MaxValue;
        void See(double x, double y) { minX = Math.Min(minX, x); minY = Math.Min(minY, y); }

        foreach (var n in layout.Nodes.Values) See(n.X, n.Y);
        foreach (var c in layout.Containers) See(c.X, c.Y);
        foreach (var l in layout.Links)
        {
            foreach (var p in l.Points) See(p.X, p.Y);
            See(l.ALabel.X, l.ALabel.Y); See(l.BLabel.X, l.BLabel.Y);
        }
        if (minX == double.MaxValue) return;

        double dx = margin - minX, dy = margin - minY;
        foreach (var n in layout.Nodes.Values) { n.X += dx; n.Y += dy; }
        foreach (var c in layout.Containers) { c.X += dx; c.Y += dy; }
        foreach (var h in layout.Highlights) { h.X += dx; h.Y += dy; }
        foreach (var l in layout.Links)
        {
            l.Points = l.Points.Select(p => new RoutePoint(p.X + dx, p.Y + dy)).ToList();
            l.ALabel = new(l.ALabel.X + dx, l.ALabel.Y + dy);
            l.BLabel = new(l.BLabel.X + dx, l.BLabel.Y + dy);
        }

        double w = 0, h2 = 0;
        foreach (var n in layout.Nodes.Values) { w = Math.Max(w, n.Right); h2 = Math.Max(h2, n.Bottom); }
        foreach (var c in layout.Containers) { w = Math.Max(w, c.X + c.W); h2 = Math.Max(h2, c.Y + c.H); }
        foreach (var l in layout.Links)
        {
            foreach (var p in l.Points) { w = Math.Max(w, p.X); h2 = Math.Max(h2, p.Y); }
            double aW = l.AIsVertical ? o.LabelH : o.LabelW;
            double aH = l.AIsVertical ? o.LabelW : o.LabelH;
            w = Math.Max(w, l.ALabel.X + aW);
            h2 = Math.Max(h2, l.ALabel.Y + aH);

            double bW = l.BIsVertical ? o.LabelH : o.LabelW;
            double bH = l.BIsVertical ? o.LabelW : o.LabelH;
            w = Math.Max(w, l.BLabel.X + bW);
            h2 = Math.Max(h2, l.BLabel.Y + bH);
        }
        layout.Width = w + margin;
        layout.Height = h2 + margin;
    }
}
