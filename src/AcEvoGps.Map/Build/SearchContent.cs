using AcEvoGps.Map.Osm;

namespace AcEvoGps.Map.Build;

public sealed record Town(string Id, string Name, string Kind, Vec2 Pos);

public sealed record Address(string Street, string HouseNumber, string Town, string? Postcode, Vec2 Pos);

public enum PlaceKind : byte { Nordschleife = 1, Fuel = 2, Parking = 3, Named = 4 }

public sealed record Place(string Name, PlaceKind Kind, Vec2 Pos);

public sealed record RoadLabel(string Text, Vec2 Pos);

public sealed record SearchData(IReadOnlyList<Town> Towns, IReadOnlyList<Address> Addresses, IReadOnlyList<Place> Places, IReadOnlyList<RoadLabel> RoadLabels);

/// <summary>What the destination search and the map labels need: towns, street addresses, named places, road numbers.</summary>
public static class SearchContent
{
    public const long NordschleifeEntryNodeId = 64685984;
    public const double LabelSpacingM = 2000;

    static readonly HashSet<string> TownKinds = new() { "town", "village", "hamlet", "suburb" };
    static readonly HashSet<string> NamedTourism = new() { "viewpoint", "attraction", "hotel" };
    static readonly HashSet<string> NamedAmenity = new() { "restaurant", "cafe" };

    public static SearchData Build(OsmData osm, MapFrame frame, PlayableArea area, RoadGraph graph)
    {
        // every tagged feature once, as (tags, lat, lon): nodes, and ways at the centroid of their distinct nodes
        var features = new List<(long Id, bool IsNode, IReadOnlyDictionary<string, string> Tags, double Lat, double Lon)>();
        foreach (var n in osm.Nodes.Values.OrderBy(n => n.Id))
            if (n.Tags.Count > 0) features.Add((n.Id, true, n.Tags, n.Lat, n.Lon));
        foreach (var w in osm.Ways)
        {
            if (w.Tags.ContainsKey("highway")) continue;
            var pts = w.NodeIds.Distinct().Select(osm.Position).Where(p => p.HasValue).Select(p => p!.Value).ToList();
            if (pts.Count == 0) continue;
            features.Add((w.Id, false, w.Tags, pts.Average(p => p.Lat), pts.Average(p => p.Lon)));
        }

        var towns = new List<Town>();
        foreach (var f in features)
        {
            if (!f.IsNode || !f.Tags.TryGetValue("place", out var kind) || !TownKinds.Contains(kind)) continue;
            if (!f.Tags.TryGetValue("name", out var name) || name.Length == 0 || !area.Contains(f.Lat, f.Lon)) continue;
            towns.Add(new Town($"osm-n{f.Id}", name, kind, frame.ToMap(f.Lat, f.Lon)));
        }

        var addresses = new List<Address>();
        foreach (var f in features)
        {
            if (!f.Tags.TryGetValue("addr:street", out var street) || !f.Tags.TryGetValue("addr:housenumber", out var number)) continue;
            if (street.Length == 0 || number.Length == 0 || !area.Contains(f.Lat, f.Lon)) continue;
            var pos = frame.ToMap(f.Lat, f.Lon);
            string town = f.Tags.GetValueOrDefault("addr:city") ?? f.Tags.GetValueOrDefault("addr:place") ?? NearestTown(towns, pos) ?? "";
            addresses.Add(new Address(street, number, town, f.Tags.GetValueOrDefault("addr:postcode"), pos));
        }

        var places = new List<Place>();
        if (!osm.Nodes.TryGetValue(NordschleifeEntryNodeId, out var ns))
            throw new InvalidDataException($"Nordschleife entry node {NordschleifeEntryNodeId} is not in the extract");
        places.Add(new Place(ns.Tags.GetValueOrDefault("name") ?? "Nordschleife", PlaceKind.Nordschleife, frame.ToMap(ns.Lat, ns.Lon)));
        foreach (var f in features)
        {
            if (f.IsNode && f.Id == NordschleifeEntryNodeId) continue;
            if (!area.Contains(f.Lat, f.Lon)) continue;
            string? name = f.Tags.GetValueOrDefault("name");
            string? amenity = f.Tags.GetValueOrDefault("amenity");
            var pos = frame.ToMap(f.Lat, f.Lon);
            if (amenity == "fuel")
                places.Add(new Place(name ?? f.Tags.GetValueOrDefault("brand") ?? "Fuel station", PlaceKind.Fuel, pos));
            else if (amenity == "parking" && !string.IsNullOrEmpty(name))
                places.Add(new Place(name, PlaceKind.Parking, pos));
            else if (!string.IsNullOrEmpty(name)
                     && ((amenity != null && NamedAmenity.Contains(amenity))
                         || (f.Tags.TryGetValue("tourism", out var t) && NamedTourism.Contains(t))))
                places.Add(new Place(name, PlaceKind.Named, pos));
        }

        return new SearchData(towns, addresses, places, RoadLabels(graph));
    }

    static string? NearestTown(List<Town> towns, Vec2 p) =>
        towns.Count == 0 ? null : towns.MinBy(t => (t.Pos.X - p.X) * (t.Pos.X - p.X) + (t.Pos.Y - p.Y) * (t.Pos.Y - p.Y))!.Name;

    /// <summary>One label per road number at the middle of its longest edge, plus one per further 2 km of its length,
    /// at the middles of its next-longest edges that are at least 2 km from every label already placed.</summary>
    static List<RoadLabel> RoadLabels(RoadGraph graph)
    {
        var labels = new List<RoadLabel>();
        foreach (var group in graph.Edges.Where(e => !string.IsNullOrWhiteSpace(e.Ref)).GroupBy(e => e.Ref!))
        {
            var edges = group.Select(e => (Len: Length(e.Points), Mid: Middle(e.Points))).ToList();
            double total = edges.Sum(e => e.Len);
            int wanted = 1 + (int)(total / LabelSpacingM);
            var placed = new List<Vec2>();
            foreach (var (_, mid) in edges.OrderByDescending(e => e.Len)) // stable: ties keep edge order
            {
                if (placed.Count >= wanted) break;
                if (placed.All(p => Dist(p, mid) >= LabelSpacingM)) placed.Add(mid);
            }
            labels.AddRange(placed.Select(p => new RoadLabel(group.Key, p)));
        }
        return labels;
    }

    static double Length(IReadOnlyList<Vec2> pts)
    {
        double len = 0;
        for (int i = 1; i < pts.Count; i++) len += Dist(pts[i - 1], pts[i]);
        return len;
    }

    static Vec2 Middle(IReadOnlyList<Vec2> pts)
    {
        double half = Length(pts) / 2, run = 0;
        for (int i = 1; i < pts.Count; i++)
        {
            double d = Dist(pts[i - 1], pts[i]);
            if (run + d >= half && d > 0)
            {
                double t = (half - run) / d;
                return new Vec2(pts[i - 1].X + t * (pts[i].X - pts[i - 1].X), pts[i - 1].Y + t * (pts[i].Y - pts[i - 1].Y));
            }
            run += d;
        }
        return pts[0];
    }

    static double Dist(Vec2 a, Vec2 b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
