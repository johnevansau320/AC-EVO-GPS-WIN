using AcEvoGps.Recording;

namespace AcEvoGps.Tests;

public class RecordingTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "acevo-rec-" + Guid.NewGuid().ToString("N"));
    public RecordingTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    static EvoSnapshot Snap(EvoStatus status = EvoStatus.Live, float x = 10, float z = 20, bool hasPosition = true) =>
        new(1, status, EvoSession.Cruise, new Vec3(x, 1, z), hasPosition, 0.5f, new Vec3(0, 0, 0), 42f, "", "", "", "", 0, 0);

    [Fact]
    public void Writer_writes_header_once_and_appends()
    {
        string path = Path.Combine(_dir, "a.csv");
        using (var w = new RecordingWriter(path)) w.WriteSample(1000, Snap());
        using (var w = new RecordingWriter(path)) w.WriteSample(2000, Snap());

        var lines = File.ReadAllLines(path);
        Assert.Equal("utc_ms,x,y,z,heading_rad,speed_kmh,marker", lines[0]);
        Assert.Equal(3, lines.Length);
        Assert.StartsWith("2000,", lines[2]);
    }

    [Fact]
    public void Writer_flushes_every_line()
    {
        string path = Path.Combine(_dir, "b.csv");
        using var w = new RecordingWriter(path);
        w.WriteSample(1000, Snap());

        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        string text = new StreamReader(fs).ReadToEnd();
        Assert.Contains("1000,10,1,20,0.5,42,", text);
    }

    [Fact]
    public void Writer_and_reader_round_trip_unicode_marker()
    {
        string path = Path.Combine(_dir, "c.csv");
        using (var w = new RecordingWriter(path))
        {
            w.WriteSample(1000, Snap());
            w.WriteSample(1500, Snap(x: 11), "Nürburg, Burg \"oben\"");
        }

        var rows = RecordingReader.Read(path);

        Assert.Equal(2, rows.Count);
        Assert.Null(rows[0].Marker);
        Assert.Equal("Nürburg, Burg \"oben\"", rows[1].Marker);
        Assert.Equal(new Vec3(11, 1, 20), rows[1].Position);
        Assert.Equal(1500, rows[1].UtcMs);
        Assert.Equal(0.5f, rows[1].HeadingRad);
        Assert.Equal(42f, rows[1].SpeedKmh);
    }

    [Fact]
    public void Reader_skips_damaged_lines_and_warns()
    {
        string path = Path.Combine(_dir, "d.csv");
        File.WriteAllText(path,
            "utc_ms,x,y,z,heading_rad,speed_kmh,marker\n" +
            "1000,10,1,20,0.5,42,\n" +
            "1500,11,1,2\n" +                       // cut off mid-line (power loss), then the recorder appended again
            "2000,12,1,20,0.5,42,Adenau\n" +
            "2500,13,1,2");                         // cut off at the end

        var warnings = new List<string>();
        var rows = RecordingReader.Read(path, warnings.Add);

        Assert.Equal(new long[] { 1000, 2000 }, rows.Select(r => r.UtcMs));
        Assert.Equal("Adenau", rows[1].Marker);
        Assert.Equal(2, warnings.Count);
        Assert.Contains(":3:", warnings[0]);
        Assert.Contains(":5:", warnings[1]);
    }

    [Fact]
    public void Writer_starts_a_new_line_after_a_cut_off_line()
    {
        string path = Path.Combine(_dir, "e.csv");
        File.WriteAllText(path, "utc_ms,x,y,z,heading_rad,speed_kmh,marker\n1000,10,1,20,0.5,42,\n1500,11,1,2");

        using (var w = new RecordingWriter(path)) w.WriteSample(2000, Snap());

        var rows = RecordingReader.Read(path, _ => { });
        Assert.Equal(new long[] { 1000, 2000 }, rows.Select(r => r.UtcMs));
    }

    [Fact]
    public void MarkerQueue_returns_planned_names_in_order()
    {
        var q = new MarkerQueue(new[] { "Adenau church", "Döttinger Höhe gate" });

        Assert.Equal("Adenau church", q.Peek());
        Assert.Equal("Adenau church", q.Next());
        Assert.Equal("Döttinger Höhe gate", q.Next());
        Assert.Null(q.Peek());
    }

    [Fact]
    public void MarkerQueue_falls_back_to_numbered_names()
    {
        var q = new MarkerQueue(new[] { "A", "B" });
        q.Next(); q.Next();

        Assert.Equal("Marker 3", q.Next());
        Assert.Equal("Marker 4", q.Next());
    }

    [Fact]
    public void Recorder_skips_samples_when_not_live()
    {
        var gate = new SampleGate(TimeSpan.FromMilliseconds(500), 10f);

        Assert.False(gate.ShouldRecord(0, Snap(EvoStatus.Pause)));
        Assert.False(gate.ShouldRecord(0, Snap(hasPosition: false)));
    }

    [Fact]
    public void Gate_records_on_time_or_distance()
    {
        var gate = new SampleGate(TimeSpan.FromMilliseconds(500), 10f);

        Assert.True(gate.ShouldRecord(0, Snap(x: 0, z: 0)));
        Assert.False(gate.ShouldRecord(100, Snap(x: 1, z: 0)));
        Assert.True(gate.ShouldRecord(600, Snap(x: 1, z: 0)));
        Assert.True(gate.ShouldRecord(700, Snap(x: 1, z: 15)));
    }
}
