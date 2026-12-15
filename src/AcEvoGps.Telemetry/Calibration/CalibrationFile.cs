using System.Text.Json;
using System.Text.Json.Serialization;

namespace AcEvoGps.Calibration;

public sealed record CalibrationPoint(string Name, double[] Game, double Lat, double Lon, double ResidualM);

/// <summary>calibration.json: how game X/Z map to UTM 32N. Consumed by the map builder (plan 2).</summary>
public sealed record CalibrationData(
    string GameAxes,
    Similarity2D Transform,
    string Projection,
    double RmsM,
    IReadOnlyList<CalibrationPoint> Points,
    string SmVersion,
    string GameVersion,
    DateTimeOffset Created);

public static class CalibrationFile
{
    static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // keep "Nürburg" readable
    };

    public static CalibrationData Save(string path, FitResult fit, IReadOnlyList<(string Name, Vec2 Game, Vec2 Map)> points,
        string smVersion, string gameVersion)
    {
        var residual = fit.Residuals.ToDictionary(r => r.Name, r => r.ResidualM);
        var data = new CalibrationData(
            GameAxes: "xz",
            Transform: fit.Transform,
            Projection: "EPSG:32632",
            RmsM: fit.RmsM,
            Points: points.Select(p =>
            {
                var (lat, lon) = Utm32.ToLatLon(p.Map);
                return new CalibrationPoint(p.Name, new[] { p.Game.X, p.Game.Y }, lat, lon, residual.GetValueOrDefault(p.Name));
            }).ToList(),
            SmVersion: smVersion,
            GameVersion: gameVersion,
            Created: DateTimeOffset.UtcNow);
        File.WriteAllText(path, JsonSerializer.Serialize(data, Options));
        return data;
    }

    public static CalibrationData Load(string path) =>
        JsonSerializer.Deserialize<CalibrationData>(File.ReadAllText(path), Options)
        ?? throw new InvalidDataException($"{path} is not a calibration file");
}
