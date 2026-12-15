using System.IO.Compression;
using System.Text;
using AcEvoGps.Map.Build;
using AcEvoGps.Map.MapFormat;

namespace AcEvoGps.Map.Tests;

public class MapFileTests
{
    static (RoadGraph Graph, SearchData Search) Sample(Action<OsmBuilder>? extra = null)
    {
        var b = new OsmBuilder()
            .Node(SearchContent.NordschleifeEntryNodeId, 500, 500, "name", "Einfahrt Touristenfahrten Nordschleife")
            .Node(1, 0, 0).Node(2, 100, 0).Node(3, 200, 0).Node(4, 100, 100).Node(5, 100, -100)
            .Node(10, 300, 20).Node(11, 320, 0).Node(12, 300, -20).Node(13, 280, 0)
            .Node(40, 1000, 0, "place", "town", "name", "Adenau")
            .Node(41, 50, 50, "addr:street", "Hauptstraße", "addr:housenumber", "12a", "addr:postcode", "53518")
            .Node(42, 60, 60, "amenity", "fuel", "brand", "Aral")
            .Node(43, 100, 300).Node(44, 200, 400)
            .WayWithId(70, new long[] { 1, 2, 3 }, "highway", "secondary", "name", "Hauptstraße", "ref", "B 257", "maxspeed", "48")
            .WayWithId(71, new long[] { 4, 2, 5 }, "highway", "residential", "name", "Mühlenweg", "oneway", "yes")
            .WayWithId(72, new long[] { 3, 13 }, "highway", "residential")
            .WayWithId(73, new long[] { 10, 11, 12, 13, 10 }, "highway", "primary", "junction", "roundabout")
            .WayWithId(74, new long[] { 43, 44 }, "highway", "raceway");
        extra?.Invoke(b);
        var osm = b.Build();
        var area = OsmBuilder.Everywhere();
        var g = GraphBuilder.Build(osm, OsmBuilder.Frame, area, OsmBuilder.NoneBlocked());
        return (g, SearchContent.Build(osm, OsmBuilder.Frame, area, g));
    }

    static MapContents RoundTrip(RoadGraph g, SearchData s)
    {
        using var ms = new MemoryStream();
        MapFileWriter.Write(ms, OsmBuilder.Frame, g, s, BackgroundData.Empty);
        ms.Position = 0;
        return MapFileReader.Read(ms);
    }

    [Fact]
    public void Round_trips_a_small_map()
    {
        var (g, s) = Sample();

        var m = RoundTrip(g, s);

        Assert.Equal(12, m.Version);
        Assert.Equal(OsmBuilder.Frame, m.Frame);
        Assert.Equal(g.Nodes.Count, m.Nodes.Count);
        Assert.Equal(g.Edges.Count, m.Edges.Count);
        for (int i = 0; i < g.Edges.Count; i++)
        {
            GraphEdge a = g.Edges[i], b = m.Edges[i];
            Assert.Equal((a.From, a.To, a.Flags, a.Cls, a.Jid, a.WayId, a.Name, a.Ref), (b.From, b.To, b.Flags, b.Cls, b.Jid, b.WayId, b.Name, b.Ref));
            Assert.Equal(a.SpeedKmh / 5 * 5, b.SpeedKmh);
            Assert.Equal(a.Points.Count, b.Points.Count);
            for (int k = 0; k < a.Points.Count; k++)
            {
                Assert.InRange(b.Points[k].X - a.Points[k].X, -0.125, 0.125);
                Assert.InRange(b.Points[k].Y - a.Points[k].Y, -0.125, 0.125);
            }
        }
        Assert.Equal(g.Junctions, m.Junctions);
        Assert.Equal(s.Towns.Select(t => (t.Id, t.Name)), m.Towns.Select(t => (t.Id, t.Name)));
        Assert.Equal(s.RoadLabels.Select(l => l.Text), m.RoadLabels.Select(l => l.Text));
        var addr = Assert.Single(m.Addresses);
        Assert.Equal(("Hauptstraße", "12a", "Adenau", "53518"), (addr.Street, addr.HouseNumber, addr.Town, addr.Postcode));
        Assert.Equal(s.Places.Select(p => (p.Kind, p.Name)), m.Places.Select(p => (p.Kind, p.Name)));
        Assert.Equal(2, Assert.Single(m.RacewayLines).Count);
    }

