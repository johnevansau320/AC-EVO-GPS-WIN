using AcEvoGps.Map.Build;

namespace AcEvoGps.Map.Tests;

public class GraphBuilderTests
{
    static readonly string[] Res = { "highway", "residential" };

    static RoadGraph Build(OsmBuilder b, NotDrivable? blocked = null) =>
        GraphBuilder.Build(b.Build(), OsmBuilder.Frame, OsmBuilder.Everywhere(), blocked ?? OsmBuilder.NoneBlocked());

    static bool Near(Vec2 a, double x, double z) => Math.Abs(a.X - x) < 0.3 && Math.Abs(a.Y - z) < 0.3;

    [Fact]
    public void Crossing_ways_split_into_four_edges()
    {
        var b = new OsmBuilder().Node(1, 0, 0).Node(2, 100, 0).Node(3, 200, 0).Node(4, 100, 100).Node(5, 100, -100)
            .Way(new long[] { 1, 2, 3 }, Res).Way(new long[] { 4, 2, 5 }, Res);

        var g = Build(b);

        Assert.Equal(4, g.Edges.Count);
        Assert.Equal(5, g.Nodes.Count);
        Assert.All(g.Edges, e => Assert.Equal(2, e.Points.Count));
    }

    [Fact]
    public void T_junction_splits_into_three_edges()
    {
        var b = new OsmBuilder().Node(1, 0, 0).Node(2, 100, 0).Node(3, 200, 0).Node(4, 100, 100)
            .Way(new long[] { 1, 2, 3 }, Res).Way(new long[] { 2, 4 }, Res);

        Assert.Equal(3, Build(b).Edges.Count);
    }

    [Fact]
    public void Backward_oneway_is_reversed_and_one_way()
    {
        var b = new OsmBuilder().Node(1, 0, 0).Node(2, 100, 0)
            .Way(new long[] { 1, 2 }, "highway", "residential", "oneway", "-1");

        var e = Assert.Single(Build(b).Edges);
        var g = Build(b);

        Assert.True(Near(g.Nodes[e.From], 100, 0));
        Assert.True(Near(g.Nodes[e.To], 0, 0));
        Assert.True(Near(e.Points[0], 100, 0));
        Assert.Equal(0, e.Flags & 1);
    }

    [Fact]
    public void Two_way_sets_bit0_and_grade_bits()
    {
        var b = new OsmBuilder().Node(1, 0, 0).Node(2, 100, 0)
            .WayWithId(42, new long[] { 1, 2 }, "highway", "secondary", "name", "Hauptstraße", "ref", "B 257");

        var e = Assert.Single(Build(b).Edges);

        Assert.Equal(1 | (1 << 1), e.Flags);
        Assert.Equal(1, e.Cls);
        Assert.Equal(80, e.SpeedKmh);
        Assert.Equal(7f, e.WidthM);
        Assert.Equal(0u, e.Jid);
        Assert.Equal(42, e.WayId);
        Assert.Equal("Hauptstraße", e.Name);
        Assert.Equal("B 257", e.Ref);
    }

    [Fact]
    public void Tagged_maxspeed_sets_bit5()
    {
        var b = new OsmBuilder().Node(1, 0, 0).Node(2, 100, 0).Way(new long[] { 1, 2 }, "highway", "residential", "maxspeed", "30");

        var e = Assert.Single(Build(b).Edges);

        Assert.Equal(32, e.Flags & 32);
        Assert.Equal(30, e.SpeedKmh);
    }

    [Fact]
    public void Closed_roundabout_way_gives_ring_edges_and_one_jid()
    {
        var b = new OsmBuilder()
            .Node(10, 0, 20).Node(11, 20, 0).Node(12, 0, -20).Node(13, -20, 0)
            .Node(20, 0, 120).Node(21, 120, 0).Node(22, 0, -120).Node(23, -120, 0)
            .Way(new long[] { 10, 11, 12, 13, 10 }, "highway", "primary", "junction", "roundabout")
            .Way(new long[] { 20, 10 }, Res).Way(new long[] { 21, 11 }, Res).Way(new long[] { 22, 12 }, Res).Way(new long[] { 23, 13 }, Res);

        var g = Build(b);

        var ring = g.Edges.Where(e => e.Jid != 0).ToList();
        Assert.Equal(4, ring.Count);
        Assert.Single(ring.Select(e => e.Jid).Distinct());
        Assert.All(ring, e => Assert.Equal(0, e.Flags & 1));
        Assert.Equal((4, true), g.Junctions[ring[0].Jid]);
        Assert.DoesNotContain(g.Edges, e => e.From == e.To);
        Assert.Equal(8, g.Edges.Count);
    }

