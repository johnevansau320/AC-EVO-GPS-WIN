using AcEvoGps.Calibration;
using AcEvoGps.Map;

namespace AcEvoGps.App;

/// <summary>AC EVO's shared memory, turned into the car state the app works with (map coordinates, SCS-style heading).</summary>
public static class CarTelemetry
{
    public const string GameName = "ACEVO";

    /// <summary>
    /// The car state for one snapshot. The position needs a calibration (game X/Z to UTM 32N) and the map's frame; without a usable
    /// calibration the state says so and has no position. Never returns NaN or infinity.
    /// </summary>
    public static CarState Convert(EvoSnapshot? snap, CalibrationData? cal, MapFrame frame)
    {
        var s = new CarState { GameName = GameName };
        if (snap == null) { s.Status = CarStatus.NotRunning; return s; }
        s.Connected = true;
        s.SpeedKmh = float.IsFinite(snap.SpeedKmh) ? Math.Max(0, snap.SpeedKmh) : 0;
        if (snap.Status is EvoStatus.Off or EvoStatus.Replay || !snap.HasPosition) { s.Status = CarStatus.InMenus; return s; }
        if (snap.Track != EvoLayout.FreeRoamTrack || snap.TrackConfiguration != EvoLayout.FreeRoamConfiguration) { s.Status = CarStatus.NotFreeRoam; return s; }
        s.Paused = snap.Status == EvoStatus.Pause;
        s.Status = s.Paused ? CarStatus.Paused : CarStatus.Driving;

        var t = cal?.Transform;
        var p = new Vec2(snap.Position.X, snap.Position.Z);
        float h = float.IsFinite(snap.HeadingRad) ? snap.HeadingRad : 0f;
        var ahead = new Vec2(p.X - Math.Sin(h), p.Y + Math.Cos(h));   // 1 m along the heading: heading = atan2(-vx, vz)
        if (t == null) { if (!s.Paused) s.Status = CarStatus.NoCalibration; return s; }
        Vec2 a = frame.FromUtm(t.Apply(p)), b = frame.FromUtm(t.Apply(ahead));
        double bearing = Math.Atan2(b.X - a.X, -(b.Y - a.Y));   // Router.BearingOf: 0 = north (-z), clockwise
        if (!double.IsFinite(a.X) || !double.IsFinite(a.Y) || !double.IsFinite(bearing) || (a.X == b.X && a.Y == b.Y))
        {
            if (!s.Paused) s.Status = CarStatus.NoCalibration;
            return s;
        }
        s.HasPosition = true;
        s.X = (float)a.X; s.Z = (float)a.Y;
        s.Y = float.IsFinite(snap.Position.Y) ? snap.Position.Y : 0;
        double turn = 2 * Math.PI;
        s.ReportedHeadingDeg = (float)((((turn - bearing) % turn) + turn) % turn / turn);   // SCS style: fraction of a turn, counter-clockwise
        return s;
    }
}

/// <summary>Reads AC EVO's shared memory 20 times a second on a background thread and reports the car state.</summary>
public sealed class CarTelemetrySource : IDisposable
{
    readonly EvoSharedMemory memory = new();
    readonly CancellationTokenSource stop = new();
    Thread? thread;

    /// <summary>Raised on the background thread for every read.</summary>
    public event Action<CarState>? State;

    /// <summary>Raised on the background thread for every snapshot the game gave (the developer tools record these).</summary>
    public event Action<EvoSnapshot>? Snapshot;

    /// <summary>The newest snapshot, null while the game is not running.</summary>
    public EvoSnapshot? Latest => Volatile.Read(ref latest);
    EvoSnapshot? latest;

    /// <summary>The calibration and map frame to convert with (null frame: no map loaded); read on every poll.</summary>
    public Func<(CalibrationData? Cal, MapFrame? Frame)> Context = () => (null, null);

    public void Start()
    {
        if (thread != null) return;
        thread = new Thread(Run) { IsBackground = true, Name = "AC EVO telemetry" };
        thread.Start();
    }

    void Run()
    {
        long lastOpenTry = -10_000;
        while (!stop.IsCancellationRequested)
        {
            EvoSnapshot? snap = null;
            try
            {
                long now = Environment.TickCount64;
                if (!memory.IsOpen && now - lastOpenTry >= 1000) { lastOpenTry = now; memory.TryOpen(); }
                if (memory.IsOpen && memory.TryRead(out var s)) snap = s;
                Volatile.Write(ref latest, snap);
                if (snap != null) Snapshot?.Invoke(snap);
                var (cal, frame) = Context();
                State?.Invoke(CarTelemetry.Convert(snap, frame != null ? cal : null, frame ?? new MapFrame(0, 0)));
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                System.Diagnostics.Debug.WriteLine("telemetry: " + e.Message);
            }
            stop.Token.WaitHandle.WaitOne(50);
        }
    }

    public void Dispose()
    {
        stop.Cancel();
        thread?.Join(1000);
        memory.Dispose();
    }
}
