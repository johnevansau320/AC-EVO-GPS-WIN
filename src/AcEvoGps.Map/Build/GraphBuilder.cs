using AcEvoGps.Map.Osm;

namespace AcEvoGps.Map.Build;

/// <summary>OSM ways → the road graph the ATS-style router uses.</summary>
public static class GraphBuilder
{
    public const int MaxPointsPerEdge = 255;
    const double MinPointSpacingM = 0.25;

    sealed record Run(OsmWay Way, RoadAttrs Attrs, List<long> Nodes);

    sealed record Piece(long From, long To, List<long> Nodes, Run Run);

    public static RoadGraph Build(OsmData osm, MapFrame frame, PlayableArea area, NotDrivable blocked)
    {
        int kept = 0, blockedCount = 0, outside = 0, raceways = 0;
        var runs = new List<Run>();
        var racewayLines = new List<IReadOnlyList<Vec2>>();
        var pos = new Dictionary<long, Vec2>();
        Vec2 P(long id)
        {
            if (!pos.TryGetValue(id, out var v)) { var n = osm.Nodes[id]; pos[id] = v = frame.ToMap(n.Lat, n.Lon); }
            return v;
        }

        // 1. ways -> runs inside the playable area
        foreach (var way in osm.Ways)
        {
            if (RoadRules.IsRaceway(way.Tags))
            {
                var parts = area.Clip(way.NodeIds, osm.Position);
                foreach (var part in parts) racewayLines.Add(part.Select(P).ToList());
                if (parts.Count > 0) raceways++;
                continue;
            }
            var attrs = RoadRules.Classify(way.Tags);
            if (attrs is null) continue;
            if (blocked.IsBlocked(way, osm)) { blockedCount++; continue; }
            var inside = area.Clip(way.NodeIds, osm.Position);
            if (inside.Count == 0) { outside++; continue; }
            kept++;
            foreach (var r in inside) runs.Add(new Run(way, attrs, r.ToList()));
        }

        // 2. graph nodes: used twice or more (also twice by one way), or the end of a run
        var uses = new Dictionary<long, int>();
        foreach (var r in runs)
            foreach (var id in r.Nodes) uses[id] = uses.GetValueOrDefault(id) + 1;
        var graphNodes = new HashSet<long>(uses.Where(kv => kv.Value >= 2).Select(kv => kv.Key));
        foreach (var r in runs) { graphNodes.Add(r.Nodes[0]); graphNodes.Add(r.Nodes[^1]); }

        // 3. split runs into pieces between graph nodes; no self-loops; at most 255 points
        var pieces = new List<Piece>();
        foreach (var r in runs)
        {
            int start = 0;
            for (int i = 1; i < r.Nodes.Count; i++)
            {
                if (!graphNodes.Contains(r.Nodes[i])) continue;
                AddPiece(r, r.Nodes.GetRange(start, i - start + 1), pieces, graphNodes);
                start = i;
            }
        }

        // 4. edges with geometry and attributes (node ids still OSM ids)
        var raw = new List<(long From, long To, Piece Piece, List<Vec2> Pts)>();
        foreach (var pc in pieces)
        {
            var pts = Dedupe(pc.Nodes.Select(P).ToList());
            if (pts.Count < 2) continue;
            if (pc.Run.Attrs.Oneway == Oneway.Backward) { pts.Reverse(); raw.Add((pc.To, pc.From, pc, pts)); }
            else raw.Add((pc.From, pc.To, pc, pts));
        }

        // 5. largest connected component (undirected)
        var uf = new UnionFind();
        foreach (var e in raw) uf.Union(e.From, e.To);
        var best = raw.GroupBy(e => uf.Find(e.From)).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key;
        var keptEdges = raw.Where(e => uf.Find(e.From) == best).ToList();
        int dropped = raw.Count - keptEdges.Count;

        // 6. roundabout groups: roundabout edges joined by shared nodes
        var rbUf = new UnionFind();
        foreach (var e in keptEdges.Where(e => e.Piece.Run.Attrs.IsRoundabout)) rbUf.Union(e.From, e.To);
        var jidOfGroup = new Dictionary<long, uint>();
        var ringNodes = new Dictionary<uint, HashSet<long>>();
        foreach (var e in keptEdges.Where(e => e.Piece.Run.Attrs.IsRoundabout))
        {
            long g = rbUf.Find(e.From);
            if (!jidOfGroup.TryGetValue(g, out var jid)) { jid = (uint)(jidOfGroup.Count + 1); jidOfGroup[g] = jid; ringNodes[jid] = new(); }
            ringNodes[jid].Add(e.From); ringNodes[jid].Add(e.To);
        }
        var junctions = new Dictionary<uint, (int Arms, bool Roundabout)>();
        foreach (var (jid, nodes) in ringNodes)
        {
            int arms = keptEdges.Count(e => !e.Piece.Run.Attrs.IsRoundabout && (nodes.Contains(e.From) || nodes.Contains(e.To)));
            junctions[jid] = (Math.Min(255, arms), true);
        }

        // 7. compact node indices in order of first use
        var index = new Dictionary<long, int>();
        var nodeList = new List<Vec2>();
        int Idx(long id)
        {
            if (!index.TryGetValue(id, out var i)) { i = nodeList.Count; index[id] = i; nodeList.Add(P(id)); }
            return i;
        }
        var edges = new List<GraphEdge>(keptEdges.Count);
        foreach (var (from, to, pc, pts) in keptEdges)
        {
            var a = pc.Run.Attrs;
            int flags = (a.Oneway == Oneway.Both ? GraphEdge.FlagTwoWay : 0) | (a.Grade << 1) | (a.SpeedTagged ? GraphEdge.FlagSpeedTagged : 0);
            uint jid = a.IsRoundabout ? jidOfGroup[rbUf.Find(from)] : 0;
            edges.Add(new GraphEdge(Idx(from), Idx(to), flags, a.Cls, a.SpeedKmh, a.WidthM, jid, pts, pc.Run.Way.Id, a.Name, a.Ref));
        }

        return new RoadGraph(nodeList, edges, junctions, racewayLines,
            new BuildReport(kept, blockedCount, outside, dropped, raceways));
    }

