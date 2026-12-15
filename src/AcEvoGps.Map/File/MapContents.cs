using AcEvoGps.Map.Build;

namespace AcEvoGps.Map.MapFormat;

/// <summary>Everything an acevomap.bin holds, as read back by <see cref="MapFileReader"/>. Town kinds are not stored (Kind is "").</summary>
public sealed class MapContents
{
    public int Version { get; init; }
    public MapFrame Frame { get; init; } = new(0, 0);
    public IReadOnlyList<Vec2> Nodes { get; init; } = Array.Empty<Vec2>();
    public IReadOnlyList<GraphEdge> Edges { get; init; } = Array.Empty<GraphEdge>();
    public IReadOnlyDictionary<uint, (int Arms, bool Roundabout)> Junctions { get; init; } = new Dictionary<uint, (int, bool)>();
    public IReadOnlyList<Town> Towns { get; init; } = Array.Empty<Town>();
    public IReadOnlyList<RoadLabel> RoadLabels { get; init; } = Array.Empty<RoadLabel>();
    public IReadOnlyList<Address> Addresses { get; init; } = Array.Empty<Address>();
    public IReadOnlyList<Place> Places { get; init; } = Array.Empty<Place>();
    public IReadOnlyList<IReadOnlyList<Vec2>> RacewayLines { get; init; } = Array.Empty<IReadOnlyList<Vec2>>();
    public IReadOnlyList<AreaShape> Areas { get; init; } = Array.Empty<AreaShape>();
    public IReadOnlyList<Waterway> Waterways { get; init; } = Array.Empty<Waterway>();
}
