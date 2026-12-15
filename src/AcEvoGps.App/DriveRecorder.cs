using System.Globalization;
using AcEvoGps.Calibration;
using AcEvoGps.Map;
using AcEvoGps.Recording;

namespace AcEvoGps.App;

/// <summary>
/// Developer tool: records free-roam drives (game coordinates, CSV, at most 5 Hz) into drive-&lt;time&gt;.csv files, and reads all of
/// them back as lines on the map, which shows where the calibration or the map is off.
/// </summary>
public sealed class DriveRecorder
{
    public const long MinIntervalMs = 200;   // 5 Hz
    public const long GapMs = 5000;
    public const float GapM = 50f;

    readonly string dir;
    readonly object gate = new();
    RecordingWriter? writer;
    long lastMs = long.MinValue;
    Vec3? lastPos;

    public DriveRecorder(string dir) { this.dir = dir; }

    public bool Recording { get { lock (gate) return writer != null; } }
    public string? LastPath { get; private set; }

    public void Start()
    {
        lock (gate)
        {
            if (writer != null) return;
            Directory.CreateDirectory(dir);
            LastPath = Path.Combine(dir, "drive-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".csv");
            writer = new RecordingWriter(LastPath);
            lastMs = long.MinValue; lastPos = null;
        }
    }

    /// <summary>Adds a sample: only in free roam with a position, at most every 200 ms, and only when the car has moved.</summary>
    public void Add(EvoSnapshot s, long utcMs)
    {
        lock (gate)
        {
            if (writer == null) return;
            if (s.Status is not (EvoStatus.Live or EvoStatus.Pause) || !s.HasPosition) return;
            if (s.Track != EvoLayout.FreeRoamTrack || s.TrackConfiguration != EvoLayout.FreeRoamConfiguration) return;
            if (!float.IsFinite(s.Position.X) || !float.IsFinite(s.Position.Z)) return;
            if (lastMs != long.MinValue && utcMs - lastMs < MinIntervalMs) return;
            if (lastPos is { } p && MathF.Abs(p.X - s.Position.X) < 0.05f && MathF.Abs(p.Z - s.Position.Z) < 0.05f) return;
            writer.WriteSample(utcMs, s);
            lastMs = utcMs; lastPos = s.Position;
        }
    }

    public void Stop()
    {
        lock (gate) { writer?.Dispose(); writer = null; }
    }

    /// <summary>Every recording in map coordinates, one line per stretch without a gap (more than 5 s or 50 m between samples).</summary>
    public IReadOnlyList<IReadOnlyList<(float X, float Z)>> LoadTraces(CalibrationData cal, MapFrame frame)
    {
        var lines = new List<IReadOnlyList<(float X, float Z)>>();
        if (!Directory.Exists(dir)) return lines;
        foreach (var file in Directory.GetFiles(dir, "drive-*.csv").OrderBy(f => f, StringComparer.Ordinal))
        {
            IReadOnlyList<RecordedSample> rows;
            try { rows = RecordingReader.Read(file); } catch (IOException) { continue; }
            var cur = new List<(float X, float Z)>();
            RecordedSample? prev = null;
            foreach (var r in rows)
            {
                if (prev != null && (r.UtcMs - prev.UtcMs > GapMs ||
                    MathF.Sqrt((r.Position.X - prev.Position.X) * (r.Position.X - prev.Position.X) + (r.Position.Z - prev.Position.Z) * (r.Position.Z - prev.Position.Z)) > GapM))
                {
                    if (cur.Count >= 2) lines.Add(cur);
                    cur = new List<(float X, float Z)>();
                }
                var m = frame.FromUtm(cal.Transform.Apply(new Vec2(r.Position.X, r.Position.Z)));
                if (double.IsFinite(m.X) && double.IsFinite(m.Y)) cur.Add(((float)m.X, (float)m.Y));
                prev = r;
            }
            if (cur.Count >= 2) lines.Add(cur);
        }
        return lines;
    }
}
