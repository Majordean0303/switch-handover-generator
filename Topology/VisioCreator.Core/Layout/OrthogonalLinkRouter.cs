using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace VisioCreator.Core.Layout;

/// <summary>Repairs obstructed routes using free corridors around every node.</summary>
public static class OrthogonalLinkRouter
{
    private const double Epsilon = 0.00001;
    private const int MaxFlatGridCells = 250_000;

    private sealed class RouteScratch
    {
        private List<(double Lo, double Hi)>?[] _columns = [];
        private List<(double Lo, double Hi)>?[] _rows = [];

        public (List<(double Lo, double Hi)>?[] Columns, List<(double Lo, double Hi)>?[] Rows)
            ResetCorridors(int columns, int rows)
        {
            static void Reset(ref List<(double Lo, double Hi)>?[] tracks, int count)
            {
                if (tracks.Length < count) Array.Resize(ref tracks, count);
                for (int i = 0; i < count; i++) tracks[i]?.Clear();
            }
            Reset(ref _columns, columns);
            Reset(ref _rows, rows);
            return (_columns, _rows);
        }

        public int RunId;
        public double[] Distances = [];
        public int[] Seen = [];
        public int[] Parents = [];
        public double[] HCost = [];
        public int[] HRun = [];
        public double[] VCost = [];
        public int[] VRun = [];
        public readonly PriorityQueue<(int State, double Cost), double> Queue = new();

        public void BeginRun(int cellCount)
        {
            RunId++;
            if (RunId == int.MaxValue)
            {
                Array.Clear(Seen);
                Array.Clear(HRun);
                Array.Clear(VRun);
                RunId = 1;
            }

            int stateCount = cellCount * 3;
            if (Seen.Length < stateCount)
            {
                Seen = new int[stateCount];
                Distances = new double[stateCount];
                Parents = new int[stateCount];
            }
            if (HRun.Length < cellCount)
            {
                HRun = new int[cellCount];
                HCost = new double[cellCount];
                VRun = new int[cellCount];
                VCost = new double[cellCount];
            }

            Queue.Clear();
        }
    }

    private readonly record struct PortObstacle(string LinkId, double LoX, double HiX, double LoY, double HiY);
    private readonly record struct NodePortSides(bool Top, bool Bottom, bool Left, bool Right);

    public static void Repair(IReadOnlyDictionary<string, DiagramNode> nodes, List<DiagramLink> links, DiagramOptions options) =>
        Repair(nodes, links, options, CancellationToken.None);

