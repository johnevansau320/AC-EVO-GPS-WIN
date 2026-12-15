namespace AcEvoGps.App;

/// <summary>
/// Is the car on the Nordschleife (or its pit lanes)? True within 12 m of a raceway line when no road the router knows is as close
/// (2 m margin): a car on a road beside or across the circuit is on the road, a car on the circuit beside a service road is on the circuit.
/// </summary>
public sealed class RacewayDetector
{
    public const float NearM = 12f;

    readonly MapData map;
    readonly Router router;
    readonly (float MinX, float MinZ, float MaxX, float MaxZ)[] boxes;

    public RacewayDetector(MapData map, Router router)
    {
        this.map = map; this.router = router;
        boxes = map.RacewayX.Select((xs, i) => (xs.Min() - NearM, map.RacewayZ[i].Min() - NearM, xs.Max() + NearM, map.RacewayZ[i].Max() + NearM)).ToArray();
    }

    public const float RoadMarginM = 2f;

    public bool OnRaceway(float x, float z)
    {
        float d = RacewayDistance(x, z);
        if (d > NearM) return false;
        var road = router.SnapTo(x, z, null, d + RoadMarginM + 0.01f);
        return road == null || road.Dist > d + RoadMarginM;
    }

    /// <summary>Distance to the nearest raceway line, or infinity when none is within 12 m.</summary>
    float RacewayDistance(float x, float z)
    {
        float best = float.PositiveInfinity;
        for (int l = 0; l < boxes.Length; l++)
        {
            var b = boxes[l];
            if (x < b.MinX || x > b.MaxX || z < b.MinZ || z > b.MaxZ) continue;
            float[] xs = map.RacewayX[l], zs = map.RacewayZ[l];
            for (int i = 0; i + 1 < xs.Length; i++)
            {
                float dx = xs[i + 1] - xs[i], dz = zs[i + 1] - zs[i], l2 = dx * dx + dz * dz;
                float t = l2 > 1e-6f ? Math.Clamp(((x - xs[i]) * dx + (z - zs[i]) * dz) / l2, 0f, 1f) : 0f;
                best = MathF.Min(best, M.Hypot(x - (xs[i] + dx * t), z - (zs[i] + dz * t)));
            }
        }
        return best;
    }
}
