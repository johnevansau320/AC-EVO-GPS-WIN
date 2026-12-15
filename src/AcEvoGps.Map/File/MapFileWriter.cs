using System.IO.Compression;
using System.Text;
using AcEvoGps.Map.Build;

namespace AcEvoGps.Map.MapFormat;

/// <summary>
/// Writes acevomap.bin: zlib-compressed "ETSM" version 12 = the ETS2-ATS GPS version 10 layout (read unchanged by the
/// forked map view, router and navigator; its areas section holds the OSM background) followed by the AC EVO sections: geo,
/// string table, edge names, edge way ids, addresses, places, raceways, waterways.
/// Areas: u32 count, then per ring u8 kind (| 0x80 for a hole of the latest outer ring), u16 n, n × (f32 x, f32 z).
/// </summary>
public static class MapFileWriter
{
    public const int FileVersion = 12;
    public const byte HoleFlag = 0x80;
    const byte PoiFuel = 1, PoiParking = 3;

    public static void Write(Stream output, MapFrame frame, RoadGraph graph, SearchData search, BackgroundData background)
    {
        using var raw = new MemoryStream();
        using (var w = new BinaryWriter(raw, Encoding.UTF8, leaveOpen: true))
        {
            w.Write(Encoding.ASCII.GetBytes("ETSM"));
            w.Write((ushort)FileVersion);
            w.Write((ushort)0);

            // bounds over nodes and edge points
            float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
            void Grow(Vec2 p) { minX = Math.Min(minX, (float)p.X); maxX = Math.Max(maxX, (float)p.X); minZ = Math.Min(minZ, (float)p.Y); maxZ = Math.Max(maxZ, (float)p.Y); }
            foreach (var n in graph.Nodes) Grow(n);
            foreach (var e in graph.Edges) foreach (var p in e.Points) Grow(p);
            if (minX > maxX) minX = minZ = maxX = maxZ = 0;
            w.Write(minX); w.Write(minZ); w.Write(maxX); w.Write(maxZ);

            w.Write((uint)graph.Nodes.Count);
            foreach (var n in graph.Nodes) { w.Write((float)n.X); w.Write((float)n.Y); }

            w.Write((uint)graph.Junctions.Count);
            foreach (var (jid, (arms, rb)) in graph.Junctions.OrderBy(j => j.Key)) { w.Write(jid); w.Write((byte)Math.Min(255, arms)); w.Write((byte)(rb ? 1 : 0)); }

            w.Write((uint)graph.Edges.Count);
            foreach (var e in graph.Edges)
            {
                if (e.Points.Count > GraphBuilder.MaxPointsPerEdge) throw new InvalidDataException("edge with more than 255 points");
                w.Write((uint)e.From); w.Write((uint)e.To);
                w.Write((byte)e.Flags); w.Write((byte)e.Cls);
                w.Write((byte)Math.Clamp(e.SpeedKmh / 5, 0, 255));
                w.Write((byte)Math.Clamp((int)(e.WidthM * 4), 0, 255));
                w.Write(e.Jid);
                w.Write((byte)e.Points.Count);
                var start = graph.Nodes[e.From];
                int qx = Q4((float)start.X), qz = Q4((float)start.Y);
                foreach (var p in e.Points)
                {
                    int px = Q4(p.X), pz = Q4(p.Y);
                    int dx = px - qx, dz = pz - qz;
                    if (dx is < short.MinValue or > short.MaxValue || dz is < short.MinValue or > short.MaxValue)
                        throw new InvalidDataException($"edge of way {e.WayId}: two points more than 8 km apart");
                    w.Write((short)dx);
                    w.Write((short)dz);
                    qx = px; qz = pz;
                }
            }

            w.Write((uint)search.Towns.Count);
            foreach (var t in search.Towns) { Str(w, t.Id); Str(w, t.Name); w.Write((float)t.Pos.X); w.Write((float)t.Pos.Y); }

            w.Write(0u); // companies

            var pois = search.Places.Where(p => p.Kind is PlaceKind.Fuel or PlaceKind.Parking).ToList();
            w.Write((uint)pois.Count);
            foreach (var p in pois) { w.Write(p.Kind == PlaceKind.Fuel ? PoiFuel : PoiParking); w.Write((float)p.Pos.X); w.Write((float)p.Pos.Y); }

            w.Write(0u); // lanes (turn:lanes: a later plan)
            w.Write(0u); // company names
            w.Write((uint)search.RoadLabels.Count);
            foreach (var l in search.RoadLabels) { Str(w, l.Text); w.Write((float)l.Pos.X); w.Write((float)l.Pos.Y); }
            w.Write((uint)background.Areas.Sum(a => 1 + a.Holes.Count));
            foreach (var a in background.Areas)
            {
                Ring(w, (byte)a.Kind, a.Outer);
                foreach (var h in a.Holes) Ring(w, (byte)((byte)a.Kind | HoleFlag), h);
            }
            w.Write(0u); // borders
            w.Write((uint)search.Towns.Count); // city countries
            foreach (var t in search.Towns) { Str(w, t.Id); Str(w, "DE"); }
            w.Write(0u); // lift (bridges: a later plan)

            // ---- AC EVO (version 11) ----
            w.Write(frame.E0); w.Write(frame.N0); Str(w, "EPSG:32632");

            var strings = new List<string> { "" };
            var index = new Dictionary<string, uint> { [""] = 0 };
            uint S(string? s)
            {
                s = Cut(s ?? "");
                if (!index.TryGetValue(s, out var i)) { i = (uint)strings.Count; index[s] = i; strings.Add(s); }
                return i;
            }
            var edgeText = graph.Edges.Select(e => (S(e.Name), S(e.Ref))).ToList();
            var addrText = search.Addresses.Select(a => (S(a.Street), S(a.Town), S(a.Postcode))).ToList();
            w.Write((uint)strings.Count);
            foreach (var s in strings) Str(w, s);

            foreach (var (name, rf) in edgeText) { w.Write(name); w.Write(rf); }
            foreach (var e in graph.Edges) w.Write(e.WayId);

            w.Write((uint)search.Addresses.Count);
            for (int i = 0; i < search.Addresses.Count; i++)
            {
                var a = search.Addresses[i];
                w.Write(addrText[i].Item1); Str(w, a.HouseNumber); w.Write(addrText[i].Item2); w.Write(addrText[i].Item3);
                w.Write((float)a.Pos.X); w.Write((float)a.Pos.Y);
            }

            w.Write((uint)search.Places.Count);
            foreach (var p in search.Places) { w.Write((byte)p.Kind); Str(w, p.Name); w.Write((float)p.Pos.X); w.Write((float)p.Pos.Y); }

            w.Write((uint)graph.RacewayLines.Count);
            foreach (var line in graph.RacewayLines)
            {
                int n = Math.Min(line.Count, ushort.MaxValue);
                w.Write((ushort)n);
                for (int i = 0; i < n; i++) { w.Write((float)line[i].X); w.Write((float)line[i].Y); }
            }

            w.Write((uint)background.Waterways.Count);
            foreach (var ww in background.Waterways) Ring(w, (byte)ww.Kind, ww.Points);
        }

        raw.Position = 0;
        using var z = new ZLibStream(output, CompressionLevel.SmallestSize, leaveOpen: true);
        raw.CopyTo(z);
    }

    static void Ring(BinaryWriter w, byte kind, IReadOnlyList<Vec2> pts)
    {
        if (pts.Count > ushort.MaxValue) throw new InvalidDataException($"a background ring or line with {pts.Count} points (at most {ushort.MaxValue})");
        w.Write(kind);
        w.Write((ushort)pts.Count);
        foreach (var p in pts) { w.Write((float)p.X); w.Write((float)p.Y); }
    }

    static int Q4(double v) => (int)Math.Floor(v * 4 + 0.5);

    static void Str(BinaryWriter w, string s)
    {
        var bytes = Encoding.UTF8.GetBytes(Cut(s));
        w.Write((byte)bytes.Length);
        w.Write(bytes);
    }

    /// <summary>Cuts a string to at most 255 UTF-8 bytes without splitting a character.</summary>
    internal static string Cut(string s)
    {
        if (Encoding.UTF8.GetByteCount(s) <= 255) return s;
        int n = s.Length;
        while (n > 0 && Encoding.UTF8.GetByteCount(s.AsSpan(0, n)) > 255)
        {
            n--;
            if (n > 0 && char.IsLowSurrogate(s[n])) n--; // never leave half a surrogate pair
        }
        return s[..n];
    }
}
