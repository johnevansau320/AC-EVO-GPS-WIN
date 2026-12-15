using System.Text.Json;
using AcEvoGps.Map.Osm;

namespace AcEvoGps.Map.Build;

/// <summary>
/// Roads inside the playable area that cannot be driven in the game (not-drivable.json). An entry matches its OSM way by id;
/// when that id is no longer in the extract (an OSM edit renumbered the way), it matches the nearest road within 15 m of its point.
/// </summary>
public sealed class NotDrivable
{
    public sealed record Entry(long WayId, double Lat, double Lon, string? Note);

    public const double FallbackRadiusM = 15;

    readonly IReadOnlyList<Entry> _entries;
    readonly HashSet<long> _ids;

    public NotDrivable(IReadOnlyList<Entry> entries)
    {
        _entries = entries;
        _ids = entries.Select(e => e.WayId).ToHashSet();
    }

    public IReadOnlyList<Entry> Entries => _entries;

    public static NotDrivable Load(string path) =>
        new(JsonSerializer.Deserialize<List<Entry>>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? new List<Entry>());

    // ways blocked through the position fallback, worked out once per extract
    OsmData? _boundTo;
    HashSet<long> _fallback = new();

    public bool IsBlocked(OsmWay way, OsmData osm)
    {
        if (_ids.Contains(way.Id)) return true;
        if (!ReferenceEquals(_boundTo, osm))
        {
            _fallback = FallbackIds(osm);
            _boundTo = osm;
        }
        return _fallback.Contains(way.Id);
    }

    /// <summary>For each entry whose way id is gone: the single nearest road within 15 m of its point (a crossing road nearby stays open).</summary>
    HashSet<long> FallbackIds(OsmData osm)
    {
        var present = osm.Ways.Select(w => w.Id).ToHashSet();
        var orphans = _entries.Where(e => !present.Contains(e.WayId)).ToList();
        var result = new HashSet<long>();
        if (orphans.Count == 0) return result;
        var roads = osm.Ways.Where(w => RoadRules.Classify(w.Tags) is not null).ToList();
        foreach (var e in orphans)
        {
            OsmWay? best = null;
            double bestD = FallbackRadiusM;
            foreach (var w in roads)
            {
                double d = DistanceToWayM(e.Lat, e.Lon, w, osm);
                if (d <= bestD) { bestD = d; best = w; }
            }
            if (best is not null) result.Add(best.Id);
        }
        return result;
    }

    /// <summary>Distance from a point to the way's polyline, in metres (local equirectangular approximation).</summary>
    static double DistanceToWayM(double lat, double lon, OsmWay way, OsmData osm)
    {
        const double MPerDegLat = 111_320;
        double mPerDegLon = MPerDegLat * Math.Cos(lat * Math.PI / 180);
        double best = double.MaxValue;
        (double X, double Y)? prev = null;
        foreach (var id in way.NodeIds)
        {
            if (osm.Position(id) is not { } p) { prev = null; continue; }
            var cur = ((p.Lon - lon) * mPerDegLon, (p.Lat - lat) * MPerDegLat);
            if (prev is { } a) best = Math.Min(best, SegmentDistance(a, cur));
            else best = Math.Min(best, Math.Sqrt(cur.Item1 * cur.Item1 + cur.Item2 * cur.Item2));
            prev = cur;
        }
        return best;
    }

    static double SegmentDistance((double X, double Y) a, (double X, double Y) b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y, len2 = dx * dx + dy * dy;
        double t = len2 == 0 ? 0 : Math.Clamp(-(a.X * dx + a.Y * dy) / len2, 0, 1);
        double x = a.X + t * dx, y = a.Y + t * dy;
        return Math.Sqrt(x * x + y * y);
    }
}
