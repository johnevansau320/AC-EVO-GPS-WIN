using AcEvoGps.Map.Osm;

namespace AcEvoGps.Map.Build;

/// <summary>Background area kinds. The value is also the draw order (lowest first) and the byte written to the map file.</summary>
public enum AreaKind : byte { Farmland = 1, Grass, Forest, Residential, Commercial, Industrial, Parking, Water, Building }

public enum WaterwayKind : byte { River = 1, Stream = 2 }

/// <summary>
/// A filled background area in map coordinates. Rings are open (the first point is not repeated). The outer ring has a positive
/// signed area, holes a negative one, so a nonzero fill cuts the holes out even when the renderer merges all areas of a kind.
/// </summary>
public sealed record AreaShape(AreaKind Kind, IReadOnlyList<Vec2> Outer, IReadOnlyList<IReadOnlyList<Vec2>> Holes);

public sealed record Waterway(WaterwayKind Kind, IReadOnlyList<Vec2> Points);

public sealed record BackgroundData(IReadOnlyList<AreaShape> Areas, IReadOnlyList<Waterway> Waterways)
{
    public static readonly BackgroundData Empty = new(Array.Empty<AreaShape>(), Array.Empty<Waterway>());
}

/// <summary>The map's OpenStreetMap background: land use, land cover, water and buildings as areas; rivers and streams as lines.</summary>
public static class BackgroundBuilder
{
    public const double ClipMarginM = 200, SimplifyM = 1.0, SimplifyBuildingM = 0.3;
    public const double MinAreaM2 = 100, MinBuildingAreaM2 = 4;
    public const int MaxRingPoints = 65_535;

    static readonly Dictionary<string, AreaKind> Landuse = new()
    {
        ["farmland"] = AreaKind.Farmland, ["farmyard"] = AreaKind.Farmland, ["orchard"] = AreaKind.Farmland, ["vineyard"] = AreaKind.Farmland,
        ["allotments"] = AreaKind.Farmland, ["plant_nursery"] = AreaKind.Farmland,
        ["meadow"] = AreaKind.Grass, ["grass"] = AreaKind.Grass, ["village_green"] = AreaKind.Grass, ["recreation_ground"] = AreaKind.Grass,
        ["cemetery"] = AreaKind.Grass,
        ["forest"] = AreaKind.Forest,
        ["residential"] = AreaKind.Residential,
        ["commercial"] = AreaKind.Commercial, ["retail"] = AreaKind.Commercial,
        ["industrial"] = AreaKind.Industrial, ["railway"] = AreaKind.Industrial, ["quarry"] = AreaKind.Industrial,
        ["construction"] = AreaKind.Industrial, ["garages"] = AreaKind.Industrial,
    };
    static readonly HashSet<string> WaterLanduse = new() { "reservoir", "basin" };
    static readonly HashSet<string> GrassLeisure = new() { "park", "pitch", "golf_course", "garden" };
    static readonly HashSet<string> GrassNatural = new() { "grassland", "heath", "scrub" };

    /// <summary>The area kind of a way's or multipolygon's tags. Precedence: building, water, parking, landuse, natural/leisure.</summary>
    public static AreaKind? Classify(IReadOnlyDictionary<string, string> tags)
    {
        string? Get(string k) => tags.TryGetValue(k, out var v) ? v : null;
        var building = Get("building");
        if (building is not null && building != "no") return AreaKind.Building;
        var landuse = Get("landuse"); var natural = Get("natural");
        if (natural == "water" || (landuse is not null && WaterLanduse.Contains(landuse)) || Get("waterway") == "riverbank") return AreaKind.Water;
        if (Get("amenity") == "parking") return AreaKind.Parking;
        if (landuse is not null && Landuse.TryGetValue(landuse, out var k)) return k;
        if (natural == "wood") return AreaKind.Forest;
        if (natural is not null && GrassNatural.Contains(natural)) return AreaKind.Grass;
        var leisure = Get("leisure");
        if (leisure is not null && GrassLeisure.Contains(leisure)) return AreaKind.Grass;
        return null;
    }

    public static WaterwayKind? ClassifyWaterway(IReadOnlyDictionary<string, string> tags) =>
        tags.TryGetValue("waterway", out var w)
            ? w switch { "river" or "canal" => WaterwayKind.River, "stream" => WaterwayKind.Stream, _ => null }
            : null;