    public static void Repair(IReadOnlyDictionary<string, DiagramNode> nodes, List<DiagramLink> links, DiagramOptions options, CancellationToken token)
    {
        var horizontal = new Dictionary<double, List<(double Position, double Lo, double Hi)>>();
        var vertical = new Dictionary<double, List<(double Position, double Lo, double Hi)>>();
        double laneGap = options.ParallelLaneGap;
        int adjacentBuckets = laneGap > 0 ? 1 : 0;

        double Bucket(double position) => laneGap > 0 ? Math.Floor(position / laneGap) : Math.Round(position, 5);

        double Congestion(RoutePoint a, RoutePoint b)
        {
            bool h = Math.Abs(a.Y - b.Y) < Epsilon;
            var map = h ? horizontal : vertical;
            double position = h ? a.Y : a.X;
            double bucket = Bucket(position);
            double lo = h ? Math.Min(a.X, b.X) : Math.Min(a.Y, b.Y);
            double hi = h ? Math.Max(a.X, b.X) : Math.Max(a.Y, b.Y);
            double overlap = 0;
            for (int offset = -adjacentBuckets; offset <= adjacentBuckets; offset++)
            {
                if (!map.TryGetValue(bucket + offset, out var spans)) continue;
                foreach (var span in spans)
                {
                    double separation = Math.Abs(span.Position - position);
                    if (laneGap > 0 && separation >= laneGap - Epsilon) continue;
                    overlap += Math.Max(0, Math.Min(hi, span.Hi) - Math.Max(lo, span.Lo));
                }
            }
            return overlap;
        }

        void RegisterLink(DiagramLink link)
        {
            for (int i = 1; i < link.Points.Count; i++)
            {
                var a = link.Points[i - 1];
                var b = link.Points[i];
                bool h = Math.Abs(a.Y - b.Y) < Epsilon;
                var map = h ? horizontal : vertical;
                double position = h ? a.Y : a.X;
                double key = Bucket(position);
                if (!map.TryGetValue(key, out var spans)) map[key] = spans = new();
                spans.Add(h ? (position, Math.Min(a.X, b.X), Math.Max(a.X, b.X)) :
                    (position, Math.Min(a.Y, b.Y), Math.Max(a.Y, b.Y)));
            }
        }

        static PortObstacle MakePortObstacle(string linkId, RoutePoint p, string side, DiagramOptions o)
        {
            double halfThick = o.LabelH * 0.5 + 0.015;
            double pillLen = o.LabelW + 0.08;
            return side switch
            {
                "top" => new(linkId, p.X - halfThick, p.X + halfThick, p.Y - pillLen, p.Y),
                "bottom" => new(linkId, p.X - halfThick, p.X + halfThick, p.Y, p.Y + pillLen),
                "left" => new(linkId, p.X - pillLen, p.X, p.Y - halfThick, p.Y + halfThick),
                _ => new(linkId, p.X, p.X + pillLen, p.Y - halfThick, p.Y + halfThick)
            };
        }

        var allNodes = nodes.Values.ToArray();
        var nodeSides = new Dictionary<string, NodePortSides>(StringComparer.Ordinal);
        var portObstacles = new List<PortObstacle>(links.Count * 2);

        void RecordSide(string nodeId, string side)
        {
            nodeSides.TryGetValue(nodeId, out var cur);
            nodeSides[nodeId] = side switch
            {
                "top" => cur with { Top = true },
                "bottom" => cur with { Bottom = true },
                "left" => cur with { Left = true },
                _ => cur with { Right = true }
            };
        }

        var orderedLinks = links.OrderBy(l => l.Id, StringComparer.Ordinal).ToList();
        foreach (var link in orderedLinks)
        {
            if (link.Points.Count < 2) continue;
            RecordSide(link.A, link.ASide);
            RecordSide(link.B, link.BSide);
            if (!string.IsNullOrEmpty(link.APort) || !string.IsNullOrEmpty(link.PortChannelId))
                portObstacles.Add(MakePortObstacle(link.Id, link.Points[0], link.ASide, options));
            if (!string.IsNullOrEmpty(link.BPort) || !string.IsNullOrEmpty(link.PortChannelId))
                portObstacles.Add(MakePortObstacle(link.Id, link.Points[^1], link.BSide, options));
        }

        var pillArray = portObstacles.ToArray();
        var scratch = new RouteScratch();
        var needsRepair = new List<(DiagramLink Link, int Ordinal)>();
        int ordinal = 0;

        // Pass 1: Register all clean, unobstructed links first so detouring links see existing lanes.
        foreach (var link in orderedLinks)
        {
            token.ThrowIfCancellationRequested();
            if (link.Points.Count < 2) continue;

            bool obstructed = false;
            bool shared = false;
            for (int i = 1; i < link.Points.Count; i++)
            {
                var pA = link.Points[i - 1];
                var pB = link.Points[i];
                if (!obstructed)
                {
                    foreach (var n in allNodes)
                    {
                        if (n.Id != link.A && n.Id != link.B && Hits(pA, pB, n, 0.08))
                        {
                            obstructed = true;
                            break;
                        }
                    }
                }
                if (!obstructed)
                {
                    for (int p = 0; p < pillArray.Length; p++)
                    {
                        var pill = pillArray[p];
                        if (pill.LinkId != link.Id && HitsBox(pA, pB, pill.LoX, pill.HiX, pill.LoY, pill.HiY))
                        {
                            obstructed = true;
                            break;
                        }
                    }
                }
                if (!shared && Congestion(pA, pB) > 0.08)
                    shared = true;
                if (obstructed && shared) break;
            }

            if (obstructed || shared)
            {
                needsRepair.Add((link, ordinal));
            }
            else
            {
                RegisterLink(link);
            }
            ordinal++;
        }

        // Pass 2: Repair obstructed or congested links using multi-lane obstacle-avoiding A*.
        foreach (var (link, linkOrdinal) in needsRepair)
        {
            token.ThrowIfCancellationRequested();
            var repaired =
                FindRoute(link, allNodes, nodeSides, pillArray, includePortObstacles: true, options, linkOrdinal, Congestion, scratch, token) ??
                FindRoute(link, allNodes, nodeSides, pillArray, includePortObstacles: false, options, linkOrdinal, Congestion, scratch, token);
            if (repaired != null) link.Points = repaired;
            RegisterLink(link);
        }
    }

    private static bool Hits(RoutePoint a, RoutePoint b, DiagramNode n, double pad) =>
        HitsBox(a, b, n.X - pad, n.Right + pad, n.Y - pad, n.Bottom + pad);

