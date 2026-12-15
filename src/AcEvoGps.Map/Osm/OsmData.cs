namespace AcEvoGps.Map.Osm;

public sealed record OsmNode(long Id, double Lat, double Lon, IReadOnlyDictionary<string, string> Tags);

public sealed record OsmWay(long Id, IReadOnlyList<long> NodeIds, IReadOnlyDictionary<string, string> Tags);

/// <summary>An OpenStreetMap extract: nodes by id, ways in file order. Ways may reference nodes the extract lacks.</summary>
public sealed class OsmData
{
    public OsmData(IReadOnlyDictionary<long, OsmNode> nodes, IReadOnlyList<OsmWay> ways, DateTimeOffset? timestamp)
    {
        Nodes = nodes; Ways = ways; Timestamp = timestamp;
    }

    public IReadOnlyDictionary<long, OsmNode> Nodes { get; }
    public IReadOnlyList<OsmWay> Ways { get; }
    public DateTimeOffset? Timestamp { get; }

    public (double Lat, double Lon)? Position(long nodeId) =>
        Nodes.TryGetValue(nodeId, out var n) ? (n.Lat, n.Lon) : null;
}
