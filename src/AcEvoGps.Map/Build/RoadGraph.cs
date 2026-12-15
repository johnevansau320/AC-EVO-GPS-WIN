namespace AcEvoGps.Map.Build;

/// <summary>A drivable edge between two graph nodes. Points[0] is node From, the last point node To (map frame, metres).</summary>
/// <param name="Flags">bit0 two-way, bits1-2 grade, bit5 speed limit tagged in OSM.</param>
/// <param name="Jid">Roundabout group id (see <see cref="RoadGraph.Junctions"/>), 0 for ordinary roads.</param>
public sealed record GraphEdge(int From, int To, int Flags, int Cls, int SpeedKmh, float WidthM, uint Jid,
    IReadOnlyList<Vec2> Points, long WayId, string? Name, string? Ref)
{
    public const int FlagTwoWay = 1;
    public const int FlagSpeedTagged = 32;
}

public sealed record BuildReport(int WaysKept, int WaysBlocked, int WaysOutside, int EdgesDroppedDisconnected, int RacewayWays);

public sealed class RoadGraph
{
    public RoadGraph(IReadOnlyList<Vec2> nodes, IReadOnlyList<GraphEdge> edges, IReadOnlyDictionary<uint, (int Arms, bool Roundabout)> junctions,
        IReadOnlyList<IReadOnlyList<Vec2>> racewayLines, BuildReport report)
    {
        Nodes = nodes; Edges = edges; Junctions = junctions; RacewayLines = racewayLines; Report = report;
    }

    public IReadOnlyList<Vec2> Nodes { get; }
    public IReadOnlyList<GraphEdge> Edges { get; }
    public IReadOnlyDictionary<uint, (int Arms, bool Roundabout)> Junctions { get; }

    /// <summary>Raceways (the Nordschleife and its pit lanes): drawn on the map, never routed.</summary>
    public IReadOnlyList<IReadOnlyList<Vec2>> RacewayLines { get; }

    public BuildReport Report { get; }
}
