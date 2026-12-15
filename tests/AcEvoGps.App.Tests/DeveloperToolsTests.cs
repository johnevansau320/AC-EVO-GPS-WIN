using AcEvoGps.Calibration;
using AcEvoGps.Map;
using AcEvoGps.Recording;

namespace AcEvoGps.App.Tests;

public class DeveloperToolsTests : IDisposable
{
    readonly string _dir = MapDataTests.TempDir();
    public DeveloperToolsTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    static EvoSnapshot Snap(float x, float z, EvoStatus status = EvoStatus.Live, string config = EvoLayout.FreeRoamConfiguration) =>
        new(1, status, EvoSession.Unknown, new Vec3(x, 300f, z), true, 0f, new Vec3(0, 0, 0), 50f, "1.0", "0.10", EvoLayout.FreeRoamTrack, config, 0, 0);

    [Fact]
    public void Recorder_skips_non_free_roam_and_throttles()
    {
        var rec = new DriveRecorder(_dir);
        rec.Start();
        rec.Add(Snap(0, 0), 1_000);                               // kept
        rec.Add(Snap(1, 0), 1_100);                               // 100 ms later: over 5 Hz
        rec.Add(Snap(2, 0), 1_200);                               // kept
        rec.Add(Snap(2, 0), 1_400);                               // not moved
        rec.Add(Snap(3, 0, config: "GP"), 1_600);                 // not free roam
        rec.Add(Snap(4, 0, status: EvoStatus.Replay), 1_800);     // a replay
        rec.Add(Snap(5, 0), 2_000);                               // kept
        rec.Stop();

        Assert.NotNull(rec.LastPath);
        Assert.Matches(@"drive-\d{8}-\d{6}\.csv$", rec.LastPath);
        var rows = RecordingReader.Read(rec.LastPath!);
        Assert.Equal(new long[] { 1_000, 1_200, 2_000 }, rows.Select(r => r.UtcMs));
        Assert.Equal(new float[] { 0, 2, 5 }, rows.Select(r => r.Position.X));
    }

    [Fact]
    public void Add_without_start_writes_nothing()
    {
        var rec = new DriveRecorder(_dir);
        rec.Add(Snap(0, 0), 1_000);

        Assert.False(rec.Recording);
        Assert.Empty(Directory.GetFiles(_dir));
    }

    [Fact]
    public void Traces_split_at_gaps()
    {
        var cal = new CalibrationData("xz", new Similarity2D(1, 0, false, 0, 0), "EPSG:32632", 0, Array.Empty<CalibrationPoint>(), "1", "1", DateTimeOffset.UtcNow);
        var frame = new MapFrame(0, 0);   // UTM = game: map x = game x, map z = -game z
        using (var w = new RecordingWriter(Path.Combine(_dir, "drive-20261215-100000.csv")))
        {
            w.WriteSample(0, Snap(0, 0)); w.WriteSample(200, Snap(5, 0)); w.WriteSample(400, Snap(10, 0));
            w.WriteSample(9_000, Snap(15, 0));                     // 8.6 s later: a new line
            w.WriteSample(9_200, Snap(20, 0)); w.WriteSample(9_400, Snap(200, 0));   // 180 m jump: a new line
            w.WriteSample(9_600, Snap(205, 0));
        }
        using (var w = new RecordingWriter(Path.Combine(_dir, "drive-20261215-110000.csv")))
        {
            w.WriteSample(0, Snap(0, 10)); w.WriteSample(200, Snap(0, 15));
        }

        var rec = new DriveRecorder(_dir);
        var traces = rec.LoadTraces(cal, frame);

        Assert.Equal(new[] { 3, 2, 2, 2 }, traces.Select(t => t.Count));
        Assert.Equal((0f, -10f), traces[3][0]);
        Assert.Equal((15f, 0f), traces[1][0]);
    }

    static readonly Similarity2D Known = new(1.0002, 0.3, false, 345_000, 5_580_000);

    static (Vec2 Game, double Lat, double Lon) KnownPoint(double gx, double gz)
    {
        var (lat, lon) = Utm32.ToLatLon(Known.Apply(new Vec2(gx, gz)));
        return (new Vec2(gx, gz), lat, lon);
    }