    [Fact]
    public void Header_and_first_edge_match_the_v10_layout()
    {
        var (g, s) = Sample();
        using var ms = new MemoryStream();
        MapFileWriter.Write(ms, OsmBuilder.Frame, g, s, BackgroundData.Empty);

        using var z = new ZLibStream(new MemoryStream(ms.ToArray()), CompressionMode.Decompress);
        using var raw = new MemoryStream();
        z.CopyTo(raw);
        var r = new BinaryReader(new MemoryStream(raw.ToArray()));

        Assert.Equal("ETSM", Encoding.ASCII.GetString(r.ReadBytes(4)));
        Assert.Equal(12, r.ReadUInt16());
        Assert.Equal(0, r.ReadUInt16());
        float minX = r.ReadSingle(), minZ = r.ReadSingle(), maxX = r.ReadSingle(), maxZ = r.ReadSingle();
        Assert.True(minX < maxX && minZ < maxZ);
        Assert.Equal((uint)g.Nodes.Count, r.ReadUInt32());
        Assert.Equal((float)g.Nodes[0].X, r.ReadSingle());
        Assert.Equal((float)g.Nodes[0].Y, r.ReadSingle());
        r.BaseStream.Seek(8 * (g.Nodes.Count - 1), SeekOrigin.Current);
        uint jn = r.ReadUInt32();
        Assert.Equal((uint)g.Junctions.Count, jn);
        r.BaseStream.Seek(6 * jn, SeekOrigin.Current);
        Assert.Equal((uint)g.Edges.Count, r.ReadUInt32());
        var e = g.Edges[0];
        Assert.Equal((uint)e.From, r.ReadUInt32());
        Assert.Equal((uint)e.To, r.ReadUInt32());
        Assert.Equal((byte)e.Flags, r.ReadByte());
        Assert.Equal((byte)e.Cls, r.ReadByte());
        Assert.Equal((byte)(e.SpeedKmh / 5), r.ReadByte());
        Assert.Equal((byte)(e.WidthM * 4), r.ReadByte());
        Assert.Equal(e.Jid, r.ReadUInt32());
        Assert.Equal((byte)e.Points.Count, r.ReadByte());
        Assert.Equal(0, r.ReadInt16()); // the first point is the from-node itself
        Assert.Equal(0, r.ReadInt16());
    }

    [Fact]
    public void Strings_are_cut_on_a_character_boundary()
    {
        string longName = new string('ß', 300); // 600 UTF-8 bytes
        var (g, s) = Sample(b => b.Node(45, 2000, 0, "place", "village", "name", longName));

        var m = RoundTrip(g, s);

        var t = m.Towns.Single(x => x.Name.StartsWith("ß"));
        Assert.Equal(new string('ß', 127), t.Name);
    }

    [Fact]
    public void Speed_is_written_in_5_kmh_steps()
    {
        var (g, s) = Sample();

        var m = RoundTrip(g, s);

        var main = m.Edges.First(e => e.WayId == 70);
        Assert.Equal(45, main.SpeedKmh);
        Assert.Equal(GraphEdge.FlagSpeedTagged, main.Flags & GraphEdge.FlagSpeedTagged);
    }

    [Fact]
    public void A_point_jump_too_long_for_a_short_is_refused()
    {
        var g = new RoadGraph(new[] { new Vec2(0, 0), new Vec2(9000, 0) },
            new[] { new GraphEdge(0, 1, 1, 0, 50, 5, 0, new[] { new Vec2(0, 0), new Vec2(9000, 0) }, 1, null, null) },
            new Dictionary<uint, (int, bool)>(), Array.Empty<IReadOnlyList<Vec2>>(), new BuildReport(1, 0, 0, 0, 0));
        var s = new SearchData(Array.Empty<Town>(), Array.Empty<Address>(), Array.Empty<Place>(), Array.Empty<RoadLabel>());

        Assert.Throws<InvalidDataException>(() => MapFileWriter.Write(new MemoryStream(), OsmBuilder.Frame, g, s, BackgroundData.Empty));
    }

