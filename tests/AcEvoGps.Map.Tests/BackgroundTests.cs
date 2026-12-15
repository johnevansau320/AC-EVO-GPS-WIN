using AcEvoGps.Map.Build;

namespace AcEvoGps.Map.Tests;

public class BackgroundTests
{
    static readonly double[] Box = { 50.30, 6.85, 50.42, 7.05 };

    static Dictionary<string, string> T(params string[] kv)
    {
        var d = new Dictionary<string, string>();
        for (int i = 0; i < kv.Length; i += 2) d[kv[i]] = kv[i + 1];
        return d;
    }

    /// <summary>Adds the four corners of a square (east/north metres) as nodes id..id+3, listed counter-clockwise on the map.</summary>
    static long[] Square(OsmBuilder b, long id, double e, double n, double side, bool reverse = false)
    {
        double h = side / 2;
        b.Node(id, e - h, n - h).Node(id + 1, e + h, n - h).Node(id + 2, e + h, n + h).Node(id + 3, e - h, n + h);
        var ring = new[] { id, id + 1, id + 2, id + 3, id };
        if (reverse) Array.Reverse(ring);
        return ring;
    }

    static BackgroundData Build(OsmBuilder b) => BackgroundBuilder.Build(b.Build(), OsmBuilder.Frame, Box);

    [Theory]
    [InlineData(AreaKind.Farmland, "landuse", "farmland")]
    [InlineData(AreaKind.Farmland, "landuse", "farmyard")]
    [InlineData(AreaKind.Farmland, "landuse", "orchard")]
    [InlineData(AreaKind.Farmland, "landuse", "vineyard")]
    [InlineData(AreaKind.Farmland, "landuse", "allotments")]
    [InlineData(AreaKind.Farmland, "landuse", "plant_nursery")]
    [InlineData(AreaKind.Grass, "landuse", "meadow")]
    [InlineData(AreaKind.Grass, "landuse", "grass")]
    [InlineData(AreaKind.Grass, "landuse", "village_green")]
    [InlineData(AreaKind.Grass, "landuse", "recreation_ground")]
    [InlineData(AreaKind.Grass, "landuse", "cemetery")]
    [InlineData(AreaKind.Grass, "leisure", "park")]
    [InlineData(AreaKind.Grass, "leisure", "pitch")]
    [InlineData(AreaKind.Grass, "leisure", "golf_course")]
    [InlineData(AreaKind.Grass, "leisure", "garden")]
    [InlineData(AreaKind.Grass, "natural", "grassland")]
    [InlineData(AreaKind.Grass, "natural", "heath")]
    [InlineData(AreaKind.Grass, "natural", "scrub")]
    [InlineData(AreaKind.Forest, "landuse", "forest")]
    [InlineData(AreaKind.Forest, "natural", "wood")]
    [InlineData(AreaKind.Residential, "landuse", "residential")]
    [InlineData(AreaKind.Commercial, "landuse", "commercial")]
    [InlineData(AreaKind.Commercial, "landuse", "retail")]
    [InlineData(AreaKind.Industrial, "landuse", "industrial")]
    [InlineData(AreaKind.Industrial, "landuse", "railway")]
    [InlineData(AreaKind.Industrial, "landuse", "quarry")]
    [InlineData(AreaKind.Industrial, "landuse", "construction")]
    [InlineData(AreaKind.Industrial, "landuse", "garages")]
    [InlineData(AreaKind.Parking, "amenity", "parking")]
    [InlineData(AreaKind.Water, "natural", "water")]
    [InlineData(AreaKind.Water, "landuse", "reservoir")]
    [InlineData(AreaKind.Water, "landuse", "basin")]
    [InlineData(AreaKind.Water, "waterway", "riverbank")]
    [InlineData(AreaKind.Building, "building", "yes")]
    [InlineData(AreaKind.Building, "building", "house")]
    public void Tags_are_classified_by_the_table(AreaKind kind, string key, string value)
    {
        Assert.Equal(kind, BackgroundBuilder.Classify(T(key, value)));
    }

    [Fact]
    public void Classification_precedence_and_non_areas()
    {
        Assert.Null(BackgroundBuilder.Classify(T("building", "no")));
        Assert.Equal(AreaKind.Building, BackgroundBuilder.Classify(T("building", "yes", "landuse", "residential")));
        Assert.Equal(AreaKind.Water, BackgroundBuilder.Classify(T("natural", "water", "landuse", "meadow")));
        Assert.Equal(AreaKind.Parking, BackgroundBuilder.Classify(T("amenity", "parking", "landuse", "retail")));
        Assert.Equal(AreaKind.Residential, BackgroundBuilder.Classify(T("landuse", "residential", "natural", "wood")));
        Assert.Null(BackgroundBuilder.Classify(T("highway", "residential")));
        Assert.Null(BackgroundBuilder.Classify(T("landuse", "military")));
    }

