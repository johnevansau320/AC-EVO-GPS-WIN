using System.Globalization;

namespace AcEvoGps.Recording;

public sealed record RecordedSample(long UtcMs, Vec3 Position, float HeadingRad, float SpeedKmh, string? Marker);

public static class RecordingReader
{
    /// <summary>Reads a drive log written by <see cref="RecordingWriter"/>. Header lines (also repeated ones) and blank lines are skipped.</summary>
    public static IReadOnlyList<RecordedSample> Read(string path)
    {
        var c = CultureInfo.InvariantCulture;
        var rows = new List<RecordedSample>();
        int lineNo = 0;
        foreach (var line in File.ReadLines(path))
        {
            lineNo++;
            if (line.Length == 0 || line == RecordingWriter.Header) continue;
            var f = Csv.Split(line);
            if (f.Count < 7) throw new FormatException($"{path}:{lineNo}: expected 7 fields, got {f.Count}");
            rows.Add(new RecordedSample(
                long.Parse(f[0], c),
                new Vec3(float.Parse(f[1], c), float.Parse(f[2], c), float.Parse(f[3], c)),
                float.Parse(f[4], c),
                float.Parse(f[5], c),
                f[6].Length == 0 ? null : f[6]));
        }
        return rows;
    }
}