    /// <summary>½ Σ (x_i·z_{i+1} − x_{i+1}·z_i) over the open ring (map X = x, Y = z).</summary>
    public static double SignedArea(IReadOnlyList<Vec2> ring)
    {
        double s = 0;
        for (int i = 0; i < ring.Count; i++)
        {
            var a = ring[i]; var b = ring[(i + 1) % ring.Count];
            s += a.X * b.Y - b.X * a.Y;
        }
        return s / 2;
    }

    /// <summary>The axis-aligned map box around the four corners of the extract's bbox (south, west, north, east), grown by <see cref="ClipMarginM"/>.</summary>
    public static (double MinX, double MinZ, double MaxX, double MaxZ) ClipBox(MapFrame frame, double[] bbox)
    {
        var c = new[] { frame.ToMap(bbox[0], bbox[1]), frame.ToMap(bbox[0], bbox[3]), frame.ToMap(bbox[2], bbox[1]), frame.ToMap(bbox[2], bbox[3]) };
        return (c.Min(p => p.X) - ClipMarginM, c.Min(p => p.Y) - ClipMarginM, c.Max(p => p.X) + ClipMarginM, c.Max(p => p.Y) + ClipMarginM);
    }

    public static BackgroundData Build(OsmData osm, MapFrame frame, double[] bbox)
    {
        if (bbox.Length != 4) throw new ArgumentException("bbox must be [south, west, north, east]", nameof(bbox));
        var box = ClipBox(frame, bbox);
        var areas = new List<AreaShape>();

        List<Vec2>? Project(IReadOnlyList<long> ids)
        {
            var pts = new List<Vec2>(ids.Count);
            foreach (var id in ids)
            {
                var p = osm.Position(id);
                if (p is null) return null;          // a node the extract lacks: never draw a ring with a jump
                pts.Add(frame.ToMap(p.Value.Lat, p.Value.Lon));
            }
            return pts;
        }

        // closed ways with an area kind of their own
        foreach (var w in osm.Ways)
        {
            if (Classify(w.Tags) is not { } kind) continue;
            if (w.NodeIds.Count < 4 || w.NodeIds[0] != w.NodeIds[^1]) continue;
            var pts = Project(w.NodeIds.Take(w.NodeIds.Count - 1).ToList());
            if (pts is null) continue;
            if (Ring(pts, kind, box) is { } outer) areas.Add(new AreaShape(kind, outer, Array.Empty<IReadOnlyList<Vec2>>()));
        }

        // multipolygons
        var waysById = new Dictionary<long, OsmWay>();
        foreach (var w in osm.Ways) waysById[w.Id] = w;
        foreach (var r in osm.Relations)
        {
            if (!r.Tags.TryGetValue("type", out var type) || type != "multipolygon") continue;
            if (Classify(r.Tags) is not { } kind) continue;
            var outers = new List<List<Vec2>>();
            var inners = new List<List<Vec2>>();
            foreach (var (role, list) in new[] { ("outer", outers), ("inner", inners) })
            {
                var members = r.Members.Where(m => m.Type == "way" && (m.Role == role || (role == "outer" && m.Role == "")))
                    .Select(m => waysById.GetValueOrDefault(m.Ref)).Where(w => w is not null && w.NodeIds.Count >= 2).Select(w => w!.NodeIds).ToList();
                foreach (var chain in JoinRings(members))
                    if (Project(chain) is { } pts) list.Add(pts);
            }
            // each inner ring goes to the first outer ring that contains most of its points (before clipping): an inner ring often
            // shares a node with its outer ring, and a point on the edge can test either way
            var holesOf = outers.Select(_ => new List<List<Vec2>>()).ToList();
            foreach (var inner in inners)
            {
                int o = outers.FindIndex(outer => inner.Count(p => Contains(outer, p)) * 2 > inner.Count);
                if (o >= 0) holesOf[o].Add(inner);
            }
            for (int i = 0; i < outers.Count; i++)
            {
                if (Ring(outers[i], kind, box) is not { } outer) continue;
                var holes = new List<IReadOnlyList<Vec2>>();
                foreach (var h in holesOf[i])
                    if (Ring(h, kind, box) is { } hole) { hole.Reverse(); holes.Add(hole); }   // Ring orients positive; holes are negative
                areas.Add(new AreaShape(kind, outer, holes));
            }
        }

        var waterways = new List<Waterway>();
        foreach (var w in osm.Ways)
        {
            if (ClassifyWaterway(w.Tags) is not { } kind) continue;
            if (Project(w.NodeIds) is not { } pts || pts.Count < 2) continue;
            foreach (var piece in ClipLine(pts, box))
            {
                var s = Simplify(piece, SimplifyM, closed: false);
                if (s.Count >= 2 && s.Count <= MaxRingPoints) waterways.Add(new Waterway(kind, s));
            }
        }

        // stable: kind order, then input order (ways before multipolygons)
        var sorted = areas.Select((a, i) => (a, i)).OrderBy(t => t.a.Kind).ThenBy(t => t.i).Select(t => t.a).ToList();
        return new BackgroundData(sorted, waterways);
    }