    [Fact]
    public void Closed_way_becomes_an_area_with_positive_winding()
    {
        foreach (bool reverse in new[] { false, true })
        {
            var b = new OsmBuilder();
            b.Way(Square(b, 1, 0, 0, 100, reverse), "landuse", "forest");
            var a = Assert.Single(Build(b).Areas);
            Assert.Equal(AreaKind.Forest, a.Kind);
            Assert.True(BackgroundBuilder.SignedArea(a.Outer) > 0);
            Assert.Equal(10_000, BackgroundBuilder.SignedArea(a.Outer), 1.0);
            Assert.Equal(4, a.Outer.Count);   // open ring: the first point is not repeated
            Assert.Empty(a.Holes);
        }
    }

    [Fact]
    public void Open_way_is_not_an_area()
    {
        var b = new OsmBuilder();
        var ring = Square(b, 1, 0, 0, 100);
        b.Way(ring[..4], "landuse", "forest");
        Assert.Empty(Build(b).Areas);
    }

    [Fact]
    public void Multipolygon_keeps_its_hole_wound_the_other_way()
    {
        var b = new OsmBuilder();
        // outer 1 km square in two halves: way 10 = SW, SE, NE; way 11 = SW, NW, NE (listed first, and reversed relative to the ring)
        b.Node(1, -500, -500).Node(2, 500, -500).Node(3, 500, 500).Node(4, -500, 500);
        b.WayWithId(10, new long[] { 1, 2, 3 });
        b.WayWithId(11, new long[] { 1, 4, 3 });
        b.WayWithId(12, Square(b, 20, 0, 0, 200));
        b.Relation(100, new[] { ("way", 11L, "outer"), ("way", 10L, "outer"), ("way", 12L, "inner") }, "type", "multipolygon", "natural", "wood");

        var a = Assert.Single(Build(b).Areas);
        Assert.Equal(AreaKind.Forest, a.Kind);
        var hole = Assert.Single(a.Holes);
        Assert.True(BackgroundBuilder.SignedArea(a.Outer) > 0);
        Assert.True(BackgroundBuilder.SignedArea(hole) < 0);
        Assert.Equal(1_000_000, BackgroundBuilder.SignedArea(a.Outer), 1.0);
        Assert.Equal(-40_000, BackgroundBuilder.SignedArea(hole), 1.0);
    }

    [Fact]
    public void Hole_goes_to_the_outer_ring_around_it()
    {
        var b = new OsmBuilder();
        b.WayWithId(10, Square(b, 1, -1000, 0, 400));
        b.WayWithId(11, Square(b, 10, 1000, 0, 400));
        b.WayWithId(12, Square(b, 20, 1000, 0, 100));
        b.Relation(100, new[] { ("way", 10L, "outer"), ("way", 11L, "outer"), ("way", 12L, "inner") }, "type", "multipolygon", "landuse", "meadow");

        var areas = Build(b).Areas;
        Assert.Equal(2, areas.Count);
        var west = areas.Single(a => a.Outer.Average(p => p.X) < 0);
        var east = areas.Single(a => a.Outer.Average(p => p.X) > 0);
        Assert.Empty(west.Holes);
        Assert.Single(east.Holes);
    }

    [Fact]
    public void Hole_that_touches_its_outer_ring_is_kept()
    {
        // OSM inner rings often share a node with the outer ring; here the shared node (on the east edge) is the hole's first point
        var b = new OsmBuilder();
        b.Node(1, -200, -200).Node(2, 200, -200).Node(3, 200, 0).Node(4, 200, 200).Node(5, -200, 200);
        b.WayWithId(10, new long[] { 1, 2, 3, 4, 5, 1 });
        b.Node(6, 50, -60).Node(7, 50, 60);
        b.WayWithId(11, new long[] { 3, 6, 7, 3 });
        b.Relation(100, new[] { ("way", 10L, "outer"), ("way", 11L, "inner") }, "type", "multipolygon", "natural", "wood");

        var a = Assert.Single(Build(b).Areas);
        Assert.Single(a.Holes);
    }

    [Fact]
    public void Hole_outside_every_outer_ring_is_dropped()
    {
        var b = new OsmBuilder();
        b.WayWithId(10, Square(b, 1, 0, 0, 400));
        b.WayWithId(11, Square(b, 10, 3000, 0, 100));
        b.Relation(100, new[] { ("way", 10L, "outer"), ("way", 11L, "inner") }, "type", "multipolygon", "landuse", "forest");

        var a = Assert.Single(Build(b).Areas);
        Assert.Empty(a.Holes);
    }