    [Fact]
    public void Closed_way_without_junctions_is_split_at_midpoint()
    {
        var b = new OsmBuilder().Node(1, 0, 0).Node(2, 100, 0).Node(3, 100, 100).Node(4, 0, 100).Node(5, -100, 0)
            .Way(new long[] { 1, 2, 3, 4, 1 }, Res).Way(new long[] { 5, 1 }, Res);

        var g = Build(b);

        Assert.DoesNotContain(g.Edges, e => e.From == e.To);
        Assert.Equal(3, g.Edges.Count); // the spur, and the loop in two halves
    }

    [Fact]
    public void Long_way_is_split_at_255_points()
    {
        var b = new OsmBuilder();
        var ids = new long[600];
        for (int i = 0; i < 600; i++) { b.Node(i + 1, i * 2.0, 0); ids[i] = i + 1; }
        b.Way(ids, Res);

        var g = Build(b);

        Assert.All(g.Edges, e => Assert.InRange(e.Points.Count, 2, 255));
        Assert.Equal(600 + g.Edges.Count - 1, g.Edges.Sum(e => e.Points.Count));
    }

    [Fact]
    public void Way_partly_outside_bbox_is_split_at_missing_nodes()
    {
        var b = new OsmBuilder().Node(1, 0, 0).Node(2, 100, 0).Node(3, 200, 0).Node(4, 300, 0).Node(5, 150, 50)
            .Way(new long[] { 1, 2, 999, 3, 4 }, Res)   // 999 is not in the extract
            .Way(new long[] { 2, 5, 3 }, Res);

        var g = Build(b);

        Assert.Equal(3, g.Edges.Count);
        Assert.DoesNotContain(g.Edges, e => e.Points.Count == 2 && Near(e.Points[0], 100, 0) && Near(e.Points[1], 200, 0));
    }

    [Fact]
    public void Blocked_way_is_removed()
    {
        var b = new OsmBuilder().Node(1, 0, 0).Node(2, 100, 0).Node(3, 200, 0).Node(4, 100, 100)
            .Way(new long[] { 1, 2, 3 }, Res).WayWithId(77, new long[] { 2, 4 }, Res);
        var blocked = new NotDrivable(new[] { new NotDrivable.Entry(77, 0, 0, "gate") });

        var g = Build(b, blocked);

        Assert.Single(g.Edges);
        Assert.Equal(3, g.Edges[0].Points.Count);
        Assert.Equal(1, g.Report.WaysBlocked);
    }

    [Fact]
    public void Only_largest_connected_component_is_kept()
    {
        var b = new OsmBuilder().Node(1, 0, 0).Node(2, 100, 0).Node(3, 200, 0).Node(4, 100, 100).Node(5, 100, -100)
            .Node(30, 1000, 1000).Node(31, 1100, 1000)
            .Way(new long[] { 1, 2, 3 }, Res).Way(new long[] { 4, 2, 5 }, Res).Way(new long[] { 30, 31 }, Res);

        var g = Build(b);

        Assert.Equal(4, g.Edges.Count);
        Assert.Equal(1, g.Report.EdgesDroppedDisconnected);
        Assert.Equal(5, g.Nodes.Count);
        Assert.All(g.Edges, e => { Assert.InRange(e.From, 0, g.Nodes.Count - 1); Assert.InRange(e.To, 0, g.Nodes.Count - 1); });
    }

    [Fact]
    public void Raceway_is_drawn_not_routed()
    {
        var b = new OsmBuilder().Node(1, 0, 0).Node(2, 100, 0).Node(3, 200, 0).Node(6, 100, 100).Node(7, 200, 200)
            .Way(new long[] { 1, 2, 3 }, Res).Way(new long[] { 2, 6, 7 }, "highway", "raceway", "name", "Nürburgring Nordschleife");

        var g = Build(b);

        var e = Assert.Single(g.Edges);
        Assert.Equal(3, e.Points.Count);
        var line = Assert.Single(g.RacewayLines);
        Assert.Equal(3, line.Count);
        Assert.Equal(1, g.Report.RacewayWays);
    }

    [Fact]
    public void Very_short_link_between_two_roads_is_kept()
    {
        var b = new OsmBuilder().Node(1, 0, 0).Node(2, 100, 0).Node(3, 100.1, 0).Node(4, 200, 0)
            .Way(new long[] { 1, 2 }, Res).Way(new long[] { 2, 3 }, Res).Way(new long[] { 3, 4 }, Res);

        var g = Build(b);

        Assert.Equal(3, g.Edges.Count);
        Assert.Equal(0, g.Report.EdgesDroppedDisconnected);
        Assert.All(g.Edges, e => Assert.True(e.Points.Count >= 2));
    }
}
