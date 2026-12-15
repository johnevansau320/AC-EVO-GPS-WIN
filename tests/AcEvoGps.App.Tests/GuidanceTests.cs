using AcEvoGps.Map.Build;
using AcEvoGps.Map.MapFormat;

namespace AcEvoGps.App.Tests;

public class GuidanceTests
{
    /// <summary>The road network and towns of <paramref name="b"/> (it must hold the Nordschleife entry node) as the app's MapData.</summary>
    static MapData MapWithTowns(OsmBuilder b)
    {
        var osm = b.Node(SearchContent.NordschleifeEntryNodeId, 9000, 9000, "name", "Einfahrt Touristenfahrten Nordschleife").Build();
        var area = OsmBuilder.Everywhere();
        var g = GraphBuilder.Build(osm, OsmBuilder.Frame, area, OsmBuilder.NoneBlocked());
        var s = SearchContent.Build(osm, OsmBuilder.Frame, area, g);
        return MapData.FromContents(new MapContents
        {
            Version = 11, Frame = OsmBuilder.Frame, Nodes = g.Nodes, Edges = g.Edges, Junctions = g.Junctions, RacewayLines = g.RacewayLines,
            Towns = s.Towns, Addresses = s.Addresses, Places = s.Places, RoadLabels = s.RoadLabels,
        });
    }

    /// <summary>Plans a route from (x, z) heading <paramref name="bearing"/> to the node nearest (tx, tz) and starts following it.</summary>
    static Navigator Follow(MapData m, float x, float z, float bearing, float tx, float tz)
    {
        var r = new Router(m);
        var snap = r.SnapTo(x, z, bearing)!;
        int dest = Enumerable.Range(0, m.NodeCount).OrderBy(n => M.Hypot(m.NodeX[n] - tx, m.NodeZ[n] - tz)).First();
        var res = r.Route(snap.De, m.ELen[snap.De >> 1] - snap.Along, dest)!;
        var nav = new Navigator(m, r);
        nav.SetRoute(res, m.ELen[snap.De >> 1] - snap.Along);
        return nav;
    }

    const float North = 0f;

    /// <summary>An unnamed road north to a T junction J at the origin with the B 258 (west to east); Adenau lies on the B 258 3 km west.</summary>
    static MapData TJunction() => MapWithTowns(new OsmBuilder()
        .Node(1, 0, -600).Node(2, 0, 0).Node(3, -3000, 0).Node(4, 1000, 0)
        .Node(40, -2600, 100, "place", "town", "name", "Adenau")
        .WayWithId(70, new long[] { 1, 2 }, "highway", "residential")
        .WayWithId(71, new long[] { 3, 2, 4 }, "highway", "primary", "ref", "B 258", "name", "Nürburger Straße"));

    [Fact]
    public void Turn_prompt_names_the_road()
    {
        var m = TJunction();
        // map z is south: 400 m south of J is z = +400
        var nav = Follow(m, 0, 500, North, -3000, 0);

        var st = nav.Update(0, 400, 20f);

        Assert.Equal(Turn.TurnLeft, st.Next!.Turn);
        Assert.Equal("B 258", st.Next.Onto);
        Assert.NotNull(st.Speech);
        Assert.Contains("turn left onto B 258 towards Adenau", st.Speech);
    }

    [Fact]
    public void No_onto_when_the_road_keeps_its_name()
    {
        // the B 258 comes from the south and turns west at J; an unnamed road carries straight on north
        var m = MapWithTowns(new OsmBuilder()
            .Node(1, 0, -600).Node(2, 0, 0).Node(3, -3000, 0).Node(5, 0, 1000)
            .WayWithId(71, new long[] { 1, 2, 3 }, "highway", "primary", "ref", "B 258")
            .WayWithId(72, new long[] { 2, 5 }, "highway", "residential"));
        var nav = Follow(m, 0, 500, North, -3000, 0);

        var st = nav.Update(0, 400, 20f);

        Assert.Equal(Turn.TurnLeft, st.Next!.Turn);
        Assert.Null(st.Next.Onto);
        Assert.Contains("turn left", st.Speech);
        Assert.DoesNotContain(" onto ", st.Speech);
    }

    [Fact]
    public void No_prompt_where_the_road_just_continues()
    {
        // a straight road made of two ways (the name changes at J) and no other road at J: nothing to say there
        var m = MapWithTowns(new OsmBuilder()
            .Node(1, 0, -600).Node(2, 0, 0).Node(3, 0, 1000)
            .WayWithId(71, new long[] { 1, 2 }, "highway", "primary", "name", "Hauptstraße")
            .WayWithId(72, new long[] { 2, 3 }, "highway", "primary", "name", "Bahnhofstraße"));
        var nav = Follow(m, 0, 500, North, 0, -1000);

        Assert.Equal(Turn.Arrive, nav.Maneuvers.First().Turn);
    }

    /// <summary>A counter-clockwise ring (N, W, S, E, 30 m from the centre at (0, 1000)) with a 300 m arm at each of its four nodes.</summary>
    static MapData Roundabout() => MapWithTowns(new OsmBuilder()
        .Node(10, 0, 1030).Node(11, -30, 1000).Node(12, 0, 970).Node(13, 30, 1000)
        .Node(20, 0, 1330).Node(21, -330, 1000).Node(22, 0, 670).Node(23, 330, 1000)
        .WayWithId(80, new long[] { 10, 11, 12, 13, 10 }, "highway", "primary", "junction", "roundabout")
        .WayWithId(81, new long[] { 10, 20 }, "highway", "secondary")
        .WayWithId(82, new long[] { 11, 21 }, "highway", "secondary")
        .WayWithId(83, new long[] { 12, 22 }, "highway", "secondary")
        .WayWithId(84, new long[] { 13, 23 }, "highway", "secondary", "ref", "L 92"));

