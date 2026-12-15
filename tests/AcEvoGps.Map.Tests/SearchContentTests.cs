using AcEvoGps.Map.Build;

namespace AcEvoGps.Map.Tests;

public class SearchContentTests
{
    const long NordschleifeId = 64685984;

    static OsmBuilder Base() => new OsmBuilder()
        .Node(NordschleifeId, 500, 500, "name", "Einfahrt Touristenfahrten Nordschleife")
        .Node(1, 0, 0).Node(2, 100, 0).Way(new long[] { 1, 2 }, "highway", "residential");

    static SearchData Search(OsmBuilder b, PlayableArea? area = null)
    {
        var osm = b.Build();
        area ??= OsmBuilder.Everywhere();
        var graph = GraphBuilder.Build(osm, OsmBuilder.Frame, area, OsmBuilder.NoneBlocked());
        return SearchContent.Build(osm, OsmBuilder.Frame, area, graph);
    }

    [Fact]
    public void Towns_from_place_nodes()
    {
        var s = Search(Base()
            .Node(10, 1000, 0, "place", "town", "name", "Adenau")
            .Node(11, 2000, 0, "place", "village", "name", "Nürburg")
            .Node(12, 3000, 0, "place", "hamlet", "name", "Döttinger Höhe")
            .Node(13, 4000, 0, "place", "city", "name", "Koblenz")       // not a kind we list
            .Node(14, 5000, 0, "place", "village"));                    // no name

        Assert.Equal(new[] { "Adenau", "Nürburg", "Döttinger Höhe" }, s.Towns.Select(t => t.Name));
        Assert.Equal("osm-n10", s.Towns[0].Id);
        Assert.Equal("town", s.Towns[0].Kind);
        Assert.InRange(s.Towns[0].Pos.X, 999.5, 1000.5);
    }

    [Fact]
    public void Address_from_node_and_building_way()
    {
        var s = Search(Base()
            .Node(20, 300, 300, "addr:street", "Hauptstraße", "addr:housenumber", "12", "addr:city", "Adenau", "addr:postcode", "53518")
            .Node(21, 0, 200).Node(22, 20, 200).Node(23, 20, 220).Node(24, 0, 220)
            .Way(new long[] { 21, 22, 23, 24, 21 }, "building", "house", "addr:street", "Kirchstraße", "addr:housenumber", "3a", "addr:place", "Nürburg"));

        Assert.Equal(2, s.Addresses.Count);
        var a = s.Addresses.Single(x => x.Street == "Hauptstraße");
        Assert.Equal("12", a.HouseNumber);
        Assert.Equal("Adenau", a.Town);
        Assert.Equal("53518", a.Postcode);
        var w = s.Addresses.Single(x => x.Street == "Kirchstraße");
        Assert.Equal("Nürburg", w.Town);
        Assert.InRange(w.Pos.X, 9, 11);      // centroid of the four corners
        Assert.InRange(w.Pos.Y, -211, -209); // z is south: 210 m north
    }

    [Fact]
    public void Address_town_falls_back_to_nearest_town()
    {
        var s = Search(Base()
            .Node(10, 1000, 0, "place", "town", "name", "Adenau")
            .Node(11, -1000, 0, "place", "village", "name", "Quiddelbach")
            .Node(20, -800, 0, "addr:street", "Dorfstraße", "addr:housenumber", "1"));

        Assert.Equal("Quiddelbach", Assert.Single(s.Addresses).Town);
    }

    [Fact]
    public void Address_without_street_or_number_is_skipped()
    {
        var s = Search(Base()
            .Node(20, 10, 0, "addr:housenumber", "1")
            .Node(21, 20, 0, "addr:street", "Dorfstraße"));

        Assert.Empty(s.Addresses);
    }

    [Fact]
    public void Address_outside_area_is_skipped()
    {
        var b = Base().Node(20, 9000, 9000, "addr:street", "Fernweg", "addr:housenumber", "9")
                      .Node(21, 50, 50, "addr:street", "Nahweg", "addr:housenumber", "1");
        var small = PlayableArea.FromPolygon(new[]
        {
            OsmBuilder.Frame.ToLatLon(new Vec2(-2000, 2000)), OsmBuilder.Frame.ToLatLon(new Vec2(2000, 2000)),
            OsmBuilder.Frame.ToLatLon(new Vec2(2000, -2000)), OsmBuilder.Frame.ToLatLon(new Vec2(-2000, -2000)),
        });

        var s = Search(b, small);

        Assert.Equal("Nahweg", Assert.Single(s.Addresses).Street);
    }

    [Fact]
    public void Nordschleife_place_is_required()
    {
        var b = new OsmBuilder().Node(1, 0, 0).Node(2, 100, 0).Way(new long[] { 1, 2 }, "highway", "residential");

        var ex = Assert.Throws<InvalidDataException>(() => Search(b));

        Assert.Equal("Nordschleife entry node 64685984 is not in the extract", ex.Message);
    }

    [Fact]
    public void Places_include_Nordschleife_fuel_parking_and_named_points()
    {
        var s = Search(Base()
            .Node(30, 10, 10, "amenity", "fuel")
            .Node(31, 20, 10, "amenity", "fuel", "brand", "Aral")
            .Node(32, 30, 10, "amenity", "parking", "name", "Parkplatz Brünnchen")
            .Node(33, 40, 10, "amenity", "parking")                       // unnamed parking: not listed
            .Node(34, 50, 10, "tourism", "viewpoint", "name", "Hohe Acht Blick")
            .Node(35, 60, 10, "amenity", "restaurant"));                  // unnamed: not listed

        Assert.Equal(PlaceKind.Nordschleife, s.Places.Single(p => p.Name == "Einfahrt Touristenfahrten Nordschleife").Kind);
        Assert.Contains(s.Places, p => p.Kind == PlaceKind.Fuel && p.Name == "Fuel station");
        Assert.Contains(s.Places, p => p.Kind == PlaceKind.Fuel && p.Name == "Aral");
        Assert.Contains(s.Places, p => p.Kind == PlaceKind.Parking && p.Name == "Parkplatz Brünnchen");
        Assert.Contains(s.Places, p => p.Kind == PlaceKind.Named && p.Name == "Hohe Acht Blick");
        Assert.Equal(5, s.Places.Count);
    }

    [Fact]
    public void Road_labels_one_per_ref_plus_every_2km()
    {
        var b = Base();
        // B 258: 5 km along z=0 north of the base road, in 1 km edges (side spurs make every km a junction)
        for (int i = 0; i <= 5; i++) b.Node(100 + i, i * 1000, 3000);
        for (int i = 1; i <= 4; i++) { b.Node(200 + i, i * 1000, 3100); b.Way(new long[] { 100 + i, 200 + i }, "highway", "residential"); }
        b.Way(new long[] { 100, 101, 102, 103, 104, 105 }, "highway", "primary", "ref", "B 258");
        b.Way(new long[] { 2, 100 }, "highway", "tertiary", "ref", "L 10"); // short, joins it all into one network

        var s = Search(b);

        var b258 = s.RoadLabels.Where(l => l.Text == "B 258").ToList();
        Assert.Equal(3, b258.Count);
        for (int i = 0; i < b258.Count; i++)
            for (int j = i + 1; j < b258.Count; j++)
                Assert.True(Math.Abs(b258[i].Pos.X - b258[j].Pos.X) >= 2000 - 1);
        Assert.Single(s.RoadLabels, l => l.Text == "L 10");
    }
}
