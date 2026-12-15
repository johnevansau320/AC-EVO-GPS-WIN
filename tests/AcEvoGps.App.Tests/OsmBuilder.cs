using AcEvoGps.Map.Build;
using AcEvoGps.Map.Osm;
using AcEvoGps.Map;
using AcEvoGps.Calibration;

namespace AcEvoGps.App.Tests;

/// <summary>Builds small OSM extracts in code: nodes placed in metres (east, north) from a fixed point near Adenau.</summary>
internal sealed class OsmBuilder
{
    public static readonly MapFrame Frame = MapFrame.ForBounds(50.30, 6.85, 50.42, 7.05);
    static readonly Dictionary<string, string> NoTags = new();

    readonly Dictionary<long, OsmNode> _nodes = new();
    readonly List<OsmWay> _ways = new();
    readonly List<OsmRelation> _relations = new();
    long _nextWay = 1000;

    /// <summary>A node <paramref name="east"/> m east and <paramref name="north"/> m north of the frame origin.</summary>
    public OsmBuilder Node(long id, double east, double north, params string[] tags)
    {
        var (lat, lon) = Frame.ToLatLon(new Vec2(east, -north));
        _nodes[id] = new OsmNode(id, lat, lon, Tags(tags));
        return this;
    }

    public OsmBuilder Way(long[] nodes, params string[] tags) => WayWithId(_nextWay++, nodes, tags);

    public OsmBuilder WayWithId(long id, long[] nodes, params string[] tags)
    {
        _ways.Add(new OsmWay(id, nodes, Tags(tags)));
        return this;
    }

    public OsmBuilder Relation(long id, (string Type, long Ref, string Role)[] members, params string[] tags)
    {
        _relations.Add(new OsmRelation(id, members.Select(m => new OsmMember(m.Type, m.Ref, m.Role)).ToList(), Tags(tags)));
        return this;
    }

    public OsmData Build() => new(_nodes, _ways, null, _relations);

    /// <summary>A square 20 km around the origin: everything in these tests is inside.</summary>
    public static PlayableArea Everywhere()
    {
        var a = Frame.ToLatLon(new Vec2(-10000, -10000));
        var b = Frame.ToLatLon(new Vec2(10000, 10000));
        return PlayableArea.FromPolygon(new[] { (a.Lat, a.Lon), (a.Lat, b.Lon), (b.Lat, b.Lon), (b.Lat, a.Lon) });
    }

    public static NotDrivable NoneBlocked() => new(Array.Empty<NotDrivable.Entry>());

    static Dictionary<string, string> Tags(string[] kv)
    {
        if (kv.Length == 0) return NoTags;
        var d = new Dictionary<string, string>();
        for (int i = 0; i < kv.Length; i += 2) d[kv[i]] = kv[i + 1];
        return d;
    }
}