    private static bool HitsBox(RoutePoint a, RoutePoint b, double loX, double hiX, double loY, double hiY)
    {
        if (Math.Abs(a.X - b.X) < Epsilon)
            return a.X > loX + Epsilon && a.X < hiX - Epsilon &&
                Math.Max(a.Y, b.Y) > loY + Epsilon && Math.Min(a.Y, b.Y) < hiY - Epsilon;
        return a.Y > loY + Epsilon && a.Y < hiY - Epsilon &&
            Math.Max(a.X, b.X) > loX + Epsilon && Math.Min(a.X, b.X) < hiX - Epsilon;
    }

    private static bool ContainsPoint(PortObstacle pill, RoutePoint p) =>
        p.X > pill.LoX - Epsilon && p.X < pill.HiX + Epsilon &&
        p.Y > pill.LoY - Epsilon && p.Y < pill.HiY + Epsilon;

    private static double[] DeduplicateSorted(double[] raw)
    {
        if (raw.Length == 0) return [];
        Array.Sort(raw);
        int unique = 1;
        for (int i = 1; i < raw.Length; i++)
        {
            if (raw[i] != raw[i - 1])
                raw[unique++] = raw[i];
        }
        if (unique == raw.Length) return raw;
        var result = new double[unique];
        Array.Copy(raw, result, unique);
        return result;
    }

