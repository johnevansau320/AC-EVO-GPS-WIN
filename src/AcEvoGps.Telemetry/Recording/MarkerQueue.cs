namespace AcEvoGps.Recording;

/// <summary>Names for F9 markers: the planned names in order, then "Marker N" (N counts every marker taken, 1-based).</summary>
public sealed class MarkerQueue
{
    readonly List<string> _planned;
    int _taken;

    public MarkerQueue(IEnumerable<string> plannedNames) => _planned = plannedNames.ToList();

    public string? Peek() => _taken < _planned.Count ? _planned[_taken] : null;

    public string Next()
    {
        string name = Peek() ?? $"Marker {_taken + 1}";
        _taken++;
        return name;
    }
}