    [Theory]
    [InlineData(330, 1000, 1, "first")]    // east: turning right
    [InlineData(0, 1330, 2, "second")]     // north: straight on
    [InlineData(-330, 1000, 3, "third")]   // west: turning left
    public void Roundabout_exit_counts_counter_clockwise(float east, float north, int exitNo, string word)
    {
        var m = Roundabout();
        // from the south arm, driving north (map z = -north)
        var nav = Follow(m, 0, -700, North, east, -north);

        var st = nav.Update(0, -720, 15f);

        var mv = nav.Maneuvers.First();
        Assert.Equal(Turn.Roundabout, mv.Turn);
        Assert.Equal(exitNo, mv.ExitNo);
        Assert.Contains($"take the {word} exit", st.Speech);
        Assert.Single(nav.Maneuvers, x => x.Turn != Turn.Arrive);
    }

    [Fact]
    public void Roundabout_prompt_names_the_exit_road()
    {
        var nav = Follow(Roundabout(), 0, -700, North, 330, -1000);

        Assert.Equal("L 92", nav.Maneuvers.First().Onto);
    }

    [Fact]
    public void Quiet_at_parking_speed_on_service_road()
    {
        // a service road (20 km/h) north to a T junction with a residential road
        var m = MapWithTowns(new OsmBuilder()
            .Node(1, 0, -600).Node(2, 0, 0).Node(3, -1000, 0).Node(4, 1000, 0)
            .WayWithId(70, new long[] { 1, 2 }, "highway", "service")
            .WayWithId(71, new long[] { 3, 2, 4 }, "highway", "residential", "name", "Kirchweg"));
        var nav = Follow(m, 0, 500, North, -1000, 0);

        Assert.Null(nav.Update(0, 250, 1.0f).Speech);   // creeping along a car park road: quiet
        Assert.Null(nav.Update(0, 250, 8.0f).Speech);   // moving again at the same spot: that prompt is not replayed
        Assert.NotNull(nav.Update(0, 100, 8.0f).Speech);   // the next stage is spoken
    }

    [Fact]
    public void Speaks_at_low_speed_on_a_normal_road()
    {
        var nav = Follow(TJunction(), 0, 500, North, -3000, 0);

        Assert.NotNull(nav.Update(0, 250, 1.0f).Speech);
    }

    [Fact]
    public void Raceway_detector_holds_beside_a_close_service_road()
    {
        // the real map has service roads 5-10 m beside the circuit for up to 300 m (final review, Important 1)
        var m = MapWithTowns(new OsmBuilder()
            .Node(1, -1000, 0).Node(2, 1000, 0).Node(3, -150, 8).Node(4, 150, 8).Node(5, 150, 400)
            .WayWithId(71, new long[] { 1, 2 }, "highway", "raceway", "name", "Nordschleife")
            .WayWithId(72, new long[] { 3, 4, 5 }, "highway", "service"));
        var det = new RacewayDetector(m, new Router(m));

        for (float x = -140; x <= 140; x += 20)
        {
            Assert.True(det.OnRaceway(x, 0), $"on the circuit at x = {x}");     // the circuit, 8 m from the service road
            Assert.False(det.OnRaceway(x, -8), $"on the service road at x = {x}");
        }
    }

    [Fact]
    public void Off_route_needs_two_seconds_away_from_the_route()
    {
        var nav = Follow(TJunction(), 0, 500, North, -3000, 0);
        nav.Update(0, 500, 15f, 0);

        // 100 m east of the road, read 20 times a second
        for (long t = 50; t <= 1500; t += 50) Assert.False(nav.Update(100, 450, 15f, t).OffRoute, $"off route already at {t} ms");
        Assert.True(nav.Update(100, 450, 15f, 2100).OffRoute);
        Assert.False(nav.Update(0, 450, 15f, 2150).OffRoute);   // back on the road
    }

    [Fact]
    public void Raceway_detector_on_circuit_not_on_parallel_road()
    {
        // a raceway along x from -1000 to 1000 at north 30; a road parallel at north 0; a road crossing both at x = 500
        var m = MapWithTowns(new OsmBuilder()
            .Node(1, -1000, 0).Node(2, 1000, 0).Node(3, -1000, 30).Node(4, 1000, 30).Node(5, 500, -200).Node(6, 500, 300).Node(7, 500, 0)
            .WayWithId(70, new long[] { 1, 7, 2 }, "highway", "secondary")
            .WayWithId(71, new long[] { 3, 4 }, "highway", "raceway", "name", "Nordschleife")
            .WayWithId(72, new long[] { 5, 7, 6 }, "highway", "residential"));
        var det = new RacewayDetector(m, new Router(m));

        Assert.True(det.OnRaceway(0, -30));      // on the raceway line (map z = -north)
        Assert.True(det.OnRaceway(-200, -36));   // 6 m beside it
        Assert.False(det.OnRaceway(0, 0));       // on the parallel road
        Assert.False(det.OnRaceway(500, -30));   // where the road crosses it
        Assert.False(det.OnRaceway(0, -60));     // 30 m off the raceway
    }
}
