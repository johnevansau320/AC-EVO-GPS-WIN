namespace AcEvoGps.App;

/// <summary>
/// Is the car on the Nordschleife (or its pit lanes)? True within 12 m of a raceway line and more than 12 m from any road the router knows,
/// so a road that runs beside or across the circuit does not count.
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

    public bool OnRaceway(float x, float z) => NearRaceway(x, z) && router.SnapTo(x, z, null, NearM) == null;

    bool NearRaceway(float x, float z)
    {
        for (int l = 0; l < boxes.Length; l++)
        {
            var b = boxes[l];
            if (x < b.MinX || x > b.MaxX || z < b.MinZ || z > b.MaxZ) continue;
            float[] xs = map.RacewayX[l], zs = map.RacewayZ[l];
            for (int i = 0; i + 1 < xs.Length; i++)
            {
                float dx = xs[i + 1] - xs[i], dz = zs[i + 1] - zs[i], l2 = dx * dx + dz * dz;
                float t = l2 > 1e-6f ? Math.Clamp(((x - xs[i]) * dx + (z - zs[i]) * dz) / l2, 0f, 1f) : 0f;
                if (M.Hypot(x - (xs[i] + dx * t), z - (zs[i] + dz * t)) <= NearM) return true;
            }
        }
        return false;
    }
}
