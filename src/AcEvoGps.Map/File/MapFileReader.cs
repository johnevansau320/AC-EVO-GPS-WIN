using System.IO.Compression;
using System.Text;
using AcEvoGps.Map.Build;

namespace AcEvoGps.Map.MapFormat;

/// <summary>Reads an acevomap.bin written by <see cref="MapFileWriter"/> (version 12).</summary>
public static class MapFileReader
{
    public static MapContents Read(Stream input)
    {
        using var raw = new MemoryStream();
        using (var z = new ZLibStream(input, CompressionMode.Decompress, leaveOpen: true)) z.CopyTo(raw);
        raw.Position = 0;
        var r = new BinaryReader(raw, Encoding.UTF8);

        if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "ETSM") throw new InvalidDataException("not an AC EVO GPS map file");
        int version = r.ReadUInt16();
        r.ReadUInt16();
        if (version != MapFileWriter.FileVersion) throw new InvalidDataException($"unsupported map version {version}");
        r.ReadBytes(16); // bounds

        var nodes = new Vec2[r.ReadUInt32()];
        for (int i = 0; i < nodes.Length; i++) nodes[i] = new Vec2(r.ReadSingle(), r.ReadSingle());

        var junctions = new Dictionary<uint, (int, bool)>();
        uint jn = r.ReadUInt32();
        for (int i = 0; i < jn; i++) { uint jid = r.ReadUInt32(); int arms = r.ReadByte(); junctions[jid] = (arms, r.ReadByte() != 0); }

        int en = (int)r.ReadUInt32();
        var raws = new List<(int From, int To, int Flags, int Cls, int Speed, float Width, uint Jid, List<Vec2> Pts)>(en);
        for (int i = 0; i < en; i++)
        {
            int from = (int)r.ReadUInt32(), to = (int)r.ReadUInt32();
            int flags = r.ReadByte(), cls = r.ReadByte(), speed = r.ReadByte() * 5;
            float width = r.ReadByte() / 4f;
            uint jid = r.ReadUInt32();
            int np = r.ReadByte();
            var start = nodes[from];
            int qx = (int)Math.Floor((float)start.X * 4 + 0.5), qz = (int)Math.Floor((float)start.Y * 4 + 0.5);
            var pts = new List<Vec2>(np);
            for (int k = 0; k < np; k++) { qx += r.ReadInt16(); qz += r.ReadInt16(); pts.Add(new Vec2(qx / 4.0, qz / 4.0)); }
            raws.Add((from, to, flags, cls, speed, width, jid, pts));
        }

        var towns = new List<Town>();
        uint cn = r.ReadUInt32();
        for (int i = 0; i < cn; i++) { string id = Str(r), name = Str(r); towns.Add(new Town(id, name, "", new Vec2(r.ReadSingle(), r.ReadSingle()))); }

        uint companies = r.ReadUInt32();
        for (int i = 0; i < companies; i++) { Str(r); Str(r); r.ReadBytes(8); }
        uint pois = r.ReadUInt32();
        r.ReadBytes((int)pois * 9);
        uint lanes = r.ReadUInt32();
        r.ReadBytes((int)lanes * 7);
        uint companyNames = r.ReadUInt32();
        for (int i = 0; i < companyNames; i++) { Str(r); Str(r); }
        var labels = new List<RoadLabel>();
        uint ln = r.ReadUInt32();
        for (int i = 0; i < ln; i++) { string t = Str(r); labels.Add(new RoadLabel(t, new Vec2(r.ReadSingle(), r.ReadSingle()))); }
        var areas = new List<AreaShape>();
        uint an0 = r.ReadUInt32();
        AreaKind? outerKind = null; List<Vec2>? outer = null; List<IReadOnlyList<Vec2>>? holes = null;
        void Flush() { if (outer != null) areas.Add(new AreaShape(outerKind!.Value, outer, holes!)); outer = null; holes = null; }
        for (int i = 0; i < an0; i++)
        {
            int kb = r.ReadByte();
            var pts = Points(r);
            bool hole = (kb & MapFileWriter.HoleFlag) != 0;
            int kind = kb & 0x7F;
            if (hole) { if (outer != null && kind == (int)outerKind!.Value) holes!.Add(pts); continue; }   // a hole without its outer ring is skipped
            Flush();
            if (kind is >= 1 and <= (int)AreaKind.Building) { outerKind = (AreaKind)kind; outer = pts; holes = new List<IReadOnlyList<Vec2>>(); }
        }
        Flush();
        uint borders = r.ReadUInt32();
        for (int i = 0; i < borders; i++) { r.ReadByte(); Str(r); r.ReadBytes(8); }
        uint cityCountries = r.ReadUInt32();
        for (int i = 0; i < cityCountries; i++) { Str(r); Str(r); }
        uint lifts = r.ReadUInt32();
        for (int i = 0; i < lifts; i++) { int e = (int)r.ReadUInt32(); r.ReadBytes(raws[e].Pts.Count); }

