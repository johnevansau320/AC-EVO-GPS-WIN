using System.Globalization;
using System.Text;
using AcEvoGps.Map;
using AcEvoGps.Map.Build;
using AcEvoGps.Map.MapFormat;

namespace AcEvoGps.App;

public sealed record Poi(int Type, float X, float Z)
{
    public const int Fuel = 1, Parking = 3;

    public static string Label(int t) => t == Fuel ? "Fuel station" : "Parking";
}

/// <summary>A road-number shield ("B 258", "A 61") placed on the map.</summary>
public sealed record MapRoadLabel(string Text, float X, float Z);

/// <summary>A background area (OSM land use, water, building): ring 0 is the outer ring, the rest are holes. Bounds are the outer ring's.</summary>
public sealed class MapArea
{
    public AreaKind Kind;
    public float[][] X = Array.Empty<float[]>(), Z = Array.Empty<float[]>();
    public float MinX, MinZ, MaxX, MaxZ;
}

public sealed class City
{
    public string Id { get; }
    public string Name { get; }
    public float X { get; }
    public float Z { get; }
    public string Key { get; }

    public City(string id, string name, float x, float z) { Id = id; Name = name; X = x; Z = z; Key = Normalize(name); }

    /// <summary>Lower-case, accent-free name for searching.</summary>
    public static string Normalize(string s)
    {
        var d = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(d.Length);
        foreach (var ch in d)
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(ch);
        return sb.ToString().ToLowerInvariant();
    }
}

/// <summary>
/// The free-roam road network, read from an acevomap.bin through the map library: edges are polylines between nodes, in the map frame
/// (metres, x east, z south, see <see cref="MapFrame"/>), laid out in flat arrays for the router, navigator and map view.
/// </summary>
public sealed class MapData
{
    public int Version;
    public MapFrame Frame = new(0, 0);
    public float MinX, MinZ, MaxX, MaxZ;
    public int NodeCount, EdgeCount;
    public float[] NodeX = Array.Empty<float>(), NodeZ = Array.Empty<float>();
    public int[] EFrom = Array.Empty<int>(), ETo = Array.Empty<int>();
    public byte[] EFlags = Array.Empty<byte>(), ECls = Array.Empty<byte>(), EGrade = Array.Empty<byte>();
    public ushort[] ESpeed = Array.Empty<ushort>();
    public float[] EWidth = Array.Empty<float>();
    public uint[] EJid = Array.Empty<uint>();
    public string?[] EName = Array.Empty<string?>(), ERef = Array.Empty<string?>();
    public long[] EWayId = Array.Empty<long>();
    public int[] EPtStart = Array.Empty<int>();
    public float[] PtX = Array.Empty<float>(), PtZ = Array.Empty<float>();
    public float[] ELen = Array.Empty<float>();
    public HashSet<uint> Roundabouts = new();
    public List<City> Cities = new();
    public List<Poi> Pois = new();
    public List<MapRoadLabel> RoadLabels = new();
    public List<Address> Addresses = new();
    public List<Place> Places = new();
    public Place? Nordschleife;
    /// <summary>Raceway lines (the Nordschleife and its pit lanes), one array per line: drawn, never routed.</summary>
    public List<float[]> RacewayX = new(), RacewayZ = new();
    public List<MapArea> Areas = new();
    /// <summary>Rivers and streams, drawn as lines under the roads.</summary>
    public List<(WaterwayKind Kind, float[] X, float[] Z)> Waterways = new();

    // per-point lift and lane data of the ATS maps: the free-roam map has none
    public byte[] PtLift = Array.Empty<byte>();
    public bool[] EHasLift = Array.Empty<bool>();
    public byte[] LaneN = Array.Empty<byte>();
    public ushort[] LaneMask = Array.Empty<ushort>();

    // spatial grid (CSR layout)
    const float Cell = 400f;
    int cols, rows;
    int[] cellStart = Array.Empty<int>(), cellEdges = Array.Empty<int>(), stamp = Array.Empty<int>();
    int stampGen;

    public static MapData Load(string path)
    {
        using var fs = File.OpenRead(path);
        return FromContents(MapFileReader.Read(fs));
    }

