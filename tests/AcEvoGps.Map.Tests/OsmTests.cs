using AcEvoGps.Calibration;
using AcEvoGps.Map.Osm;

namespace AcEvoGps.Map.Tests;

public class OsmTests
{
    static OsmData Tiny()
    {
        using var fs = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "tiny.json"));
        return OverpassReader.Read(fs);
    }

    [Fact]
    public void Reads_nodes_ways_tags_and_timestamp()
    {
        var osm = Tiny();

        Assert.Equal(5, osm.Nodes.Count);
        Assert.Equal(2, osm.Ways.Count);
        Assert.Equal(50.3820, osm.Nodes[3].Lat);
        Assert.Equal("Mühlenweg", osm.Ways[1].Tags["name"]);
        Assert.Equal(new long[] { 1, 2, 3 }, osm.Ways[0].NodeIds);
        Assert.Empty(osm.Nodes[1].Tags);
        Assert.Equal(new DateTimeOffset(2026, 12, 15, 0, 50, 18, TimeSpan.Zero), osm.Timestamp);
    }

    [Fact]
    public void Way_keeps_reference_to_missing_node()
    {
        var osm = Tiny();

        Assert.Contains(999L, osm.Ways[1].NodeIds);
        Assert.False(osm.Nodes.ContainsKey(999));
    }

    [Fact]
    public void Frame_origin_rounds_to_km()
    {
        var f = MapFrame.ForBounds(50.30, 6.85, 50.42, 7.05);
        var centre = Utm32.FromLatLon(50.36, 6.95);

        Assert.Equal(0, f.E0 % 1000);
        Assert.Equal(0, f.N0 % 1000);
        Assert.InRange(Math.Abs(f.E0 - centre.X), 0, 500);
        Assert.InRange(Math.Abs(f.N0 - centre.Y), 0, 500);
    }

    [Fact]
    public void Frame_axes_are_east_and_south()
    {
        var f = MapFrame.ForBounds(50.30, 6.85, 50.42, 7.05);
        var o = Utm32.ToLatLon(new Vec2(f.E0, f.N0));
        var north = Utm32.ToLatLon(new Vec2(f.E0, f.N0 + 100));
        var east = Utm32.ToLatLon(new Vec2(f.E0 + 100, f.N0));

        var p0 = f.ToMap(o.Lat, o.Lon);
        var pn = f.ToMap(north.Lat, north.Lon);
        var pe = f.ToMap(east.Lat, east.Lon);

        Assert.InRange(p0.X, -0.5, 0.5); Assert.InRange(p0.Y, -0.5, 0.5);
        Assert.InRange(pn.Y, -100.5, -99.5); Assert.InRange(pn.X, -0.5, 0.5);
        Assert.InRange(pe.X, 99.5, 100.5); Assert.InRange(pe.Y, -0.5, 0.5);
        Assert.Equal(new Vec2(250, -400), f.FromUtm(new Vec2(f.E0 + 250, f.N0 + 400)));
    }

    [Fact]
    public void Frame_round_trips_lat_lon()
    {
        var f = MapFrame.ForBounds(50.30, 6.85, 50.42, 7.05);

        var (lat, lon) = f.ToLatLon(f.ToMap(50.3462586, 6.9661708));

        Assert.InRange(lat, 50.3462586 - 1e-7, 50.3462586 + 1e-7);
        Assert.InRange(lon, 6.9661708 - 1e-7, 6.9661708 + 1e-7);
    }

    [Fact]
    public void Relations_are_read_with_members_and_roles()
    {
        const string json = """
            {"elements":[
              {"type":"relation","id":42,"members":[
                {"type":"way","ref":5,"role":"outer"},{"type":"way","ref":6,"role":"inner"},{"type":"node","ref":7,"role":""}],
               "tags":{"type":"multipolygon","natural":"wood"}}]}
            """;
        var osm = OverpassReader.Read(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json)));

        var r = Assert.Single(osm.Relations);
        Assert.Equal(42, r.Id);
        Assert.Equal(new[] { new OsmMember("way", 5, "outer"), new OsmMember("way", 6, "inner"), new OsmMember("node", 7, "") }, r.Members);
        Assert.Equal("wood", r.Tags["natural"]);
    }

    [Fact]
    public void Query_fetches_areas_with_whole_geometry()
    {
        string q = OverpassQuery.Build(new[] { 50.30, 6.85, 50.42, 7.05 });

        Assert.DoesNotContain("[bbox:", q);
        const string b = "(50.3,6.85,50.42,7.05)";
        Assert.Contains("way[\"landuse\"]" + b, q);
        Assert.Contains("relation[\"type\"=\"multipolygon\"][\"landuse\"]" + b, q);
        Assert.Contains("way[\"building\"]" + b, q);
        Assert.Contains("way[\"waterway\"]" + b, q);
        Assert.Contains("way[\"highway\"]" + b, q);
        Assert.EndsWith("out body;\n>;\nout skel qt;", q.Replace("\r\n", "\n").TrimEnd());
    }
}