    static void AddPiece(Run run, List<long> nodes, List<Piece> pieces, HashSet<long> graphNodes)
    {
        if (nodes.Count < 2) return;
        if (nodes[0] == nodes[^1])
        {
            if (nodes.Count < 3) return; // a, a: nothing to drive
            int mid = nodes.Count / 2;
            graphNodes.Add(nodes[mid]);
            AddPiece(run, nodes.GetRange(0, mid + 1), pieces, graphNodes);
            AddPiece(run, nodes.GetRange(mid, nodes.Count - mid), pieces, graphNodes);
            return;
        }
        if (nodes.Count > MaxPointsPerEdge)
        {
            int cut = MaxPointsPerEdge - 1;
            graphNodes.Add(nodes[cut]);
            AddPiece(run, nodes.GetRange(0, cut + 1), pieces, graphNodes);
            AddPiece(run, nodes.GetRange(cut, nodes.Count - cut), pieces, graphNodes);
            return;
        }
        pieces.Add(new Piece(nodes[0], nodes[^1], nodes, run));
    }

    /// <summary>Drops points closer than 0.25 m to the previous kept point; the first and last points always stay.</summary>
    static List<Vec2> Dedupe(List<Vec2> pts)
    {
        var o = new List<Vec2>(pts.Count) { pts[0] };
        for (int i = 1; i < pts.Count; i++)
        {
            bool last = i == pts.Count - 1;
            if (Dist(o[^1], pts[i]) < MinPointSpacingM)
            {
                if (last) { if (o.Count > 1) o[^1] = pts[i]; else o.Add(pts[i]); } // the end node always stays: it may be a junction
                continue;
            }
            o.Add(pts[i]);
        }
        return o;
    }

    static double Dist(Vec2 a, Vec2 b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    sealed class UnionFind
    {
        readonly Dictionary<long, long> _parent = new();

        public long Find(long x)
        {
            if (!_parent.TryGetValue(x, out var p)) { _parent[x] = x; return x; }
            if (p == x) return x;
            long root = Find(p);
            _parent[x] = root;
            return root;
        }

        public void Union(long a, long b)
        {
            long ra = Find(a), rb = Find(b);
            if (ra != rb) _parent[ra] = rb;
        }
    }
}
