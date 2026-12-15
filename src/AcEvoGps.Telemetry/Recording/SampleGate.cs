namespace AcEvoGps.Recording;

/// <summary>Decides which snapshots go into a drive log: only live ones with a position, then every interval or distance moved.</summary>
public sealed class SampleGate
{
    readonly long _minIntervalMs;
    readonly float _minDistanceM;
    bool _hasLast;
    long _lastMs;
    Vec3 _lastPos;

    public SampleGate(TimeSpan minInterval, float minDistanceM)
    {
        _minIntervalMs = (long)minInterval.TotalMilliseconds;
        _minDistanceM = minDistanceM;
    }

    public bool ShouldRecord(long utcMs, EvoSnapshot s)
    {
        if (s.Status != EvoStatus.Live || !s.HasPosition) return false;

        bool record = !_hasLast
            || utcMs - _lastMs >= _minIntervalMs
            || HorizontalDistance(_lastPos, s.Position) >= _minDistanceM;
        if (record) { _hasLast = true; _lastMs = utcMs; _lastPos = s.Position; }
        return record;
    }

    static float HorizontalDistance(Vec3 a, Vec3 b)
    {
        float dx = a.X - b.X, dz = a.Z - b.Z;
        return MathF.Sqrt(dx * dx + dz * dz);
    }
}
