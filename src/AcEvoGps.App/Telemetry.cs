namespace AcEvoGps.App;

/// <summary>Where the game is: drives the status line and whether guidance runs.</summary>
public enum CarStatus { NotRunning, InMenus, NotFreeRoam, Paused, NoCalibration, Driving }

/// <summary>The car as the app sees it, in map coordinates (x east, z south, metres).</summary>
public sealed class CarState
{
    public bool Connected, Paused;      // Connected: the game is running and its shared memory is open
    public string GameName = "";        // "ACEVO"
    public CarStatus Status;
    public bool HasPosition;            // X/Z are a real map position (free roam with a calibration)
    public float X, Y, Z;
    public float ReportedHeadingDeg;    // SCS style: a fraction of a turn, 0 = north, counter-clockwise
    public float SpeedKmh;
    public int SpeedLimitKmh;
}

/// <summary>
/// Steady position, heading and speed from the noisy position stream (world metres / s). Heading comes from the direction of
/// travel when moving and from the reported heading when stationary; altitude gradient from height change over distance driven.
/// </summary>
public sealed class MotionFilter
{
    public float X, Z, Bearing, SpeedMps;
    float vx, vz; long lastT; bool haveFix; float maxReported;
    public float Altitude, Travelled, GradientPct; public bool GradientValid;
    readonly float[] gd = new float[96], gy = new float[96];
    int gCount, gHead; float lastPush = -1e9f;
    public bool HaveFix => haveFix;

    /// <summary>Whether a car state moves the position: while driving, and once when the game starts paused (the first fix, so the car shows).</summary>
    public static bool TakesPosition(CarState s, bool haveFix) =>
        s.Status == CarStatus.Driving || (s.Status == CarStatus.Paused && s.HasPosition && !haveFix);

    void PushAlt(float y)
    {
        Altitude = y;
        if (Travelled - lastPush >= 5f)
        {
            lastPush = Travelled; gd[gHead] = Travelled; gy[gHead] = y;
            gHead = (gHead + 1) % gd.Length;
            if (gCount < gd.Length) gCount++;
        }
        for (int i = 0; i < gCount; i++)
        {
            int idx = (gHead - 1 - i + gd.Length * 2) % gd.Length;
            float dd = Travelled - gd[idx];
            if (dd >= 60f)
            {
                float g = (y - gy[idx]) / dd * 100f;
                GradientPct += (g - GradientPct) * (GradientValid ? 0.3f : 1f);
                GradientValid = true;
                return;
            }
        }
    }

    float ReportedBearing(float h)
    {
        if (h > maxReported) maxReported = h;
        float deg = maxReported <= 1.0001f ? h * 360f : h;
        return ((360f - deg) % 360f) * MathF.PI / 180f; // SCS heading: 0 = north, counter-clockwise
    }

    static float Blend(float a, float b, float k) => a + Router.AngleDiff(b, a) * k;

    public void Update(CarState s, long nowMs)
    {
        if (!s.HasPosition) return;
        if (!haveFix || M.Hypot(s.X - X, s.Z - Z) > 400f) // first fix or teleport
        {
            X = s.X; Z = s.Z; haveFix = true; lastT = nowMs; vx = 0; vz = 0;
            gCount = 0; gHead = 0; GradientValid = false; lastPush = -1e9f; Altitude = s.Y;
            Bearing = ReportedBearing(s.ReportedHeadingDeg);
            return;
        }
        float dt = (nowMs - lastT) / 1000f, dx = s.X - X, dz = s.Z - Z, moved = M.Hypot(dx, dz);
        if (moved < 0.01f)
        {
            if (dt > 0.8f) { vx = 0; vz = 0; SpeedMps = 0; Bearing = Blend(Bearing, ReportedBearing(s.ReportedHeadingDeg), 0.1f); lastT = nowMs; }
            return;
        }
        if (dt < 0.02f) return;
        vx += (dx / dt - vx) * 0.5f; vz += (dz / dt - vz) * 0.5f;
        SpeedMps = M.Hypot(vx, vz);
        if (moved > 0.4f && moved / dt > 1.5f) Bearing = Blend(Bearing, MathF.Atan2(dx, -dz), 0.35f);
        X = s.X; Z = s.Z; lastT = nowMs;
        Travelled += moved;
        PushAlt(s.Y);
    }

    /// <summary>Extrapolated position for smooth rendering.</summary>
    public (float X, float Z) Predicted(long nowMs)
    {
        float dt = Math.Clamp((nowMs - lastT) / 1000f, 0f, 0.4f);
        return (X + vx * dt, Z + vz * dt);
    }
}
