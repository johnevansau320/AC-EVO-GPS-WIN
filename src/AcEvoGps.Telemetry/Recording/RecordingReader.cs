using System.Globalization;

namespace AcEvoGps.Recording;

public sealed record RecordedSample(long UtcMs, Vec3 Position, float HeadingRad, float SpeedKmh, string? Marker);

public static class RecordingReader
{
    /// <summary>
    /// Reads a drive log written by <see cref="RecordingWriter"/>. Header lines (also repeated ones) and blank lines are skipped.
    /// A damaged line (cut off by a power loss or a killed process) is skipped and reported to <paramref name="warn"/>
    /// as "path:line: reason", so one bad line never costs the whole drive.
    /// </summary>
    public static IReadOnlyList<RecordedSample> Read(string path, Action<string>? warn = null)
    {
        var c = CultureInfo.InvariantCulture;
        const NumberStyles num = NumberStyles.Float;
        var rows = new List<RecordedSample>();
        int lineNo = 0;
        foreach (var line in File.ReadLines(path))
        {
            lineNo++;
            if (line.Length == 0 || line == RecordingWriter.Header) continue;
            var f = Csv.Split(line);
            if (f.Count == 7
                && long.TryParse(f[0], NumberStyles.Integer, c, out long ms)
                && float.TryParse(f[1], num, c, out float x) && float.TryParse(f[2], num, c, out float y)
                && float.TryParse(f[3], num, c, out float z) && float.TryParse(f[4], num, c, out float h)
                && float.TryParse(f[5], num, c, out float v))
            {
                rows.Add(new RecordedSample(ms, new Vec3(x, y, z), h, v, f[6].Length == 0 ? null : f[6]));
            }
            else warn?.Invoke($"{path}:{lineNo}: damaged line skipped ({f.Count} fields)");
        }
        return rows;
    }
}