    /// <summary>Clip, simplify, apply the drop rules and orient positive. Null when the ring is dropped.</summary>
    static List<Vec2>? Ring(List<Vec2> pts, AreaKind kind, (double MinX, double MinZ, double MaxX, double MaxZ) box)
    {
        var r = ClipRing(pts, box);
        r = Dedupe(r);
        if (r.Count < 3) return null;
        r = Simplify(r, kind == AreaKind.Building ? SimplifyBuildingM : SimplifyM, closed: true);
        r = Dedupe(r);
        if (r.Count < 3 || r.Count > MaxRingPoints) return null;
        double area = SignedArea(r);
        if (Math.Abs(area) < (kind == AreaKind.Building ? MinBuildingAreaM2 : MinAreaM2)) return null;
        if (area < 0) r.Reverse();
        return r;
    }

    static List<Vec2> Dedupe(List<Vec2> r)
    {
        var o = new List<Vec2>(r.Count);
        foreach (var p in r) if (o.Count == 0 || o[^1] != p) o.Add(p);
        while (o.Count > 1 && o[0] == o[^1]) o.RemoveAt(o.Count - 1);
        return o;
    }

    /// <summary>Joins member ways (node id lists) end to end into closed rings; a chain that never closes is dropped.</summary>
    static List<List<long>> JoinRings(List<IReadOnlyList<long>> ways)
    {
        var rings = new List<List<long>>();
        var left = ways.Select(w => w.ToList()).ToList();
        while (left.Count > 0)
        {
            var chain = left[0]; left.RemoveAt(0);
            bool grew = true;
            while (chain[0] != chain[^1] && grew)
            {
                grew = false;
                for (int i = 0; i < left.Count; i++)
                {
                    var w = left[i];
                    if (w[0] == chain[^1]) chain.AddRange(w.Skip(1));
                    else if (w[^1] == chain[^1]) chain.AddRange(Enumerable.Reverse(w).Skip(1));
                    else if (w[^1] == chain[0]) chain.InsertRange(0, w.Take(w.Count - 1));
                    else if (w[0] == chain[0]) chain.InsertRange(0, Enumerable.Reverse(w).Take(w.Count - 1));
                    else continue;
                    left.RemoveAt(i); grew = true; break;
                }
            }
            if (chain.Count >= 4 && chain[0] == chain[^1]) { chain.RemoveAt(chain.Count - 1); rings.Add(chain); }
        }
        return rings;
    }

    static bool Contains(IReadOnlyList<Vec2> ring, Vec2 p)
    {
        bool inside = false;
        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
        {
            var a = ring[i]; var b = ring[j];
            if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
        }
        return inside;
    }

    /// <summary>Sutherland–Hodgman against the box's four sides.</summary>
    static List<Vec2> ClipRing(List<Vec2> ring, (double MinX, double MinZ, double MaxX, double MaxZ) box)
    {
        var r = ring;
        r = ClipSide(r, p => p.X >= box.MinX, (a, b) => Cut(a, b, (box.MinX - a.X) / (b.X - a.X)));
        r = ClipSide(r, p => p.X <= box.MaxX, (a, b) => Cut(a, b, (box.MaxX - a.X) / (b.X - a.X)));
        r = ClipSide(r, p => p.Y >= box.MinZ, (a, b) => Cut(a, b, (box.MinZ - a.Y) / (b.Y - a.Y)));
        r = ClipSide(r, p => p.Y <= box.MaxZ, (a, b) => Cut(a, b, (box.MaxZ - a.Y) / (b.Y - a.Y)));
        return r;
    }