    static List<Vec2> Sq(double x, double z, double side, bool hole = false)
    {
        double h = side / 2;
        var r = new List<Vec2> { new(x - h, z - h), new(x + h, z - h), new(x + h, z + h), new(x - h, z + h) };
        if (hole) r.Reverse();
        return r;
    }

    static byte[] WriteRaw(BackgroundData bg)
    {
        var (g, s) = Sample();
        using var ms = new MemoryStream();
        MapFileWriter.Write(ms, OsmBuilder.Frame, g, s, bg);
        using var z = new ZLibStream(new MemoryStream(ms.ToArray()), CompressionMode.Decompress);
        using var raw = new MemoryStream();
        z.CopyTo(raw);
        return raw.ToArray();
    }

    static MapContents ReadRaw(byte[] raw)
    {
        var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Fastest, leaveOpen: true)) z.Write(raw);
        ms.Position = 0;
        return MapFileReader.Read(ms);
    }

    [Fact]
    public void Background_round_trips()
    {
        var forest = new AreaShape(AreaKind.Forest, Sq(100, 100, 200), new[] { (IReadOnlyList<Vec2>)Sq(100, 100, 50, hole: true) });
        var house = new AreaShape(AreaKind.Building, Sq(-40.25f, 12.5f, 10), Array.Empty<IReadOnlyList<Vec2>>());
        var stream = new Waterway(WaterwayKind.Stream, new List<Vec2> { new(0, 0), new(50, 10), new(120.5, -3.25) });
        var bg = new BackgroundData(new[] { forest, house }, new[] { stream });

        var m = ReadRaw(WriteRaw(bg));

        Assert.Equal(12, m.Version);
        Assert.Equal(new[] { AreaKind.Forest, AreaKind.Building }, m.Areas.Select(a => a.Kind));
        var f = m.Areas[0];
        Assert.Equal(4, f.Outer.Count);
        var hole = Assert.Single(f.Holes);
        Assert.Equal(Sq(100, 100, 50, hole: true), hole);
        Assert.Equal(Sq(100, 100, 200), f.Outer);
        Assert.Empty(m.Areas[1].Holes);
        Assert.Equal(-45.25, m.Areas[1].Outer[0].X, 0.001);
        var w = Assert.Single(m.Waterways);
        Assert.Equal(WaterwayKind.Stream, w.Kind);
        Assert.Equal(stream.Points, w.Points);
    }

    [Fact]
    public void Hole_before_any_outer_and_unknown_kinds_are_skipped()
    {
        // three forests with marker coordinates; their record headers are patched: the first into a hole (0x83), the second into kind 12
        var bg = new BackgroundData(new[]
        {
            new AreaShape(AreaKind.Forest, Sq(1111, 0, 100), Array.Empty<IReadOnlyList<Vec2>>()),
            new AreaShape(AreaKind.Forest, Sq(2222, 0, 100), Array.Empty<IReadOnlyList<Vec2>>()),
            new AreaShape(AreaKind.Forest, Sq(3333, 0, 100), Array.Empty<IReadOnlyList<Vec2>>()),
        }, Array.Empty<Waterway>());
        var raw = WriteRaw(bg);
        int Header(double x)
        {
            var marker = BitConverter.GetBytes((float)(x - 50)).Concat(BitConverter.GetBytes(-50f)).ToArray();
            int at = raw.AsSpan().IndexOf(marker);
            Assert.True(at > 3);
            return at - 3;   // u8 kind, u16 n, then the first point
        }
        raw[Header(1111)] = 0x83;
        raw[Header(2222)] = 12;

        var m = ReadRaw(raw);

        var a = Assert.Single(m.Areas);
        Assert.Equal(AreaKind.Forest, a.Kind);
        Assert.Equal(3283, a.Outer[0].X, 0.01);
        Assert.Empty(a.Holes);
    }

    [Fact]
    public void Version_11_is_refused()
    {
        var raw = WriteRaw(BackgroundData.Empty);
        raw[4] = 11; raw[5] = 0;
        var e = Assert.Throws<InvalidDataException>(() => ReadRaw(raw));
        Assert.Contains("unsupported map version 11", e.Message);
    }
}
