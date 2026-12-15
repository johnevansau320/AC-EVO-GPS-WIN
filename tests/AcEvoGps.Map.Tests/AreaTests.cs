using AcEvoGps.Map.Build;
using AcEvoGps.Map.Osm;

namespace AcEvoGps.Map.Tests;

public class AreaTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "acevo-area-" + Guid.NewGuid().ToString("N"));
    public AreaTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, true);

    static readonly Dictionary<string, string> NoTags = new();

    // L-shape: the square 50.0..50.2 x 7.0..7.2 without its north-east quarter
    static PlayableArea LShape() => PlayableArea.FromPolygon(new[]
    {
        (50.0, 7.0), (50.0, 7.2), (50.1, 7.2), (50.1, 7.1), (50.2, 7.1), (50.2, 7.0),
    });

    [Fact]
    public void Contains_point_in_polygon()
    {
        var a = LShape();

        Assert.True(a.Contains(50.05, 7.05));
        Assert.True(a.Contains(50.05, 7.15));
        Assert.True(a.Contains(50.15, 7.05));
        Assert.False(a.Contains(50.15, 7.15)); // the missing notch
        Assert.False(a.Contains(49.9, 7.05));
    }

    [Fact]
    public void Clip_splits_way_into_inside_runs()
    {
        var a = LShape();
        var pos = new Dictionary<long, (double, double)>
        {
            [1] = (50.05, 7.05), [2] = (49.9, 7.05), [3] = (50.05, 7.06), [4] = (50.05, 7.07), [5] = (50.15, 7.15), [6] = (50.05, 7.08),
        };

        var runs = a.Clip(new long[] { 1, 2, 3, 4, 5, 6 }, id => pos.TryGetValue(id, out var p) ? p : null);

        Assert.Single(runs);
        Assert.Equal(new long[] { 3, 4 }, runs[0]);
    }

    [Fact]
    public void Clip_treats_missing_nodes_as_gaps()
    {
        var a = LShape();
        var pos = new Dictionary<long, (double, double)> { [1] = (50.05, 7.05), [2] = (50.05, 7.06), [4] = (50.05, 7.07), [5] = (50.05, 7.08) };

        var runs = a.Clip(new long[] { 1, 2, 3, 4, 5 }, id => pos.TryGetValue(id, out var p) ? p : null);

        Assert.Equal(2, runs.Count);
        Assert.Equal(new long[] { 1, 2 }, runs[0]);
        Assert.Equal(new long[] { 4, 5 }, runs[1]);
    }

    [Fact]
    public void Load_reads_provisional_flag_and_polygon()
    {
        string p = Path.Combine(_dir, "area.json");
        File.WriteAllText(p, """{ "provisional": true, "note": "x", "polygon": [[50.0, 7.0], [50.0, 7.2], [50.2, 7.2], [50.2, 7.0]] }""");

        var a = PlayableArea.Load(p);

        Assert.True(a.Provisional);
        Assert.True(a.Contains(50.1, 7.1));
    }

    // a straight east-west way along lat 50.1 from lon 7.0 to 7.002 (about 143 m)
    static OsmData Extract(long wayId) => new(
        new Dictionary<long, OsmNode> { [1] = new(1, 50.1, 7.0, NoTags), [2] = new(2, 50.1, 7.002, NoTags) },
        new[] { new OsmWay(wayId, new long[] { 1, 2 }, new Dictionary<string, string> { ["highway"] = "residential" }) },
        null);

    NotDrivable Blocked(string json)
    {
        string p = Path.Combine(_dir, "nd.json");
        File.WriteAllText(p, json);
        return NotDrivable.Load(p);
    }

    [Fact]
    public void NotDrivable_matches_by_id()
    {
        var osm = Extract(500);
        var nd = Blocked("""[ { "wayId": 500, "lat": 0, "lon": 0, "note": "gate" } ]""");

        Assert.True(nd.IsBlocked(osm.Ways[0], osm));
    }

    [Fact]
    public void NotDrivable_falls_back_to_position_when_id_is_gone()
    {
        var osm = Extract(777); // renumbered by an OSM edit; the list still says 500
        var near = Blocked("""[ { "wayId": 500, "lat": 50.10005, "lon": 7.001, "note": "gate" } ]"""); // ~5.6 m north of the line
        var far = Blocked("""[ { "wayId": 500, "lat": 50.1003, "lon": 7.001, "note": "gate" } ]""");  // ~33 m north

        Assert.True(near.IsBlocked(osm.Ways[0], osm));
        Assert.False(far.IsBlocked(osm.Ways[0], osm));
    }

    [Fact]
    public void NotDrivable_ignores_position_when_id_still_exists()
    {
        var osm = new OsmData(
            new Dictionary<long, OsmNode> { [1] = new(1, 50.1, 7.0, NoTags), [2] = new(2, 50.1, 7.002, NoTags) },
            new[] { new OsmWay(777, new long[] { 1, 2 }, NoTags), new OsmWay(500, new long[] { 2, 1 }, NoTags) },
            null);
        var nd = Blocked("""[ { "wayId": 500, "lat": 50.10005, "lon": 7.001, "note": "gate" } ]""");

        Assert.False(nd.IsBlocked(osm.Ways[0], osm)); // 777 is near the point, but way 500 still exists and is the blocked one
        Assert.True(nd.IsBlocked(osm.Ways[1], osm));
    }

    [Fact]
    public void NotDrivable_fallback_blocks_only_the_nearest_road()
    {
        // a crossing: the east-west way 777 (renumbered from 500) and a north-south way 888 meeting at node 3
        var osm = new OsmData(
            new Dictionary<long, OsmNode>
            {
                [1] = new(1, 50.1, 7.0, NoTags), [3] = new(3, 50.1, 7.001, NoTags), [2] = new(2, 50.1, 7.002, NoTags),
                [4] = new(4, 50.0995, 7.001, NoTags), [5] = new(5, 50.1005, 7.001, NoTags),
            },
            new[]
            {
                new OsmWay(777, new long[] { 1, 3, 2 }, new Dictionary<string, string> { ["highway"] = "residential" }),
                new OsmWay(888, new long[] { 4, 3, 5 }, new Dictionary<string, string> { ["highway"] = "residential" }),
            },
            null);
        var nd = Blocked("""[ { "wayId": 500, "lat": 50.10003, "lon": 7.0011, "note": "gate" } ]"""); // 3 m off 777, 7 m from 888

        Assert.True(nd.IsBlocked(osm.Ways[0], osm));
        Assert.False(nd.IsBlocked(osm.Ways[1], osm));
    }
}