    static Vec2 Cut(Vec2 a, Vec2 b, double t) => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);

    static List<Vec2> ClipSide(List<Vec2> ring, Func<Vec2, bool> inside, Func<Vec2, Vec2, Vec2> cross)
    {
        var o = new List<Vec2>(ring.Count + 4);
        if (ring.Count == 0) return o;
        var prev = ring[^1]; bool pin = inside(prev);
        foreach (var cur in ring)
        {
            bool cin = inside(cur);
            if (cin) { if (!pin) o.Add(cross(prev, cur)); o.Add(cur); }
            else if (pin) o.Add(cross(prev, cur));
            prev = cur; pin = cin;
        }
        return o;
    }

    /// <summary>Cuts a polyline into the pieces inside the box.</summary>
    static List<List<Vec2>> ClipLine(List<Vec2> line, (double MinX, double MinZ, double MaxX, double MaxZ) box)
    {
        var pieces = new List<List<Vec2>>();
        List<Vec2>? cur = null;
        for (int i = 0; i + 1 < line.Count; i++)
        {
            if (ClipSegment(line[i], line[i + 1], box) is not { } seg) { cur = null; continue; }
            if (cur is null || cur[^1] != seg.A) { cur = new List<Vec2> { seg.A }; pieces.Add(cur); }
            cur.Add(seg.B);
            if (seg.B != line[i + 1]) cur = null;   // it left the box
        }
        return pieces;
    }

    /// <summary>Liang–Barsky.</summary>
    static (Vec2 A, Vec2 B)? ClipSegment(Vec2 a, Vec2 b, (double MinX, double MinZ, double MaxX, double MaxZ) box)
    {
        double t0 = 0, t1 = 1, dx = b.X - a.X, dz = b.Y - a.Y;
        foreach (var (p, q) in new[] { (-dx, a.X - box.MinX), (dx, box.MaxX - a.X), (-dz, a.Y - box.MinZ), (dz, box.MaxZ - a.Y) })
        {
            if (p == 0) { if (q < 0) return null; continue; }
            double t = q / p;
            if (p < 0) { if (t > t1) return null; if (t > t0) t0 = t; }
            else { if (t < t0) return null; if (t < t1) t1 = t; }
        }
        return (t0 == 0 ? a : Cut(a, b, t0), t1 == 1 ? b : Cut(a, b, t1));
    }

    /// <summary>Douglas–Peucker. A closed ring is split at its first point and the point farthest from it.</summary>
    static List<Vec2> Simplify(List<Vec2> pts, double tol, bool closed)
    {
        if (pts.Count < 3) return pts;
        if (!closed) return DouglasPeucker(pts, 0, pts.Count - 1, tol);
        int far = 0; double best = -1;
        for (int i = 1; i < pts.Count; i++)
        {
            double d = (pts[i].X - pts[0].X) * (pts[i].X - pts[0].X) + (pts[i].Y - pts[0].Y) * (pts[i].Y - pts[0].Y);
            if (d > best) { best = d; far = i; }
        }
        var loop = new List<Vec2>(pts) { pts[0] };
        var first = DouglasPeucker(loop, 0, far, tol);
        var second = DouglasPeucker(loop, far, loop.Count - 1, tol);
        first.AddRange(second.Skip(1).Take(second.Count - 2));   // drop the shared far point and the repeated first point
        // the start point itself may lie on a straight edge
        if (first.Count > 3 && Distance(first[0], first[^1], first[1]) <= tol) first.RemoveAt(0);
        return first;
    }

    static List<Vec2> DouglasPeucker(List<Vec2> p, int i0, int i1, double tol)
    {
        var keep = new bool[i1 - i0 + 1];
        keep[0] = keep[^1] = true;
        var stack = new Stack<(int, int)>();
        stack.Push((i0, i1));
        while (stack.Count > 0)
        {
            var (a, b) = stack.Pop();
            int idx = -1; double dmax = tol;
            for (int i = a + 1; i < b; i++)
            {
                double d = Distance(p[a], p[b], p[i]);
                if (d > dmax) { dmax = d; idx = i; }
            }
            if (idx < 0) continue;
            keep[idx - i0] = true;
            stack.Push((a, idx)); stack.Push((idx, b));
        }
        var o = new List<Vec2>();
        for (int i = i0; i <= i1; i++) if (keep[i - i0]) o.Add(p[i]);
        return o;
    }

    /// <summary>Distance from p to the segment a–b.</summary>
    static double Distance(Vec2 a, Vec2 b, Vec2 p)
    {
        double dx = b.X - a.X, dz = b.Y - a.Y, l2 = dx * dx + dz * dz;
        double t = l2 == 0 ? 0 : Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dz) / l2, 0, 1);
        double ex = a.X + t * dx - p.X, ez = a.Y + t * dz - p.Y;
        return Math.Sqrt(ex * ex + ez * ez);
    }
}
