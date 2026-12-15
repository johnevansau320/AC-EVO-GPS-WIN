using System.Text.Json;

namespace AcEvoGps.Map.Build;

/// <summary>
/// The free-roam area as a lat/lon polygon (playable-area.json). Roads are clipped to it.
/// <see cref="Provisional"/> marks an outline that is only a stand-in (for example the extract's bounding box).
/// </summary>
public sealed class PlayableArea
{
    readonly (double Lat, double Lon)[] _ring;

    PlayableArea((double Lat, double Lon)[] ring, bool provisional)
    {
        if (ring.Length < 3) throw new ArgumentException("A playable area needs at least 3 points");
        _ring = ring;
        Provisional = provisional;
    }

    public bool Provisional { get; }

    public IReadOnlyList<(double Lat, double Lon)> Ring => _ring;

    public static PlayableArea FromPolygon(IReadOnlyList<(double Lat, double Lon)> ring, bool provisional = false) =>
        new(ring.ToArray(), provisional);

    sealed record FileModel(bool Provisional, string? Note, double[][] Polygon);

    public static PlayableArea Load(string path)
    {
        var m = JsonSerializer.Deserialize<FileModel>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                ?? throw new InvalidDataException($"{path}: empty");
        if (m.Polygon is null || m.Polygon.Any(p => p.Length != 2)) throw new InvalidDataException($"{path}: polygon must be [[lat, lon], ...]");
        return new PlayableArea(m.Polygon.Select(p => (p[0], p[1])).ToArray(), m.Provisional);
    }

    /// <summary>Even-odd ray casting in lat/lon (fine at this size).</summary>
    public bool Contains(double lat, double lon)
    {
        bool inside = false;
        for (int i = 0, j = _ring.Length - 1; i < _ring.Length; j = i++)
        {
            var (yi, xi) = _ring[i];
            var (yj, xj) = _ring[j];
            if ((yi > lat) != (yj > lat) && lon < (xj - xi) * (lat - yi) / (yj - yi) + xi)
                inside = !inside;
        }
        return inside;
    }

    /// <summary>The maximal runs of consecutive nodes that exist and lie inside; runs of fewer than 2 nodes are dropped.</summary>
    public IReadOnlyList<IReadOnlyList<long>> Clip(IReadOnlyList<long> nodeIds, Func<long, (double Lat, double Lon)?> position)
    {
        var runs = new List<IReadOnlyList<long>>();
        var cur = new List<long>();
        void Flush()
        {
            if (cur.Count >= 2) runs.Add(cur);
            cur = new List<long>();
        }
        foreach (var id in nodeIds)
        {
            if (position(id) is { } p && Contains(p.Lat, p.Lon)) cur.Add(id);
            else Flush();
        }
        Flush();
        return runs;
    }
}
