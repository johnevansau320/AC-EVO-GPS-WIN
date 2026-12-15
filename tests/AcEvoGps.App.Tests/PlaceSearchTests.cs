using AcEvoGps.Map.Build;
using AcEvoGps.Map.MapFormat;

namespace AcEvoGps.App.Tests;

public class PlaceSearchTests
{
    static readonly Lazy<PlaceSearch> Search = new(() => new PlaceSearch(SmallMap()));

    /// <summary>Adenau with Hauptstraße 12, 12a and 14 (53518) and the road itself, Nürburg, Döttinger Höhe, an Aral station, the Nordschleife.</summary>
    static MapData SmallMap()
    {
        var osm = new OsmBuilder()
            .Node(SearchContent.NordschleifeEntryNodeId, 3000, 0, "name", "Einfahrt Touristenfahrten Nordschleife")
            .Node(40, 0, 0, "place", "town", "name", "Adenau")
            .Node(41, 4000, 500, "place", "village", "name", "Nürburg")
            .Node(42, 6000, -500, "place", "hamlet", "name", "Döttinger Höhe")
            .Node(50, 20, 20, "addr:street", "Hauptstraße", "addr:housenumber", "12", "addr:postcode", "53518", "addr:city", "Adenau")
            .Node(51, 40, 20, "addr:street", "Hauptstraße", "addr:housenumber", "12a", "addr:postcode", "53518", "addr:city", "Adenau")
            .Node(52, 60, 20, "addr:street", "Hauptstraße", "addr:housenumber", "14", "addr:postcode", "53518", "addr:city", "Adenau")
            .Node(60, 5900, -400, "amenity", "fuel", "brand", "Aral")
            .Node(1, -200, 0).Node(2, 0, 0).Node(3, 200, 0).Node(4, 4000, 0)
            .WayWithId(70, new long[] { 1, 2, 3 }, "highway", "secondary", "name", "Hauptstraße")
            .WayWithId(71, new long[] { 3, 4 }, "highway", "secondary", "name", "Nürburger Straße", "ref", "B 258")
            .Build();
        var area = OsmBuilder.Everywhere();
        var g = GraphBuilder.Build(osm, OsmBuilder.Frame, area, OsmBuilder.NoneBlocked());
        var s = SearchContent.Build(osm, OsmBuilder.Frame, area, g);
        return MapData.FromContents(new MapContents
        {
            Version = 11, Frame = OsmBuilder.Frame, Nodes = g.Nodes, Edges = g.Edges, Junctions = g.Junctions, RacewayLines = g.RacewayLines,
            Towns = s.Towns, Addresses = s.Addresses, Places = s.Places, RoadLabels = s.RoadLabels,
        });
    }

    [Theory]
    [InlineData("Hauptstraße 12, Adenau", HitKind.Address, "Hauptstraße 12", "53518 Adenau")]
    [InlineData("adenau hauptstrasse 12", HitKind.Address, "Hauptstraße 12", "53518 Adenau")]
    [InlineData("hauptstr 12 adenau", HitKind.Address, "Hauptstraße 12", "53518 Adenau")]
    [InlineData("Adenau, Hauptstr. 12", HitKind.Address, "Hauptstraße 12", "53518 Adenau")]
    [InlineData("hauptstrasse 12a", HitKind.Address, "Hauptstraße 12a", "53518 Adenau")]
    [InlineData("53518 hauptstr 14", HitKind.Address, "Hauptstraße 14", "53518 Adenau")]
    [InlineData("hauptstrasse 99 adenau", HitKind.Street, "Hauptstraße", "Street in Adenau")]
    [InlineData("hauptstrasse", HitKind.Street, "Hauptstraße", "Street in Adenau")]
    [InlineData("nurburg", HitKind.Town, "Nürburg", "Town")]
    [InlineData("Nürburger Str", HitKind.Street, "Nürburger Straße", "Street in Nürburg")]
    [InlineData("Dottinger Hohe", HitKind.Town, "Döttinger Höhe", "Town")]
    [InlineData("doettinger", HitKind.Town, "Döttinger Höhe", "Town")]
    [InlineData("ring", HitKind.Nordschleife, "Nordschleife", "Einfahrt Touristenfahrten Nordschleife")]
    [InlineData("Nürburgring", HitKind.Nordschleife, "Nordschleife", "Einfahrt Touristenfahrten Nordschleife")]
    [InlineData("touristenfahrten", HitKind.Nordschleife, "Nordschleife", "Einfahrt Touristenfahrten Nordschleife")]
    [InlineData("aral", HitKind.Place, "Aral", "Fuel near Döttinger Höhe")]
    public void Search_matches_how_people_type(string query, HitKind kind, string title, string subtitle)
    {
        var hit = Search.Value.Find(query).First();

        Assert.Equal((kind, title, subtitle), (hit.Kind, hit.Title, hit.Subtitle));
    }

    [Fact]
    public void Empty_query_lists_the_nordschleife_then_towns_a_to_z()
    {
        var hits = Search.Value.Find("  ");

        Assert.Equal(HitKind.Nordschleife, hits[0].Kind);
        Assert.Equal(new[] { "Adenau", "Döttinger Höhe", "Nürburg" }, hits.Skip(1).Select(h => h.Title));
    }

    [Fact]
    public void Nothing_matches_nonsense()
    {
        Assert.Empty(Search.Value.Find("zzz"));
        Assert.Empty(Search.Value.Find("hauptstrasse zzz"));
    }

    [Fact]
    public void Hits_carry_the_map_position()
    {
        var addr = Search.Value.Find("hauptstrasse 14").First();
        var town = Search.Value.Find("adenau").First();

        Assert.InRange(addr.X, 59f, 61f); Assert.InRange(addr.Z, -21f, -19f);
        Assert.Equal(HitKind.Town, town.Kind);
        Assert.InRange(town.X, -1f, 1f);
        Assert.True(Search.Value.Find("a", max: 2).Count <= 2);
    }
}