    [Fact]
    public void Chain_that_never_closes_is_dropped()
    {
        var b = new OsmBuilder();
        b.WayWithId(10, Square(b, 1, 0, 0, 400));
        b.Node(50, 2000, 0).Node(51, 2400, 0).Node(52, 2400, 400);
        b.WayWithId(11, new long[] { 50, 51, 52 });
        b.Relation(100, new[] { ("way", 10L, "outer"), ("way", 11L, "outer") }, "type", "multipolygon", "landuse", "forest");

        var a = Assert.Single(Build(b).Areas);
        Assert.True(a.Outer.All(p => p.X < 1000));
    }

    [Fact]
    public void Ring_with_a_missing_node_is_dropped()
    {
        var b = new OsmBuilder();
        var ring = Square(b, 1, 0, 0, 100);
        b.Way(new[] { ring[0], ring[1], 999L, ring[2], ring[3], ring[0] }, "landuse", "forest");
        Assert.Empty(Build(b).Areas);
    }

    [Fact]
    public void Areas_are_clipped_to_the_box()
    {
        var b = new OsmBuilder();
        b.Way(Square(b, 1, 0, 0, 40_000), "landuse", "forest");
        var box = BackgroundBuilder.ClipBox(OsmBuilder.Frame, Box);

        var a = Assert.Single(Build(b).Areas);
        Assert.All(a.Outer, p =>
        {
            Assert.InRange(p.X, box.MinX - 0.01, box.MaxX + 0.01);
            Assert.InRange(p.Y, box.MinZ - 0.01, box.MaxZ + 0.01);
        });
        Assert.True(BackgroundBuilder.SignedArea(a.Outer) > 0);
    }

    [Fact]
    public void Small_shapes_are_dropped()
    {
        var b = new OsmBuilder();
        b.Way(Square(b, 1, 0, 0, 9), "landuse", "grass");
        b.Way(Square(b, 10, 100, 0, 3), "building", "yes");
        b.Way(Square(b, 20, 200, 0, 1), "building", "yes");

        var a = Assert.Single(Build(b).Areas);
        Assert.Equal(AreaKind.Building, a.Kind);
        Assert.Equal(9, BackgroundBuilder.SignedArea(a.Outer), 0.5);
    }

    [Fact]
    public void Simplify_removes_points_on_a_straight_edge()
    {
        var b = new OsmBuilder();
        var ids = new List<long>();
        for (int i = 0; i <= 50; i++) { b.Node(100 + i, -50 + i * 2, -50); ids.Add(100 + i); }
        b.Node(1, 50, 50).Node(2, -50, 50);
        ids.Add(1); ids.Add(2); ids.Add(100);
        b.Way(ids.ToArray(), "landuse", "forest");

        var a = Assert.Single(Build(b).Areas);
        Assert.Equal(4, a.Outer.Count);
    }

    [Fact]
    public void Rivers_and_streams_are_lines()
    {
        var b = new OsmBuilder();
        b.Node(1, 0, 0).Node(2, 500, 0).Node(3, 1000, 200);
        b.Way(new long[] { 1, 2, 3 }, "waterway", "river");
        b.Node(4, 0, 100).Node(5, 300, 100);
        b.Way(new long[] { 4, 5 }, "waterway", "stream");
        b.Node(6, 0, 300).Node(7, 300, 300);
        b.Way(new long[] { 6, 7 }, "waterway", "ditch");
        b.Node(8, 0, -100).Node(9, 30_000, -100);
        b.Way(new long[] { 8, 9 }, "waterway", "stream");

        var w = Build(b).Waterways;
        Assert.Equal(3, w.Count);
        Assert.Equal(WaterwayKind.River, w[0].Kind);
        Assert.Equal(3, w[0].Points.Count);
        Assert.Equal(WaterwayKind.Stream, w[1].Kind);
        var box = BackgroundBuilder.ClipBox(OsmBuilder.Frame, Box);
        Assert.Equal(WaterwayKind.Stream, w[2].Kind);
        Assert.Equal(box.MaxX, w[2].Points[^1].X, 0.01);
        Assert.Equal(WaterwayKind.River, BackgroundBuilder.ClassifyWaterway(T("waterway", "canal")));
        Assert.Null(BackgroundBuilder.ClassifyWaterway(T("waterway", "ditch")));
    }

    [Fact]
    public void Areas_come_out_in_kind_order()
    {
        var b = new OsmBuilder();
        b.Way(Square(b, 1, 0, 0, 20), "building", "yes");
        b.Way(Square(b, 10, 500, 0, 100), "landuse", "forest");
        b.Way(Square(b, 20, 1000, 0, 100), "landuse", "farmland");

        Assert.Equal(new[] { AreaKind.Farmland, AreaKind.Forest, AreaKind.Building }, Build(b).Areas.Select(a => a.Kind));
    }
}
