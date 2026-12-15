using System.IO.Compression;
using AcEvoGps.Map.Build;
using AcEvoGps.Map.MapFormat;

namespace AcEvoGps.App.Tests;

public class MapDataTests
{
    /// <summary>
    /// A crossing (nodes 1-2-3 "B 257" with maxspeed 30, 4-2-5 "Mühlenweg"), a roundabout reached from node 3, a town, an address,
    /// a fuel station, a raceway and the Nordschleife entry, written by the map library to a file.
    /// </summary>
    internal static string WriteSampleMap(string dir)
    {
        var osm = new OsmBuilder()
            .Node(SearchContent.NordschleifeEntryNodeId, 500, 500, "name", "Einfahrt Touristenfahrten Nordschleife")
            .Node(1, 0, 0).Node(2, 100, 0).Node(3, 200, 0).Node(4, 100, 100).Node(5, 100, -100)
            .Node(10, 300, 20).Node(11, 320, 0).Node(12, 300, -20).Node(13, 280, 0)
            .Node(40, 1000, 0, "place", "town", "name", "Adenau")
            .Node(41, 50, 50, "addr:street", "Hauptstraße", "addr:housenumber", "12", "addr:postcode", "53518")
            .Node(42, 60, 60, "amenity", "fuel", "brand", "Aral")
            .Node(43, 100, 300).Node(44, 200, 400)
            .WayWithId(70, new long[] { 1, 2, 3 }, "highway", "secondary", "name", "Hauptstraße", "ref", "B 257", "maxspeed", "30")
            .WayWithId(71, new long[] { 4, 2, 5 }, "highway", "residential", "name", "Mühlenweg")
            .WayWithId(72, new long[] { 3, 13 }, "highway", "residential")
            .WayWithId(73, new long[] { 10, 11, 12, 13, 10 }, "highway", "primary", "junction", "roundabout")
            .WayWithId(74, new long[] { 43, 44 }, "highway", "raceway")
            .Build();
        var area = OsmBuilder.Everywhere();
        var g = GraphBuilder.Build(osm, OsmBuilder.Frame, area, OsmBuilder.NoneBlocked());
        var s = SearchContent.Build(osm, OsmBuilder.Frame, area, g);
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "acevomap.bin");
        using (var fs = File.Create(path)) MapFileWriter.Write(fs, OsmBuilder.Frame, g, s);
        return path;
    }

    internal static string TempDir() => Path.Combine(Path.GetTempPath(), "acevo-app-tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void Loads_an_acevomap_written_by_the_map_library()
    {
        string path = WriteSampleMap(TempDir());

        var m = MapData.Load(path);

        Assert.Equal(OsmBuilder.Frame, m.Frame);
        MapContents c;
        using (var fs = File.OpenRead(path)) c = MapFileReader.Read(fs);
        Assert.Equal(c.Edges.Count, m.EdgeCount);
        Assert.Equal(m.EdgeCount, m.EFrom.Length);
        Assert.Equal("Adenau", m.Cities[0].Name);

        int b257 = Enumerable.Range(0, m.EdgeCount).First(e => m.ERef[e] == "B 257");
        Assert.Equal("B 257", m.RoadText(b257));
        Assert.Equal("Hauptstraße", m.EName[b257]);
        Assert.Equal(70, m.EWayId[b257]);
        Assert.True(m.IsSpeedTagged(b257));
        Assert.Equal(30, m.ESpeed[b257]);
        int muehlen = Enumerable.Range(0, m.EdgeCount).First(e => m.EName[e] == "Mühlenweg");
        Assert.Null(m.ERef[muehlen]);
        Assert.Equal("Mühlenweg", m.RoadText(muehlen));
        Assert.False(m.IsSpeedTagged(muehlen));

        Assert.Single(m.Roundabouts);
        Assert.Equal(Poi.Fuel, Assert.Single(m.Pois).Type);
        Assert.Equal("Einfahrt Touristenfahrten Nordschleife", m.Nordschleife!.Name);
        Assert.Single(m.RacewayX);
        Assert.Equal(m.RacewayX[0].Length, m.RacewayZ[0].Length);
        Assert.Equal(("Hauptstraße", "12"), (Assert.Single(m.Addresses).Street, m.Addresses[0].HouseNumber));
        Assert.Contains(m.Places, p => p.Kind == PlaceKind.Fuel);

        for (int e = 0; e < m.EdgeCount; e++)
        {
            float len = 0;
            for (int i = 1; i < m.DeCount(e * 2); i++)
                len += MathF.Sqrt(MathF.Pow(m.DeX(e * 2, i) - m.DeX(e * 2, i - 1), 2) + MathF.Pow(m.DeZ(e * 2, i) - m.DeZ(e * 2, i - 1), 2));
            Assert.InRange(m.ELen[e], len - 0.5f, len + 0.5f);
        }

        // node 2 (100 m east of the origin) is the crossing: the grid query around it finds its 4 edges
        int crossing = Enumerable.Range(0, m.NodeCount).First(n => MathF.Abs(m.NodeX[n] - 100) < 0.5f && MathF.Abs(m.NodeZ[n]) < 0.5f);
        var atCrossing = Enumerable.Range(0, m.EdgeCount).Where(e => m.EFrom[e] == crossing || m.ETo[e] == crossing).ToList();
        Assert.Equal(4, atCrossing.Count);
        var found = new HashSet<int>();
        m.QueryEdges(100, 0, 20, e => found.Add(e));
        Assert.Subset(found, atCrossing.ToHashSet());
    }

    [Fact]
    public void Rejects_an_ats_map_file()
    {
        string dir = TempDir(); Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "etsmap.bin");
        var raw = new byte[64];
        "ETSM"u8.CopyTo(raw); raw[4] = 10;
        using (var fs = File.Create(path))
        using (var z = new ZLibStream(fs, CompressionLevel.Fastest)) z.Write(raw);

        Assert.Throws<InvalidDataException>(() => MapData.Load(path));
    }
}