    public static MapData FromContents(MapContents c)
    {
        var m = new MapData { Version = c.Version, Frame = c.Frame };
        int nn = c.Nodes.Count, en = c.Edges.Count;
        m.NodeCount = nn; m.NodeX = new float[nn]; m.NodeZ = new float[nn];
        for (int i = 0; i < nn; i++) { m.NodeX[i] = (float)c.Nodes[i].X; m.NodeZ[i] = (float)c.Nodes[i].Y; }
        foreach (var (jid, j) in c.Junctions) if (j.Roundabout) m.Roundabouts.Add(jid);
        m.EdgeCount = en;
        m.EFrom = new int[en]; m.ETo = new int[en]; m.EFlags = new byte[en]; m.ECls = new byte[en]; m.EGrade = new byte[en];
        m.ESpeed = new ushort[en]; m.EWidth = new float[en]; m.EJid = new uint[en]; m.EPtStart = new int[en + 1];
        m.EName = new string?[en]; m.ERef = new string?[en]; m.EWayId = new long[en];
        int total = 0;
        foreach (var e in c.Edges) total += e.Points.Count;
        m.PtX = new float[total]; m.PtZ = new float[total];
        int pp = 0;
        for (int i = 0; i < en; i++)
        {
            var e = c.Edges[i];
            m.EFrom[i] = e.From; m.ETo[i] = e.To; m.EFlags[i] = (byte)e.Flags; m.ECls[i] = (byte)e.Cls;
            m.ESpeed[i] = (ushort)e.SpeedKmh; m.EWidth[i] = e.WidthM; m.EJid[i] = e.Jid;
            m.EName[i] = e.Name; m.ERef[i] = e.Ref; m.EWayId[i] = e.WayId;
            m.EPtStart[i] = pp;
            foreach (var p in e.Points) { m.PtX[pp] = (float)p.X; m.PtZ[pp] = (float)p.Y; pp++; }
        }
        m.EPtStart[en] = pp;
        foreach (var t in c.Towns) m.Cities.Add(new City(t.Id, t.Name, (float)t.Pos.X, (float)t.Pos.Y));
        foreach (var l in c.RoadLabels) m.RoadLabels.Add(new MapRoadLabel(l.Text, (float)l.Pos.X, (float)l.Pos.Y));
        m.Addresses.AddRange(c.Addresses);
        m.Places.AddRange(c.Places);
        foreach (var p in c.Places)
        {
            if (p.Kind == PlaceKind.Fuel) m.Pois.Add(new Poi(Poi.Fuel, (float)p.Pos.X, (float)p.Pos.Y));
            else if (p.Kind == PlaceKind.Parking) m.Pois.Add(new Poi(Poi.Parking, (float)p.Pos.X, (float)p.Pos.Y));
            else if (p.Kind == PlaceKind.Nordschleife) m.Nordschleife ??= p;
        }
        foreach (var line in c.RacewayLines)
        {
            m.RacewayX.Add(line.Select(p => (float)p.X).ToArray());
            m.RacewayZ.Add(line.Select(p => (float)p.Y).ToArray());
        }
        foreach (var a in c.Areas)
        {
            var rings = new[] { a.Outer }.Concat(a.Holes).ToList();
            var area = new MapArea
            {
                Kind = a.Kind,
                X = rings.Select(r => r.Select(p => (float)p.X).ToArray()).ToArray(),
                Z = rings.Select(r => r.Select(p => (float)p.Y).ToArray()).ToArray(),
            };
            area.MinX = area.X[0].Min(); area.MaxX = area.X[0].Max(); area.MinZ = area.Z[0].Min(); area.MaxZ = area.Z[0].Max();
            m.Areas.Add(area);
        }
        foreach (var w in c.Waterways) m.Waterways.Add((w.Kind, w.Points.Select(p => (float)p.X).ToArray(), w.Points.Select(p => (float)p.Y).ToArray()));
        m.BuildIndexes();
        return m;
    }

    /// <summary>Everything worked out from the arrays: edge lengths, grades (flag bits 1-2), bounds, sorted towns and the edge grid.</summary>
    public void BuildIndexes()
    {
        ELen = new float[EdgeCount]; EGrade = new byte[EdgeCount];
        MinX = MinZ = float.MaxValue; MaxX = MaxZ = float.MinValue;
        for (int i = 0; i < NodeCount; i++) Grow(NodeX[i], NodeZ[i]);
        for (int e = 0; e < EdgeCount; e++)
        {
            EGrade[e] = (byte)((EFlags[e] >> 1) & 3);
            float len = 0;
            for (int p = EPtStart[e]; p < EPtStart[e + 1]; p++)
            {
                Grow(PtX[p], PtZ[p]);
                if (p > EPtStart[e]) { float dx = PtX[p] - PtX[p - 1], dz = PtZ[p] - PtZ[p - 1]; len += MathF.Sqrt(dx * dx + dz * dz); }
            }
            ELen[e] = MathF.Max(len, 0.5f);
        }
        if (MinX > MaxX) { MinX = MinZ = 0; MaxX = MaxZ = 1; }
        Cities.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
        BuildGrid();

        void Grow(float x, float z) { if (x < MinX) MinX = x; if (x > MaxX) MaxX = x; if (z < MinZ) MinZ = z; if (z > MaxZ) MaxZ = z; }
    }