    private static List<RoutePoint>? FindRoute(
        DiagramLink link,
        DiagramNode[] nodes,
        IReadOnlyDictionary<string, NodePortSides> nodeSides,
        PortObstacle[] portObstacles,
        bool includePortObstacles,
        DiagramOptions o,
        int ordinal,
        Func<RoutePoint, RoutePoint, double> congestion,
        RouteScratch scratch,
        CancellationToken token)
    {
        double zone = o.LabelW + 0.12;
        static RoutePoint Exit(RoutePoint p, string side, double z) => side switch
        {
            "top" => new(p.X, p.Y - z),
            "bottom" => new(p.X, p.Y + z),
            "left" => new(p.X - z, p.Y),
            _ => new(p.X + z, p.Y)
        };

        var first = link.Points[0];
        var last = link.Points[^1];
        var start = Exit(first, link.ASide, zone);
        var goal = Exit(last, link.BSide, zone);

        foreach (var n in nodes)
        {
            if ((n.Id != link.A && Hits(first, start, n, 0.08)) ||
                (n.Id != link.B && Hits(goal, last, n, 0.08)))
                return null;
        }

        int tracksPerSide = nodes.Length <= 80 ? 4 : 2;
        double laneStep = Math.Max(0.095, o.ParallelLaneGap * 1.15);
        double jitter = (ordinal % 3) * (laneStep / 3.0);
        var rawXs = new List<double>(nodes.Length * tracksPerSide * 2 + 4) { start.X, goal.X };
        var rawYs = new List<double>(nodes.Length * tracksPerSide * 2 + 4) { start.Y, goal.Y };

        foreach (var n in nodes)
        {
            nodeSides.TryGetValue(n.Id, out var sides);
            double baseLeft = includePortObstacles && sides.Left ? zone + 0.08 : 0.16;
            double baseRight = includePortObstacles && sides.Right ? zone + 0.08 : 0.16;
            double baseTop = includePortObstacles && sides.Top ? zone + 0.08 : 0.16;
            double baseBottom = includePortObstacles && sides.Bottom ? zone + 0.08 : 0.16;

            for (int k = 0; k < tracksPerSide; k++)
            {
                double offset = k * laneStep + (k == 0 ? 0 : jitter);
                rawXs.Add(n.X - (baseLeft + offset));
                rawXs.Add(n.Right + (baseRight + offset));
                rawYs.Add(n.Y - (baseTop + offset));
                rawYs.Add(n.Bottom + (baseBottom + offset));
            }
        }

        var xs = DeduplicateSorted(rawXs.ToArray());
        var ys = DeduplicateSorted(rawYs.ToArray());

        int nx = xs.Length;
        int ny = ys.Length;

        // Each obstacle covers a small contiguous range of sorted tracks.
        var (columns, rows) = scratch.ResetCorridors(nx, ny);
        static void IndexSpan(double[] tracks, List<(double Lo, double Hi)>?[] buckets,
            double min, double max, double lo, double hi)
        {
            int first = Array.BinarySearch(tracks, min + Epsilon);
            first = first < 0 ? ~first : first + 1;
            for (int i = first; i < tracks.Length && tracks[i] < max - Epsilon; i++)
                (buckets[i] ??= []).Add((lo, hi));
        }

        foreach (var n in nodes)
        {
            IndexSpan(xs, columns, n.X - 0.10, n.Right + 0.10, n.Y - 0.10, n.Bottom + 0.10);
            IndexSpan(ys, rows, n.Y - 0.10, n.Bottom + 0.10, n.X - 0.10, n.Right + 0.10);
        }
        if (includePortObstacles)
        {
            foreach (var pill in portObstacles)
            {
                if (pill.LinkId == link.Id || ContainsPoint(pill, start) || ContainsPoint(pill, goal)) continue;
                IndexSpan(xs, columns, pill.LoX, pill.HiX, pill.LoY, pill.HiY);
                IndexSpan(ys, rows, pill.LoY, pill.HiY, pill.LoX, pill.HiX);
            }
        }

        int Cell(RoutePoint p) => Array.BinarySearch(ys, p.Y) * nx + Array.BinarySearch(xs, p.X);
        RoutePoint Point(int cell) => new(xs[cell % nx], ys[cell / nx]);

        static bool HasOverlap(List<(double Lo, double Hi)>? spans, double lo, double hi)
        {
            if (spans is null) return false;
            for (int i = 0; i < spans.Count; i++)
            {
                var span = spans[i];
                if (hi > span.Lo + Epsilon && lo < span.Hi - Epsilon)
                    return true;
            }
            return false;
        }

        int startCell = Cell(start);
        int startState = startCell * 3;
        int target = Cell(goal);
        long totalCells = (long)nx * ny;

        if (totalCells <= MaxFlatGridCells)
        {
            scratch.BeginRun((int)totalCells);
            int runId = scratch.RunId;
            var distances = scratch.Distances;
            var seen = scratch.Seen;
            var parents = scratch.Parents;
            var hCost = scratch.HCost;
            var hRun = scratch.HRun;
            var vCost = scratch.VCost;
            var vRun = scratch.VRun;
            var queue = scratch.Queue;

            seen[startState] = runId;
            distances[startState] = 0;
            queue.Enqueue((startState, 0), 0);
            int found = -1;
            int iterations = 0;

            void TryStep(int currentState, double currentCost, int direction, int cell, int x, int y, RoutePoint a, int next, bool h)
            {
                if (next < 0) return;
                int nextX = next % nx;
                int nextY = next / nx;
                var b = new RoutePoint(xs[nextX], ys[nextY]);

                double cost;
                if (h)
                {
                    int edgeIdx = y * nx + Math.Min(x, nextX);
                    if (hRun[edgeIdx] != runId)
                    {
                        double lo = Math.Min(a.X, b.X);
                        double hi = Math.Max(a.X, b.X);
                        cost = HasOverlap(rows[y], lo, hi)
                            ? double.PositiveInfinity
                            : Math.Abs(a.X - b.X) + 55 * congestion(a, b);
                        hCost[edgeIdx] = cost;
                        hRun[edgeIdx] = runId;
                    }
                    else
                    {
                        cost = hCost[edgeIdx];
                    }
                }
                else
                {
                    int edgeIdx = Math.Min(y, nextY) * nx + x;
                    if (vRun[edgeIdx] != runId)
                    {
                        double lo = Math.Min(a.Y, b.Y);
                        double hi = Math.Max(a.Y, b.Y);
                        cost = HasOverlap(columns[x], lo, hi)
                            ? double.PositiveInfinity
                            : Math.Abs(a.Y - b.Y) + 55 * congestion(a, b);
                        vCost[edgeIdx] = cost;
                        vRun[edgeIdx] = runId;
                    }
                    else
                    {
                        cost = vCost[edgeIdx];
                    }
                }

                if (double.IsPositiveInfinity(cost)) return;
                int nextDirection = h ? 1 : 2;
                double candidate = currentCost + cost + (direction != 0 && direction != nextDirection ? 0.15 : 0);
                int state = next * 3 + nextDirection;
                if (seen[state] == runId && distances[state] <= candidate) return;
                seen[state] = runId;
                distances[state] = candidate;
                parents[state] = currentState;
                queue.Enqueue((state, candidate), candidate + Math.Abs(b.X - goal.X) + Math.Abs(b.Y - goal.Y));
            }

            while (queue.TryDequeue(out var current, out _))
            {
                if ((++iterations & 255) == 0) token.ThrowIfCancellationRequested();
                if (current.Cost > distances[current.State] + Epsilon) continue;
                int cell = current.State / 3, direction = current.State % 3;
                if (cell == target) { found = current.State; break; }
                int x = cell % nx, y = cell / nx;
                var a = new RoutePoint(xs[x], ys[y]);

                if (x > 0) TryStep(current.State, current.Cost, direction, cell, x, y, a, cell - 1, true);
                if (x + 1 < nx) TryStep(current.State, current.Cost, direction, cell, x, y, a, cell + 1, true);
                if (y > 0) TryStep(current.State, current.Cost, direction, cell, x, y, a, cell - nx, false);
                if (y + 1 < ny) TryStep(current.State, current.Cost, direction, cell, x, y, a, cell + nx, false);
            }

            if (found < 0) return null;
            var route = new List<RoutePoint> { last };
            for (int state = found; ; state = parents[state])
            {
                route.Add(Point(state / 3));
                if (state == startState) break;
            }
            route.Add(first); route.Reverse();
            for (int i = route.Count - 2; i > 0; i--)
                if ((Math.Abs(route[i - 1].X - route[i].X) < Epsilon && Math.Abs(route[i].X - route[i + 1].X) < Epsilon) ||
                    (Math.Abs(route[i - 1].Y - route[i].Y) < Epsilon && Math.Abs(route[i].Y - route[i + 1].Y) < Epsilon)) route.RemoveAt(i);
            return route;
        }
        else
        {
            var distances = new Dictionary<int, double> { [startState] = 0 };
            var parents = new Dictionary<int, int>();
            var queue = new PriorityQueue<(int State, double Cost), double>();
            queue.Enqueue((startState, 0), 0);
            var edgeCosts = new Dictionary<(int, int), double>();
            int found = -1;
            int iterations = 0;

            void TryStepDict(int currentState, double currentCost, int direction, int cell, int x, int y, RoutePoint a, int next, bool h)
            {
                var b = Point(next);
                var edge = cell < next ? (cell, next) : (next, cell);
                if (!edgeCosts.TryGetValue(edge, out double cost))
                {
                    double lo = h ? Math.Min(a.X, b.X) : Math.Min(a.Y, b.Y);
                    double hi = h ? Math.Max(a.X, b.X) : Math.Max(a.Y, b.Y);
                    bool blocked = HasOverlap(h ? rows[y] : columns[x], lo, hi);
                    cost = blocked ? double.PositiveInfinity :
                        Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) + 55 * congestion(a, b);
                    edgeCosts[edge] = cost;
                }
                if (double.IsPositiveInfinity(cost)) return;
                int nextDirection = h ? 1 : 2;
                double candidate = currentCost + cost + (direction != 0 && direction != nextDirection ? 0.15 : 0);
                int state = next * 3 + nextDirection;
                if (distances.TryGetValue(state, out double old) && old <= candidate) return;
                distances[state] = candidate; parents[state] = currentState;
                queue.Enqueue((state, candidate), candidate + Math.Abs(b.X - goal.X) + Math.Abs(b.Y - goal.Y));
            }

            while (queue.TryDequeue(out var current, out _))
            {
                if ((++iterations & 255) == 0) token.ThrowIfCancellationRequested();
                if (current.Cost > distances[current.State] + Epsilon) continue;
                int cell = current.State / 3, direction = current.State % 3;
                if (cell == target) { found = current.State; break; }
                var a = Point(cell);
                int x = cell % nx, y = cell / nx;

                if (x > 0) TryStepDict(current.State, current.Cost, direction, cell, x, y, a, cell - 1, true);
                if (x + 1 < nx) TryStepDict(current.State, current.Cost, direction, cell, x, y, a, cell + 1, true);
                if (y > 0) TryStepDict(current.State, current.Cost, direction, cell, x, y, a, cell - nx, false);
                if (y + 1 < ny) TryStepDict(current.State, current.Cost, direction, cell, x, y, a, cell + nx, false);
            }

            if (found < 0) return null;
            var route = new List<RoutePoint> { last };
            for (int state = found; ; state = parents[state])
            {
                route.Add(Point(state / 3));
                if (state == startState) break;
            }
            route.Add(first); route.Reverse();
            for (int i = route.Count - 2; i > 0; i--)
                if ((Math.Abs(route[i - 1].X - route[i].X) < Epsilon && Math.Abs(route[i].X - route[i + 1].X) < Epsilon) ||
                    (Math.Abs(route[i - 1].Y - route[i].Y) < Epsilon && Math.Abs(route[i].Y - route[i + 1].Y) < Epsilon)) route.RemoveAt(i);
            return route;
        }
    }
}