    [Fact]
    public void Three_points_refit_and_override_package_calibration()
    {
        var pts = new CalibrationPoints(_dir);
        foreach (var (name, gx, gz) in new[] { ("A", -1500.0, 800.0), ("B", 2200.0, 1300.0), ("C", 300.0, -2600.0) })
        {
            var p = KnownPoint(gx, gz);
            pts.Add(name, p.Game, p.Lat, p.Lon);
        }

        var fit = pts.Refit("1.0", "0.10");

        Assert.NotNull(fit);
        Assert.Equal(3, pts.Count);
        Assert.Equal(3, new CalibrationPoints(_dir).Count);   // kept on disk
        Assert.Equal(0.3, fit!.Transform.RotationRad, 3);
        Assert.False(fit.Transform.Mirrored);
        var probe = new Vec2(900, -400);
        var want = Known.Apply(probe); var got = fit.Transform.Apply(probe);
        Assert.True(Math.Abs(want.X - got.X) < 0.01 && Math.Abs(want.Y - got.Y) < 0.01, $"{got} vs {want}");
        var active = new MapStore(_dir).ActiveCalibration();
        Assert.NotNull(active);
        Assert.Equal(0.3, active!.Transform.RotationRad, 3);
        Assert.Equal(3, active.Points.Count);
    }

    [Fact]
    public void Points_with_the_same_name_still_refit()
    {
        var pts = new CalibrationPoints(_dir);
        foreach (var (gx, gz) in new[] { (-1500.0, 800.0), (2200.0, 1300.0), (300.0, -2600.0) })
        {
            var p = KnownPoint(gx, gz);
            pts.Add("Point", p.Game, p.Lat, p.Lon);
        }

        Assert.NotNull(pts.Refit("1.0", "0.10"));
        Assert.Equal(3, new MapStore(_dir).ActiveCalibration()!.Points.Select(p => p.Name).Distinct().Count());
    }

    [Fact]
    public void Removing_a_point_refits_or_drops_the_user_calibration()
    {
        var pts = new CalibrationPoints(_dir);
        foreach (var (name, gx, gz) in new[] { ("A", -1500.0, 800.0), ("B", 2200.0, 1300.0), ("C", 300.0, -2600.0) })
        {
            var p = KnownPoint(gx, gz);
            pts.Add(name, p.Game, p.Lat, p.Lon);
        }
        var bad = KnownPoint(5000, 5000);
        pts.Add("Wrong", bad.Game, bad.Lat + 0.01, bad.Lon);   // placed about 1.1 km off
        Assert.True(pts.Refit("1.0", "0.10")!.RmsM > 100);

        Assert.True(pts.RemoveLast());
        var fit = pts.Refit("1.0", "0.10");
        Assert.NotNull(fit);
        Assert.True(fit!.RmsM < 0.01);
        Assert.Equal(3, new CalibrationPoints(_dir).Count);

        Assert.True(pts.RemoveLast());
        Assert.Null(pts.Refit("1.0", "0.10"));
        Assert.False(File.Exists(new MapStore(_dir).UserCalibrationPath));   // under three points the user calibration goes away
    }

    [Fact]
    public void Reset_returns_to_the_map_data_calibration()
    {
        var pts = new CalibrationPoints(_dir);
        foreach (var (gx, gz) in new[] { (-1500.0, 800.0), (2200.0, 1300.0), (300.0, -2600.0) })
        {
            var p = KnownPoint(gx, gz);
            pts.Add("P", p.Game, p.Lat, p.Lon);
        }
        pts.Refit("1.0", "0.10");

        pts.Reset();

        Assert.Equal(0, pts.Count);
        Assert.Equal(0, new CalibrationPoints(_dir).Count);
        Assert.Null(new MapStore(_dir).ActiveCalibration());   // no package here: nothing left
        Assert.False(pts.RemoveLast());
    }

    [Fact]
    public void Two_points_do_not_refit()
    {
        var pts = new CalibrationPoints(_dir);
        var a = KnownPoint(0, 0); var b = KnownPoint(1000, 0);
        pts.Add("A", a.Game, a.Lat, a.Lon);
        pts.Add("B", b.Game, b.Lat, b.Lon);

        Assert.Null(pts.Refit("1.0", "0.10"));
        Assert.False(File.Exists(new MapStore(_dir).UserCalibrationPath));
    }
}
