using AcEvoGps.Map.Build;
using AcEvoGps.Map.MapFormat;

namespace AcEvoGps.App.Tests;

public class RoutingTests
{
    /// <summary>The road network of <paramref name="b"/> as the app's MapData (no file in between).</summary>
    internal static MapData MapOf(OsmBuilder b)
    {
        var osm = b.Build();
        var g = GraphBuilder.Build(osm, OsmBuilder.Frame, OsmBuilder.Everywhere(), OsmBuilder.NoneBlocked());
        return MapData.FromContents(new MapContents
        {
            Version = 11, Frame = OsmBuilder.Frame, Nodes = g.Nodes, Edges = g.Edges, Junctions = g.Junctions, RacewayLines = g.RacewayLines,
        });
    }

    const float East = MathF.PI / 2;

    /// <summary>From 50 m before node 1 (driving east) to the node nearest (x, z); null when there is no route.</summary>
    static RouteResult? RouteTo(Router r, float x, float z)
    {
        var snap = r.SnapTo(-150, 0, East)!;
        // the node at (x, z) itself: NearestMainNode would steer away from a blocked road's node
        int dest = Enumerable.Range(0, r.Map.NodeCount).First(n => MathF.Abs(r.Map.NodeX[n] - x) < 1 && MathF.Abs(r.Map.NodeZ[n] - z) < 1);
        return r.Route(snap.De, r.Map.ELen[snap.De >> 1] - snap.Along, dest);
    }

    static IEnumerable<long> WaysOf(Router r, RouteResult res) => res.Edges.Select(de => r.Map.EWayId[de >> 1]).Distinct();

    /// <summary>
    /// An approach road (way 60) to node 1, then node 1 to node 2 (1 km east) either straight on a primary (way 61, 70 km/h) or on a
    /// slightly longer residential road through node 3 (way 62), then a single bridge (way 63) from node 2 to node 4.
    /// </summary>
    static OsmBuilder Network() => new OsmBuilder()
        .Node(0, -200, 0).Node(1, 0, 0).Node(2, 1000, 0).Node(3, 500, 150).Node(4, 1500, 0)
        .WayWithId(60, new long[] { 0, 1 }, "highway", "residential")
        .WayWithId(61, new long[] { 1, 2 }, "highway", "primary", "maxspeed", "70")
        .WayWithId(62, new long[] { 1, 3, 2 }, "highway", "residential")
        .WayWithId(63, new long[] { 2, 4 }, "highway", "residential", "bridge", "yes");

    [Fact]
    public void Scenic_prefers_minor_roads()
    {
        var m = MapOf(Network());

        var fast = RouteTo(new Router(m) { Mode = RouteMode.Fastest }, 1000, 0)!;
        var scenic = RouteTo(new Router(m) { Mode = RouteMode.Scenic }, 1000, 0)!;

        Assert.Contains(61L, WaysOf(new Router(m), fast));
        Assert.DoesNotContain(62L, WaysOf(new Router(m), fast));
        Assert.Contains(62L, WaysOf(new Router(m), scenic));
        Assert.DoesNotContain(61L, WaysOf(new Router(m), scenic));
    }

    [Fact]
    public void Route_modes_are_fastest_and_scenic()
    {
        Assert.Equal(new[] { "FASTEST", "SCENIC" }, RouteMode.All.Select(x => x.Key));
        Assert.Equal(RouteMode.Fastest, RouteMode.ByKey("HEAVY"));
        Assert.Equal(RouteMode.Fastest, RouteMode.ByKey(null));
        Assert.Equal(RouteMode.Scenic, RouteMode.ByKey("SCENIC"));
        Assert.Equal(new[] { 0.8f, 0.8f, 1.6f, 2.8f }, RouteMode.Scenic.Factors);
        Assert.Equal("Scenic", RouteMode.Scenic.Label);
    }

    [Fact]
    public void Blocked_way_is_never_routed()
    {
        var r = new Router(MapOf(Network())) { Mode = RouteMode.Fastest };

        r.SetBlockedWays(new long[] { 61 });
        var around = RouteTo(r, 1000, 0)!;
        Assert.Contains(62L, WaysOf(r, around));
        Assert.DoesNotContain(61L, WaysOf(r, around));

        r.SetBlockedWays(new long[] { 63 });
        Assert.Null(RouteTo(r, 1500, 0));

        r.SetAvoid(Array.Empty<(float, float)>());   // clearing avoided points keeps the blocked ways
        Assert.Null(RouteTo(r, 1500, 0));

        r.SetBlockedWays(Array.Empty<long>());
        Assert.NotNull(RouteTo(r, 1500, 0));
    }

    [Fact]
    public void Speed_limit_only_where_tagged()
    {
        var r = new Router(MapOf(Network()));

        Assert.Equal(70, r.SpeedLimitAt(300, 2, East));   // on the primary (maxspeed 70)
        Assert.Equal(0, r.SpeedLimitAt(1250, 2, East));   // the bridge has no maxspeed tag
        Assert.Equal(0, r.SpeedLimitAt(300, 40, East));   // 40 m away from any road
    }

    [Fact]
    public void User_list_round_trips_and_ignores_duplicates()
    {
        string dir = MapDataTests.TempDir(); Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "not-drivable.user.json");
        var list = new UserNotDrivable(path);
        Assert.Empty(list.Entries);

        list.Add(100, 50.33, 6.94, "gate");
        list.Add(100, 50.33, 6.94, "gate again");
        list.Add(101, 50.34, 6.95, "");

        var again = new UserNotDrivable(path);
        Assert.Equal(new long[] { 100, 101 }, again.Entries.Select(e => e.WayId));
        Assert.Equal("gate", again.Entries[0].Note);
        Assert.Equal(new HashSet<long> { 100, 101 }, again.WayIds);
        Assert.True(again.Remove(100));
        Assert.False(again.Remove(999));
        Assert.Equal(new long[] { 101 }, new UserNotDrivable(path).Entries.Select(e => e.WayId));

        string export = Path.Combine(dir, "export.json");
        again.Export(export);
        Assert.Equal(101, Assert.Single(NotDrivable.Load(export).Entries).WayId);

        File.WriteAllText(path, "not json");
        Assert.Empty(new UserNotDrivable(path).Entries);   // a damaged file reads as empty, it does not crash the app
    }
}