        // ---- AC EVO ----
        var frame = new MapFrame(r.ReadDouble(), r.ReadDouble());
        Str(r); // projection
        var strings = new string[r.ReadUInt32()];
        for (int i = 0; i < strings.Length; i++) strings[i] = Str(r);
        string? Opt(uint i) => i == 0 ? null : strings[i];

        var text = new (uint Name, uint Ref)[en];
        for (int i = 0; i < en; i++) text[i] = (r.ReadUInt32(), r.ReadUInt32());
        var wayIds = new long[en];
        for (int i = 0; i < en; i++) wayIds[i] = r.ReadInt64();

        var edges = new List<GraphEdge>(en);
        for (int i = 0; i < en; i++)
        {
            var e = raws[i];
            edges.Add(new GraphEdge(e.From, e.To, e.Flags, e.Cls, e.Speed, e.Width, e.Jid, e.Pts, wayIds[i], Opt(text[i].Name), Opt(text[i].Ref)));
        }

        var addresses = new List<Address>();
        uint an = r.ReadUInt32();
        for (int i = 0; i < an; i++)
        {
            uint street = r.ReadUInt32(); string number = Str(r); uint town = r.ReadUInt32(), post = r.ReadUInt32();
            addresses.Add(new Address(strings[street], number, strings[town], Opt(post), new Vec2(r.ReadSingle(), r.ReadSingle())));
        }

        var places = new List<Place>();
        uint pn = r.ReadUInt32();
        for (int i = 0; i < pn; i++) { var kind = (PlaceKind)r.ReadByte(); string name = Str(r); places.Add(new Place(name, kind, new Vec2(r.ReadSingle(), r.ReadSingle()))); }

        var raceways = new List<IReadOnlyList<Vec2>>();
        uint rn = r.ReadUInt32();
        for (int i = 0; i < rn; i++)
        {
            int np = r.ReadUInt16();
            var line = new List<Vec2>(np);
            for (int k = 0; k < np; k++) line.Add(new Vec2(r.ReadSingle(), r.ReadSingle()));
            raceways.Add(line);
        }

        var waterways = new List<Waterway>();
        uint wn = r.ReadUInt32();
        for (int i = 0; i < wn; i++)
        {
            int kind = r.ReadByte();
            var pts = Points(r);
            if (kind is 1 or 2) waterways.Add(new Waterway((WaterwayKind)kind, pts));
        }

        return new MapContents
        {
            Version = version, Frame = frame, Nodes = nodes, Edges = edges, Junctions = junctions, Towns = towns,
            RoadLabels = labels, Addresses = addresses, Places = places, RacewayLines = raceways,
            Areas = areas, Waterways = waterways,
        };
    }

    static List<Vec2> Points(BinaryReader r)
    {
        int n = r.ReadUInt16();
        var pts = new List<Vec2>(n);
        for (int k = 0; k < n; k++) pts.Add(new Vec2(r.ReadSingle(), r.ReadSingle()));
        return pts;
    }

    static string Str(BinaryReader r) => Encoding.UTF8.GetString(r.ReadBytes(r.ReadByte()));
}
