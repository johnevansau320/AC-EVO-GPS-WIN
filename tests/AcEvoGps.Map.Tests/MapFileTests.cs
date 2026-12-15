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
        MapFileWriter.Write(ms, OsmBuilder.Frame, g, s);
        ms.Position = 0;
        return MapFileReader.Read(ms);
    }

    [Fact]
    public void Round_trips_a_small_map()
    {
        var (g, s) = Sample();

        var m = RoundTrip(g, s);

        Assert.Equal(11, m.Version);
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
        MapFileWriter.Write(ms, OsmBuilder.Frame, g, s);

        using var z = new ZLibStream(new MemoryStream(ms.ToArray()), CompressionMode.Decompress);
        using var raw = new MemoryStream();
        z.CopyTo(raw);
        var r = new BinaryReader(new MemoryStream(raw.ToArray()));

        Assert.Equal("ETSM", Encoding.ASCII.GetString(r.ReadBytes(4)));
        Assert.Equal(11, r.ReadUInt16());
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

        Assert.Throws<InvalidDataException>(() => MapFileWriter.Write(new MemoryStream(), OsmBuilder.Frame, g, s));
    }
}