    void BuildGrid()
    {
        cols = (int)((MaxX - MinX) / Cell) + 2;
        rows = (int)((MaxZ - MinZ) / Cell) + 2;
        var counts = new int[cols * rows + 1];
        void Each(Action<int, int> f)
        {
            for (int e = 0; e < EdgeCount; e++)
            {
                float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
                for (int p = EPtStart[e]; p < EPtStart[e + 1]; p++)
                {
                    float x = PtX[p], z = PtZ[p];
                    if (x < x0) x0 = x; if (x > x1) x1 = x; if (z < z0) z0 = z; if (z > z1) z1 = z;
                }
                if (x0 > x1) continue;
                int cx0 = CellX(x0), cx1 = CellX(x1), cz0 = CellZ(z0), cz1 = CellZ(z1);
                for (int cz = cz0; cz <= cz1; cz++) for (int cx = cx0; cx <= cx1; cx++) f(e, cz * cols + cx);
            }
        }
        Each((_, c) => counts[c + 1]++);
        for (int i = 1; i < counts.Length; i++) counts[i] += counts[i - 1];
        cellStart = counts;
        cellEdges = new int[counts[^1]];
        var fill = new int[cols * rows];
        Each((e, c) => { cellEdges[cellStart[c] + fill[c]] = e; fill[c]++; });
        stamp = new int[EdgeCount];
    }

    int CellX(float x) => Math.Clamp((int)((x - MinX) / Cell), 0, cols - 1);
    int CellZ(float z) => Math.Clamp((int)((z - MinZ) / Cell), 0, rows - 1);

    /// <summary>Calls f once for every edge whose grid cells intersect the square [x±r, z±r].</summary>
    public void QueryEdges(float x, float z, float r, Action<int> f)
    {
        int gen = ++stampGen;
        int cx0 = CellX(x - r), cx1 = CellX(x + r), cz0 = CellZ(z - r), cz1 = CellZ(z + r);
        for (int cz = cz0; cz <= cz1; cz++)
            for (int cx = cx0; cx <= cx1; cx++)
            {
                int c = cz * cols + cx;
                for (int k = cellStart[c]; k < cellStart[c + 1]; k++)
                {
                    int e = cellEdges[k];
                    if (stamp[e] != gen) { stamp[e] = gen; f(e); }
                }
            }
    }

    public bool IsTwoWay(int e) => (EFlags[e] & 1) != 0;
    public bool IsFerry(int e) => false;    // the free-roam map has no ferries
    public bool IsHidden(int e) => false;   // nor invisible roads
    /// <summary>The edge's speed limit comes from an OSM maxspeed tag (not the default for its road class).</summary>
    public bool IsSpeedTagged(int e) => (EFlags[e] & GraphEdge.FlagSpeedTagged) != 0;
    /// <summary>What to call the road: its number ("B 258") if it has one, else its name, else null.</summary>
    public string? RoadText(int e) => ERef[e] ?? EName[e];
    public int LanesAtEntry(int e) => e < LaneN.Length ? LaneN[e] : 0;
    public int LaneMaskOf(int e) => e < LaneMask.Length ? LaneMask[e] : 0;

    public int DeFrom(int de) => (de & 1) == 0 ? EFrom[de >> 1] : ETo[de >> 1];
    public int DeTo(int de) => (de & 1) == 0 ? ETo[de >> 1] : EFrom[de >> 1];
    public int DeCount(int de) { int e = de >> 1; return EPtStart[e + 1] - EPtStart[e]; }
    public float DeX(int de, int i) { int e = de >> 1; return (de & 1) == 0 ? PtX[EPtStart[e] + i] : PtX[EPtStart[e + 1] - 1 - i]; }
    /// <summary>Lift (metres) of point i of a directed edge.</summary>
    public float DeLift(int de, int i) { if (PtLift.Length == 0) return 0; int e = de >> 1; return 0.5f * ((de & 1) == 0 ? PtLift[EPtStart[e] + i] : PtLift[EPtStart[e + 1] - 1 - i]); }
    public float DeZ(int de, int i) { int e = de >> 1; return (de & 1) == 0 ? PtZ[EPtStart[e] + i] : PtZ[EPtStart[e + 1] - 1 - i]; }
}
