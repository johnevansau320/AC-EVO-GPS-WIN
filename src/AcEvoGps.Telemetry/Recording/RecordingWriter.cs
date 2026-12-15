using System.Globalization;
using System.Text;

namespace AcEvoGps.Recording;

/// <summary>
/// Drive log: CSV, UTF-8, header <see cref="Header"/>. Opening an existing file appends without a second header.
/// Every line is flushed, so a crash or a closed game loses nothing already written.
/// </summary>
public sealed class RecordingWriter : IDisposable
{
    public const string Header = "utc_ms,x,y,z,heading_rad,speed_kmh,marker";

    readonly StreamWriter _w;

    public RecordingWriter(string path)
    {
        bool exists = File.Exists(path) && new FileInfo(path).Length > 0;
        bool cutOff = exists && LastByte(path) != (byte)'\n';
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (dir != null) Directory.CreateDirectory(dir);
        var fs = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
        _w = new StreamWriter(fs, new UTF8Encoding(false)) { AutoFlush = true };
        if (!exists) _w.WriteLine(Header);
        else if (cutOff) _w.WriteLine(); // the last run was cut off mid-line: do not glue the next sample onto it
    }

    static int LastByte(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        fs.Seek(-1, SeekOrigin.End);
        return fs.ReadByte();
    }

    public void WriteSample(long utcMs, EvoSnapshot s, string? marker = null)
    {
        var c = CultureInfo.InvariantCulture;
        var p = s.Position;
        _w.WriteLine(string.Join(",",
            utcMs.ToString(c), p.X.ToString(c), p.Y.ToString(c), p.Z.ToString(c),
            s.HeadingRad.ToString(c), s.SpeedKmh.ToString(c), Csv.Quote(marker ?? "")));
    }

    public void Dispose() => _w.Dispose();
}

internal static class Csv
{
    public static string Quote(string v) =>
        v.IndexOfAny(new[] { ',', '"', '\r', '\n' }) < 0 ? v : "\"" + v.Replace("\"", "\"\"") + "\"";

    /// <summary>Splits one CSV line (RFC 4180 quoting, no embedded line breaks).</summary>
    public static List<string> Split(string line)
    {
        var fields = new List<string>();
        var sb = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char ch = line[i];
            if (quoted)
            {
                if (ch == '"' && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                else if (ch == '"') quoted = false;
                else sb.Append(ch);
            }
            else if (ch == '"') quoted = true;
            else if (ch == ',') { fields.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(ch);
        }
        fields.Add(sb.ToString());
        return fields;
    }
}
