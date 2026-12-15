using System.Text.Json;
using AcEvoGps.Calibration;

namespace AcEvoGps.App;

/// <summary>
/// Developer tool: calibration points taken in the app (the car's game position + the place on the map it is at), kept in
/// points-user.json. From three points on, they are fitted and saved as calibration.user.json, which overrides the package's calibration.
/// </summary>
public sealed class CalibrationPoints
{
    public sealed record Point(string Name, double[] Game, double Lat, double Lon);

    static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    readonly string dir;
    readonly List<Point> points;

    public CalibrationPoints(string dir)
    {
        this.dir = dir;
        points = Load(PointsPath);
    }

    public string PointsPath => Path.Combine(dir, "points-user.json");
    public string CalibrationPath => Path.Combine(dir, "calibration.user.json");
    public int Count => points.Count;

    static List<Point> Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return new();
            var list = JsonSerializer.Deserialize<List<Point>>(File.ReadAllText(path), Options) ?? new();
            return list.Where(p => p?.Game is { Length: 2 } && double.IsFinite(p.Lat) && double.IsFinite(p.Lon)).ToList();
        }
        catch (Exception e) when (e is IOException or JsonException) { return new(); }   // a damaged file starts a new list
    }

    public void Add(string name, Vec2 game, double lat, double lon)
    {
        points.Add(new Point(name, new[] { game.X, game.Y }, lat, lon));
        Save();
    }

    /// <summary>Takes the newest point away (a misplaced one). The next <see cref="Refit"/> fits the rest.</summary>
    public bool RemoveLast()
    {
        if (points.Count == 0) return false;
        points.RemoveAt(points.Count - 1);
        Save();
        return true;
    }

    /// <summary>Forgets every point and the calibration made from them: the map data's calibration applies again.</summary>
    public void Reset()
    {
        points.Clear();
        try { File.Delete(PointsPath); File.Delete(CalibrationPath); } catch (IOException) { }
    }

    void Save()
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(PointsPath, JsonSerializer.Serialize(points, Options));
    }

    /// <summary>Fits the points (three or more) and writes calibration.user.json; null with fewer points.</summary>
    public FitResult? Refit(string smVersion, string gameVersion)
    {
        if (points.Count < 3) { try { File.Delete(CalibrationPath); } catch (IOException) { } return null; }   // too few: no calibration of the user's
        var used = new HashSet<string>();
        var pairs = points.Select((p, i) =>
        {
            string name = string.IsNullOrEmpty(p.Name) ? "P" + (i + 1) : p.Name;
            if (!used.Add(name)) { name += " #" + (i + 1); used.Add(name); }   // names are keys in the calibration file

            return (Name: name, Game: new Vec2(p.Game[0], p.Game[1]), Map: Utm32.FromLatLon(p.Lat, p.Lon));
        }).ToList();
        var fit = SimilarityFit.Fit(pairs);
        if (!double.IsFinite(fit.RmsM) || !double.IsFinite(fit.Transform.Scale) || fit.Transform.Scale <= 0) return null;
        CalibrationFile.Save(CalibrationPath, fit, pairs, smVersion, gameVersion);
        return fit;
    }
}
